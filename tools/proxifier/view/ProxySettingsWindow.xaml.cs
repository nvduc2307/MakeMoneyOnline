using System.Windows;
using System.Windows.Controls;
using ManageLogin.tools.proxifier.action;

namespace ManageLogin.tools.proxifier.view;

/// <summary>Thêm, sửa, xóa proxy. Mỗi thao tác lưu ngay vào config.json.</summary>
public partial class ProxySettingsWindow : Window
{
    private readonly string _dir;
    private AppConfig _cfg;
    private string? _editing; // tên proxy đang sửa, null là đang thêm mới

    public ProxySettingsWindow(string dir, AppConfig cfg)
    {
        InitializeComponent();
        _dir = dir;
        _cfg = cfg;
        TypeBox.ItemsSource = new[] { "socks5", "http" };
        Reload();
        ClearForm();
    }

    private void Reload()
    {
        ProxyList.ItemsSource = _cfg.Proxies
            .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv => new ProxyListItem(kv.Key, kv.Value))
            .ToList();
    }

    private void ProxyList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProxyList.SelectedItem is not ProxyListItem item) return;
        _editing = item.Name;
        NameBox.Text = item.Name;
        TypeBox.SelectedItem = item.Def.Type;
        HostBox.Text = item.Def.Host;
        PortBox.Text = item.Def.Port.ToString();
        UserBox.Text = item.Def.User ?? "";
        PassBox.Password = item.Def.Pass ?? "";
    }

    private void New_Click(object sender, RoutedEventArgs e) => ClearForm();

    private void ClearForm()
    {
        ProxyList.SelectedItem = null;
        _editing = null;
        NameBox.Text = "";
        TypeBox.SelectedItem = "socks5";
        HostBox.Text = "";
        PortBox.Text = "";
        UserBox.Text = "";
        PassBox.Password = "";
        NameBox.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string name = NameBox.Text.Trim();
        string host = HostBox.Text.Trim();
        if (name.Length == 0) { Warn("Nhập tên cho proxy."); return; }
        if (_cfg.Proxies.ContainsKey(name) && name != _editing) { Warn($"Đã có proxy tên \"{name}\"."); return; }
        if (host.Length == 0) { Warn("Nhập host hoặc IP của proxy."); return; }
        if (!int.TryParse(PortBox.Text.Trim(), out int port) || port < 1 || port > 65535)
        {
            Warn("Port phải là số từ 1 đến 65535.");
            return;
        }

        var def = new ProxyDef
        {
            Type = TypeBox.SelectedItem as string ?? "socks5",
            Host = host,
            Port = port,
            User = string.IsNullOrWhiteSpace(UserBox.Text) ? null : UserBox.Text.Trim(),
            Pass = string.IsNullOrEmpty(PassBox.Password) ? null : PassBox.Password,
        };

        if (_editing != null && _editing != name)
        {
            // Đổi tên: các rule đang trỏ tới tên cũ phải trỏ tới tên mới.
            _cfg.Proxies.Remove(_editing);
            RetargetRules("proxy:" + _editing, "proxy:" + name);
        }
        _cfg.Proxies[name] = def;
        _editing = name;
        Persist(select: name);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_editing is null) return;
        string target = "proxy:" + _editing;
        int users = _cfg.Rules.Count(r => r.Action == target) + (_cfg.Default == target ? 1 : 0);
        if (users > 0)
        {
            Warn($"Proxy \"{_editing}\" đang được {users} rule dùng. Đổi các rule đó sang proxy khác trước khi xóa.");
            return;
        }
        if (MessageBox.Show(this, $"Xóa proxy \"{_editing}\"?", "Setting proxy",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _cfg.Proxies.Remove(_editing);
        Persist(select: null);
        ClearForm();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void RetargetRules(string from, string to)
    {
        foreach (var r in _cfg.Rules)
            if (r.Action == from) r.Action = to;
        if (_cfg.Default == from) _cfg.Default = to;
    }

    private void Persist(string? select)
    {
        try
        {
            ProxifierService.SaveConfig(_dir, _cfg);
        }
        catch (Exception ex)
        {
            Warn($"Không lưu được:\n{ex.Message}");
            _cfg = ProxifierService.LoadConfig(_dir); // bỏ thay đổi dở dang, đọc lại từ đĩa
        }
        Reload();
        if (select != null)
            ProxyList.SelectedItem = (ProxyList.ItemsSource as List<ProxyListItem>)?.FirstOrDefault(i => i.Name == select);
    }

    private void Warn(string msg) =>
        MessageBox.Show(this, msg, "Setting proxy", MessageBoxButton.OK, MessageBoxImage.Warning);
}

/// <summary>Một dòng trong danh sách proxy.</summary>
public sealed record ProxyListItem(string Name, ProxyDef Def)
{
    public string Display => $"{Name}\n{Def.Type}://{Def.Host}:{Def.Port}";
}
