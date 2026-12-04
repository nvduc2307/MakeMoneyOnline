using System.Net;
using System.Net.Sockets;
using System.Text;
using System.IO;

namespace ManageLogin.tools.proxifier.action;

// Kiểm tra rule và giao thức proxy bằng server giả trên localhost. Không cần quyền Administrator.
public static class SelfTest
{
    private static int _fail;

    private static void Check(bool ok, string name)
    {
        Log.Info($"{(ok ? "ok  " : "FAIL")} {name}");
        if (!ok) _fail++;
    }

    public static async Task<int> RunAsync()
    {
        RuleTests();
        await Socks5Test("u", "p");
        await Socks5Test(null, null);
        await HttpConnectTest();
        PortOwnerTest();
        ConfigTests();
        Log.Info(_fail == 0 ? "Tất cả đạt." : $"{_fail} kiểm tra lỗi.");
        return _fail == 0 ? 0 : 1;
    }

    private static void RuleTests()
    {
        var rules = new List<RuleDef>
        {
            new() { App = "chrome.exe", Ip = "*", Ports = "443,80", Action = "proxy:work" },
            new() { App = "*", Ip = "192.168.0.0/16", Ports = "*", Action = "direct" },
            new() { App = "some_app.exe", Ip = "*", Ports = "*", Action = "block" },
        };
        string D(string app, string ip, int port) => RuleEngine.Decide(rules, "direct", app, IPAddress.Parse(ip), port);

        Check(D("chrome.exe", "1.1.1.1", 443) == "proxy:work", "rule: khớp app và port");
        Check(D("CHROME.EXE", "1.1.1.1", 80) == "proxy:work", "rule: tên app không phân biệt hoa thường");
        Check(D("chrome.exe", "1.1.1.1", 22) == "direct", "rule: lệch port rơi xuống mặc định");
        Check(D("firefox.exe", "192.168.1.5", 22) == "direct", "rule: LAN đi thẳng");
        Check(D("some_app.exe", "8.8.8.8", 53) == "block", "rule: block");
        Check(D("chrome.exe", "192.168.1.5", 443) == "proxy:work", "rule: rule đứng trước thắng");
        Check(RuleEngine.PortMatch("1000-2000", 1500) && !RuleEngine.PortMatch("1000-2000", 2001), "port: dải");
        Check(RuleEngine.PortMatch("80, 443", 443), "port: danh sách có khoảng trắng");
        Check(RuleEngine.IpMatch("10.0.0.0/8", IPAddress.Parse("10.255.1.1")) &&
              !RuleEngine.IpMatch("10.0.0.0/8", IPAddress.Parse("11.0.0.1")), "ip: CIDR");
        Check(RuleEngine.IpMatch("0.0.0.0/0", IPAddress.Parse("8.8.8.8")), "ip: /0 khớp mọi IP");
        Check(RuleEngine.IpMatch("10.0.0.1", IPAddress.Parse("10.0.0.1")) &&
              !RuleEngine.IpMatch("10.0.0.1", IPAddress.Parse("10.0.0.2")), "ip: IP đơn");
    }

    private static async Task Socks5Test(string? user, string? pass)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string seenHost = "";
        int seenPort = 0;
        bool authOk = user is null;

        Task server = Task.Run(async () =>
        {
            using var c = await listener.AcceptTcpClientAsync();
            var s = c.GetStream();
            var greet = await Upstream.ReadExact(s, 2, default);        // 05 nmethods
            await Upstream.ReadExact(s, greet[1], default);             // danh sách phương thức
            if (user is null)
                await s.WriteAsync(new byte[] { 5, 0 });
            else
            {
                await s.WriteAsync(new byte[] { 5, 2 });
                await Upstream.ReadExact(s, 1, default);                // 01
                int ul = (await Upstream.ReadExact(s, 1, default))[0];
                string u = Encoding.UTF8.GetString(await Upstream.ReadExact(s, ul, default));
                int pl = (await Upstream.ReadExact(s, 1, default))[0];
                string pw = Encoding.UTF8.GetString(await Upstream.ReadExact(s, pl, default));
                authOk = u == user && pw == pass;
                await s.WriteAsync(new byte[] { 1, (byte)(authOk ? 0 : 1) });
                if (!authOk) return;
            }
            await Upstream.ReadExact(s, 4, default);                    // 05 01 00 ATYP(1)
            var ip = new IPAddress(await Upstream.ReadExact(s, 4, default));
            var pb = await Upstream.ReadExact(s, 2, default);
            seenHost = ip.ToString();
            seenPort = (pb[0] << 8) | pb[1];
            await s.WriteAsync(new byte[] { 5, 0, 0, 1, 0, 0, 0, 0, 0, 0 });
            await s.WriteAsync(await Upstream.ReadExact(s, 5, default)); // echo
        });

