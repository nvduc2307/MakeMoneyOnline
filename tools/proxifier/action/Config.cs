using System.Text.Json;
using System.IO;

namespace ManageLogin.tools.proxifier.action;

public sealed class ProxyDef
{
    public string Type { get; set; } = "socks5"; // socks5 | http
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public string? User { get; set; }
    public string? Pass { get; set; }
}

public sealed class RuleDef
{
    public string App { get; set; } = "*";      // tên exe, ví dụ chrome.exe, hoặc *
    public string Ip { get; set; } = "*";       // *, IP đơn, hoặc CIDR 10.0.0.0/8
    public string Ports { get; set; } = "*";    // *, 443, 80,443, 1000-2000
    public string Action { get; set; } = "direct"; // direct | block | proxy:<tên proxy>
}

public sealed class AppConfig
{
    public int RelayPort { get; set; } = 34567;
    public Dictionary<string, ProxyDef> Proxies { get; set; } = new();
    public List<RuleDef> Rules { get; set; } = new();
    public string Default { get; set; } = "direct";

    public static AppConfig Parse(string json)
    {
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
        var cfg = JsonSerializer.Deserialize<AppConfig>(json, opts)
                  ?? throw new InvalidDataException("Config rỗng");
        cfg.Validate();
        return cfg;
    }

    // Lỗi cấu hình được báo ngay khi lưu/khởi động, không để sót đến lúc chạy.
    public void Validate()
    {
        foreach (var p in Proxies.Values)
            if (p.Type != "socks5" && p.Type != "http")
                throw new InvalidDataException($"Loại proxy không hỗ trợ: {p.Type}");

        foreach (var r in Rules)
        {
            RuleEngine.Check(r);
            CheckAction(r.Action);
        }
        CheckAction(Default);
    }

    private void CheckAction(string a)
    {
        if (a == "direct" || a == "block") return;
        if (a.StartsWith("proxy:", StringComparison.Ordinal) && Proxies.ContainsKey(a[6..])) return;
        throw new InvalidDataException($"Action không hợp lệ hoặc proxy chưa khai báo: {a}");
    }
}
