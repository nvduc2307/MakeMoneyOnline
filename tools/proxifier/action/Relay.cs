using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.IO;

namespace ManageLogin.tools.proxifier.action;

// Nhận kết nối đã bị đổi đích từ Capture, rồi chuyển tiếp qua proxy thật.
public sealed record Flow(IPAddress Ip, int Port, string Action, string App);

// Khóa là cổng nguồn phía app. shortcut: không dọn entry cũ, cổng ephemeral có giới hạn nên chấp nhận được cho dùng cá nhân; nâng cấp khi chạy lâu nhiều kết nối.
public sealed class FlowTable
{
    private readonly ConcurrentDictionary<int, Flow> _map = new();
    public void Set(int srcPort, Flow f) => _map[srcPort] = f;
    public Flow? Get(int srcPort) => _map.TryGetValue(srcPort, out var f) ? f : null;
}

public sealed class Relay
{
    private readonly AppConfig _cfg;
    private readonly FlowTable _flows;

    public Relay(AppConfig cfg, FlowTable flows) { _cfg = cfg; _flows = flows; }

    public async Task RunAsync(CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Loopback, _cfg.RelayPort);
        listener.Start();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct);
                _ = HandleAsync(client, ct);
            }
        }
        finally { listener.Stop(); }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                int srcPort = ((IPEndPoint)client.Client.RemoteEndPoint!).Port;
                var flow = _flows.Get(srcPort);
                if (flow is null || !flow.Action.StartsWith("proxy:", StringComparison.Ordinal)) return;

                var proxy = _cfg.Proxies[flow.Action[6..]];
                using var up = await Upstream.ConnectAsync(proxy, flow.Ip.ToString(), flow.Port, ct);

                var a = client.GetStream();
                var b = up.GetStream();
                var t1 = a.CopyToAsync(b, ct);
                var t2 = b.CopyToAsync(a, ct);
                await Task.WhenAny(t1, t2); // một chiều đóng thì kết thúc, using sẽ đóng nốt
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Log.Warn($"relay: {e.Message}");
            }
        }
    }
}
