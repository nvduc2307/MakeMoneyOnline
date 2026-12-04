using System.Net;
using System.Net.Sockets;
using System.Text;
using System.IO;

namespace ManageLogin.tools.proxifier.action;

// Mở kết nối tới đích qua proxy SOCKS5 hoặc HTTP CONNECT.
public static class Upstream
{
    public static async Task<TcpClient> ConnectAsync(ProxyDef p, string host, int port, CancellationToken ct)
    {
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            await tcp.ConnectAsync(p.Host, p.Port, ct);
            var s = tcp.GetStream();
            if (p.Type == "socks5") await Socks5(s, p, host, port, ct);
            else await HttpConnect(s, p, host, port, ct);
            return tcp;
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    private static async Task Socks5(NetworkStream s, ProxyDef p, string host, int port, CancellationToken ct)
    {
        bool auth = p.User is not null;
        await s.WriteAsync(auth ? new byte[] { 5, 2, 0, 2 } : new byte[] { 5, 1, 0 }, ct);
        var m = await ReadExact(s, 2, ct);
        if (m[0] != 5) throw new IOException("SOCKS5: phiên bản không đúng");

        if (m[1] == 2)
        {
            if (!auth) throw new IOException("SOCKS5: proxy đòi xác thực");
            var u = Encoding.UTF8.GetBytes(p.User!);
            var pw = Encoding.UTF8.GetBytes(p.Pass ?? "");
            var msg = new List<byte> { 1, (byte)u.Length };
            msg.AddRange(u);
            msg.Add((byte)pw.Length);
            msg.AddRange(pw);
            await s.WriteAsync(msg.ToArray(), ct);
            var r = await ReadExact(s, 2, ct);
            if (r[1] != 0) throw new IOException("SOCKS5: sai user/pass");
        }
        else if (m[1] != 0) throw new IOException("SOCKS5: phương thức xác thực không hỗ trợ");

        var req = new List<byte> { 5, 1, 0 };
        if (IPAddress.TryParse(host, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
        {
            req.Add(1);
            req.AddRange(ip.GetAddressBytes());
        }
        else if (ip is not null && ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            req.Add(4);
            req.AddRange(ip.GetAddressBytes());
        }
        else
        {
            var hb = Encoding.ASCII.GetBytes(host);
            req.Add(3);
            req.Add((byte)hb.Length);
            req.AddRange(hb);
        }
        req.Add((byte)(port >> 8));
        req.Add((byte)port);
        await s.WriteAsync(req.ToArray(), ct);

        var h = await ReadExact(s, 4, ct);
        if (h[1] != 0) throw new IOException($"SOCKS5: CONNECT lỗi, mã {h[1]}");
        int addrLen;
        if (h[3] == 1) addrLen = 4;
        else if (h[3] == 4) addrLen = 16;
        else if (h[3] == 3) addrLen = (await ReadExact(s, 1, ct))[0];
        else throw new IOException("SOCKS5: ATYP không hợp lệ");
        await ReadExact(s, addrLen + 2, ct); // BND.ADDR + BND.PORT, bỏ qua
    }

    private static async Task HttpConnect(NetworkStream s, ProxyDef p, string host, int port, CancellationToken ct)
    {
        string target = $"{host}:{port}";
        var sb = new StringBuilder($"CONNECT {target} HTTP/1.1\r\nHost: {target}\r\n");
        if (p.User is not null)
            sb.Append("Proxy-Authorization: Basic ")
              .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes($"{p.User}:{p.Pass}")))
              .Append("\r\n");
        sb.Append("\r\n");
        await s.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()), ct);

        // Đọc từng byte tới hết header để không nuốt dữ liệu của tunnel.
        var head = new List<byte>();
        var one = new byte[1];
        while (true)
        {
            if (await s.ReadAsync(one, 0, 1, ct) == 0) throw new IOException("HTTP proxy đóng kết nối");
            head.Add(one[0]);
            if (head.Count > 8192) throw new IOException("HTTP proxy: header quá dài");
            if (head.Count >= 4 && head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n') break;
        }
        string status = Encoding.ASCII.GetString(head.ToArray()).Split("\r\n")[0];
        if (!status.Contains(" 200")) throw new IOException($"HTTP CONNECT lỗi: {status}");
    }

    internal static async Task<byte[]> ReadExact(Stream s, int n, CancellationToken ct)
    {
        var buf = new byte[n];
        int got = 0;
        while (got < n)
        {
            int r = await s.ReadAsync(buf.AsMemory(got, n - got), ct);
            if (r == 0) throw new IOException("Kết nối bị đóng giữa chừng");
            got += r;
        }
        return buf;
    }
}
