using System.Net;
using System.Net.Sockets;
using System.IO;

namespace ManageLogin.tools.proxifier.action;

// Rule được duyệt từ trên xuống, khớp đầu tiên thì áp dụng (giống Proxifier).
public static class RuleEngine
{
    public static string Decide(IReadOnlyList<RuleDef> rules, string fallback, string app, IPAddress ip, int port)
    {
        foreach (var r in rules)
            if (AppMatch(r.App, app) && IpMatch(r.Ip, ip) && PortMatch(r.Ports, port))
                return r.Action;
        return fallback;
    }

    // Ném FormatException nếu spec sai, dùng để kiểm tra lúc load config.
    public static void Check(RuleDef r)
    {
        _ = IpMatch(r.Ip, IPAddress.Any);
        _ = PortMatch(r.Ports, 0);
    }

    public static bool AppMatch(string pattern, string app) =>
        pattern == "*" || string.Equals(pattern, app, StringComparison.OrdinalIgnoreCase);

    public static bool PortMatch(string spec, int port)
    {
        if (spec == "*") return true;
        foreach (var part in spec.Split(',', StringSplitOptions.TrimEntries))
        {
            int dash = part.IndexOf('-');
            if (dash > 0)
            {
                if (int.Parse(part[..dash]) <= port && port <= int.Parse(part[(dash + 1)..])) return true;
            }
            else if (int.Parse(part) == port) return true;
        }
        return false;
    }

    public static bool IpMatch(string spec, IPAddress ip)
    {
        if (spec == "*") return true;
        int slash = spec.IndexOf('/');
        var net = IPAddress.Parse(slash < 0 ? spec : spec[..slash]).GetAddressBytes();
        var addr = ip.GetAddressBytes();
        if (net.Length != addr.Length) return false;

        int bits = slash < 0 ? net.Length * 8 : int.Parse(spec[(slash + 1)..]);
        int full = bits / 8, rem = bits % 8;
        for (int i = 0; i < full; i++)
            if (net[i] != addr[i]) return false;
        if (rem == 0) return true;

        int mask = (0xFF << (8 - rem)) & 0xFF;
        return (net[full] & mask) == (addr[full] & mask);
    }
}