        var proxy = new ProxyDef { Type = "socks5", Host = "127.0.0.1", Port = port, User = user, Pass = pass };
        using var tcp = await Upstream.ConnectAsync(proxy, "10.1.2.3", 443, default);
        var cs = tcp.GetStream();
        await cs.WriteAsync(Encoding.ASCII.GetBytes("hello"));
        string echo = Encoding.ASCII.GetString(await Upstream.ReadExact(cs, 5, default));
        await server;
        listener.Stop();

        string tag = user is null ? "không xác thực" : "user/pass";
        Check(authOk, $"socks5 xác thực ({tag})");
        Check(seenHost == "10.1.2.3" && seenPort == 443, $"socks5 CONNECT đúng đích ({tag})");
        Check(echo == "hello", $"socks5 chuyển tiếp dữ liệu ({tag})");
    }

    // Lưu/đọc config của màn hình Setting proxy và Proxy rule, và việc từ chối cấu hình trỏ tới proxy không tồn tại.
    private static void ConfigTests()
    {
        string dir = Path.Combine(Path.GetTempPath(), "proxifier-selftest-" + Guid.NewGuid().ToString("N"));
        try
        {
            var cfg = new AppConfig
            {
                Proxies = new() { ["work"] = new ProxyDef { Type = "socks5", Host = "127.0.0.1", Port = 1080 } },
                Rules = new() { new RuleDef { App = "chrome.exe", Ip = "*", Ports = "443", Action = "proxy:work" } },
                Default = "direct",
            };
            ProxifierService.SaveConfig(dir, cfg);
            var back = ProxifierService.LoadConfig(dir);
            Check(back.Proxies.ContainsKey("work") && back.Proxies["work"].Port == 1080, "config: proxy lưu và đọc lại");
            Check(back.Rules.Count == 1 && back.Rules[0].Action == "proxy:work" && back.Default == "direct", "config: rule và mặc định lưu và đọc lại");

            cfg.Rules[0].Action = "proxy:missing";
            bool rejected = false;
            try { ProxifierService.SaveConfig(dir, cfg); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "config: từ chối rule trỏ tới proxy chưa khai báo");
            Check(ProxifierService.LoadConfig(dir).Rules[0].Action == "proxy:work", "config: file cũ không bị ghi đè khi lỗi");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    // Kiểm tra P/Invoke GetExtendedTcpTable: socket của tiến trình này phải map về đúng PID.
    private static void PortOwnerTest()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var owners = Native.TcpPortOwners();
        listener.Stop();
        Check(owners.TryGetValue(port, out int pid) && pid == Environment.ProcessId, "tcp table: cổng -> PID đúng");
    }

    private static async Task HttpConnectTest()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string head = "";

        Task server = Task.Run(async () =>
        {
            using var c = await listener.AcceptTcpClientAsync();
            var s = c.GetStream();
            var sb = new StringBuilder();
            var one = new byte[1];
            while (!sb.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                if (await s.ReadAsync(one) == 0) break;
                sb.Append((char)one[0]);
            }
            head = sb.ToString();
            await s.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection established\r\n\r\n"));
            await s.WriteAsync(await Upstream.ReadExact(s, 5, default));
        });

        var proxy = new ProxyDef { Type = "http", Host = "127.0.0.1", Port = port, User = "u", Pass = "p" };
        using var tcp = await Upstream.ConnectAsync(proxy, "example.com", 443, default);
        var cs = tcp.GetStream();
        await cs.WriteAsync(Encoding.ASCII.GetBytes("hello"));
        string echo = Encoding.ASCII.GetString(await Upstream.ReadExact(cs, 5, default));
        await server;
        listener.Stop();

        string auth = Convert.ToBase64String(Encoding.ASCII.GetBytes("u:p"));
        Check(head.StartsWith("CONNECT example.com:443 HTTP/1.1\r\n", StringComparison.Ordinal), "http CONNECT đúng đích");
        Check(head.Contains($"Proxy-Authorization: Basic {auth}\r\n"), "http CONNECT gửi Basic auth");
        Check(echo == "hello", "http CONNECT chuyển tiếp dữ liệu");
    }
}
