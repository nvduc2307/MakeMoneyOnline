using ManageLogin.tools.proxifier.action;

namespace ManageLogin.tools.proxifier.view;

/// <summary>Một lựa chọn "đi qua đâu" cho rule: giá trị lưu vào config (direct, block, proxy:&lt;tên&gt;) và nhãn hiển thị.</summary>
public sealed record ProxyChoice(string Label, string Value);

public static class ProxyChoices
{
    public const string Direct = "direct";
    public const string Block = "block";

    /// <summary>IP mặc định trên máy đứng đầu, sau đó là chặn, rồi tới các proxy đã cấu hình.</summary>
    public static List<ProxyChoice> Build(AppConfig cfg)
    {
        var list = new List<ProxyChoice>
        {
            new("IP mặc định trên máy", Direct),
            new("Chặn kết nối", Block),
        };
        foreach (var (name, p) in cfg.Proxies.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
            list.Add(new ProxyChoice($"{name}  ({p.Type}://{p.Host}:{p.Port})", "proxy:" + name));
        return list;
    }

    public static string LabelOf(IEnumerable<ProxyChoice> choices, string action) =>
        choices.FirstOrDefault(c => c.Value == action)?.Label ?? action;
}
