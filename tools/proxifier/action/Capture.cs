using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.IO;

namespace ManageLogin.tools.proxifier.action;

// Bắt gói TCP outbound IPv4 bằng WinDivert.
// - Rule proxy:*  -> đổi đích sang relay cục bộ, relay sẽ chuyển tiếp qua proxy.
// - Rule direct   -> để nguyên.
// - Rule block    -> bỏ gói.
// Gói trả lời từ relay được đổi nguồn lại về đích gốc để app không thấy khác biệt.
public sealed class Capture
{
    private readonly AppConfig _cfg;
    private readonly FlowTable _flows;
    private readonly int _ownPid = Environment.ProcessId;
    private readonly Dictionary<int, string> _names = new();
    private IntPtr _h;

    public Capture(AppConfig cfg, FlowTable flows) { _cfg = cfg; _flows = flows; }

    public void Run()
    {
        var h = Native.WinDivertOpen("outbound and ip and tcp", Native.LayerNetwork, 0, 0);
        if (h == new IntPtr(-1))
            throw new Win32Exception(Marshal.GetLastWin32Error(),
                "WinDivertOpen thất bại: cần chạy as Administrator và có WinDivert.dll + WinDivert64.sys cạnh exe");
        _h = h;

        var pkt = new byte[0xFFFF];
        var addr = new byte[128]; // WINDIVERT_ADDRESS, giữ nguyên khi reinject
        try
        {
            while (Native.WinDivertRecv(h, pkt, (uint)pkt.Length, out uint n, addr))
            {
                if (Inspect(pkt, (int)n, addr))
                    Native.WinDivertSend(h, pkt, n, out _, addr);
            }
        }
        finally { Stop(); }
    }

    public void Stop()
    {
        var h = Interlocked.Exchange(ref _h, IntPtr.Zero);
        if (h != IntPtr.Zero) Native.WinDivertClose(h);
    }

    // Trả false nếu gói phải bị bỏ.
    private bool Inspect(byte[] p, int len, byte[] addr)
    {
        if (len < 40 || (p[0] >> 4) != 4 || p[9] != 6) return true; // chỉ xử lý IPv4 TCP
        int ihl = (p[0] & 0xF) * 4;
        if (len < ihl + 20) return true;

        var srcIp = new IPAddress(p.AsSpan(12, 4));
        var dstIp = new IPAddress(p.AsSpan(16, 4));
        int srcPort = Port(p, ihl), dstPort = Port(p, ihl + 2);
        byte flags = p[ihl + 13];
        int relay = _cfg.RelayPort;

        // Relay trả lời (127.0.0.1:relay -> app): đổi nguồn về đích gốc.
        if (srcPort == relay && srcIp.Equals(IPAddress.Loopback))
        {
            var back = _flows.Get(dstPort);
            if (back is not null)
            {
                SetEndpoint(p, ihl, true, back.Ip, back.Port);
                Fix(p, len, addr);
            }
            return true;
        }
        if (dstIp.Equals(IPAddress.Loopback)) return true;

        bool syn = (flags & 0x12) == 0x02; // SYN không kèm ACK = kết nối mới
        if (syn)
        {
            int pid = Native.TcpPortOwners().GetValueOrDefault(srcPort, -1);
            if (pid == _ownPid) return true; // kết nối upstream của chính mình, không đổi
            string app = NameOf(pid);
            string action = RuleEngine.Decide(_cfg.Rules, _cfg.Default, app, dstIp, dstPort);
            _flows.Set(srcPort, new Flow(dstIp, dstPort, action, app));
            Log.Info($"{app} -> {dstIp}:{dstPort} [{action}]");
        }

        var flow = _flows.Get(srcPort);
        if (flow is null || !flow.Ip.Equals(dstIp) || flow.Port != dstPort) return true;
        if (flow.Action == "block") return false;
        if (flow.Action == "direct") return true;

        SetEndpoint(p, ihl, false, IPAddress.Loopback, relay);
        Fix(p, len, addr);
        return true;
    }

    private string NameOf(int pid)
    {
        if (pid <= 0) return "?";
        if (_names.TryGetValue(pid, out var name)) return name;
        try { name = Process.GetProcessById(pid).ProcessName + ".exe"; }
        catch { name = "?"; }
        // shortcut: cache PID -> tên không xóa khi PID bị tái sử dụng, có thể gán nhầm tên; nâng cấp bằng cách kiểm tra thời gian tạo process.
        _names[pid] = name;
        return name;
    }

    private static int Port(byte[] p, int off) => (p[off] << 8) | p[off + 1];

    private static void SetEndpoint(byte[] p, int ihl, bool src, IPAddress ip, int port)
    {
        ip.GetAddressBytes().CopyTo(p, src ? 12 : 16);
        int o = ihl + (src ? 0 : 2);
        p[o] = (byte)(port >> 8);
        p[o + 1] = (byte)port;
    }

    private static void Fix(byte[] p, int len, byte[] addr) =>
        Native.WinDivertHelperCalcChecksums(p, (uint)len, addr, 0);
}
