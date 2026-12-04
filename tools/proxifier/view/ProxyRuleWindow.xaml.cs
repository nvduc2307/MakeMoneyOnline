using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using ManageLogin.tools.proxifier.action;

namespace ManageLogin.tools.proxifier.view;

/// <summary>Chọn app nào đi qua proxy nào. Lưu xong ghi vào config.json.</summary>
public partial class ProxyRuleWindow : Window
{
    private readonly string _dir;
    private readonly AppConfig _cfg;
    private readonly ObservableCollection<RuleDef> _rules;

    public ProxyRuleWindow(string dir, AppConfig cfg)
    {
        InitializeComponent();
        _dir = dir;
        _cfg = cfg;

        // Làm việc trên bản sao: Hủy thì không đổi gì.
        _rules = new ObservableCollection<RuleDef>(cfg.Rules.Select(r => new RuleDef
        {
            App = r.App, Ip = r.Ip, Ports = r.Ports, Action = r.Action,
        }));
        var choices = ProxyChoices.Build(cfg);
        DefaultBox.ItemsSource = choices;
        ProxyCol.ItemsSource = choices;
        DefaultBox.SelectedValue = cfg.Default;
        RulesGrid.ItemsSource = _rules;
    }

    private void AddEmpty_Click(object sender, RoutedEventArgs e)
    {
        var rule = new RuleDef { App = "", Ip = "*", Ports = "*", Action = ProxyChoices.Direct };
        _rules.Add(rule);
        RulesGrid.SelectedItem = rule;
        RulesGrid.ScrollIntoView(rule);
    }

    private void RunningBox_DropDownOpened(object? sender, EventArgs e) =>
        RunningBox.ItemsSource = ProxifierService.RunningAppNames();

    private void RunningBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RunningBox.SelectedItem is not string app) return;
        var rule = new RuleDef { App = app, Ip = "*", Ports = "*", Action = ProxyChoices.Direct };
        _rules.Add(rule);
        RulesGrid.SelectedItem = rule;
        RulesGrid.ScrollIntoView(rule);
        RunningBox.SelectedItem = null;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (RulesGrid.SelectedItem is RuleDef rule) _rules.Remove(rule);
    }

    private void Up_Click(object sender, RoutedEventArgs e) => Move(-1);
    private void Down_Click(object sender, RoutedEventArgs e) => Move(+1);

    private void Move(int delta)
    {
        if (RulesGrid.SelectedItem is not RuleDef rule) return;
        int i = _rules.IndexOf(rule), j = i + delta;
        if (j < 0 || j >= _rules.Count) return;
        _rules.Move(i, j);
        RulesGrid.SelectedItem = rule;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rules)
        {
            r.App = r.App.Trim();
            r.Ip = string.IsNullOrWhiteSpace(r.Ip) ? "*" : r.Ip.Trim();
            r.Ports = string.IsNullOrWhiteSpace(r.Ports) ? "*" : r.Ports.Trim();
            if (r.App.Length == 0)
            {
                Warn("Có rule chưa nhập tên app.");
                return;
            }
            try
            {
                RuleEngine.Check(r);
            }
            catch (FormatException)
            {
                Warn($"Rule \"{r.App}\": IP ({r.Ip}) hoặc cổng ({r.Ports}) không đúng định dạng.");
                return;
            }
        }

        _cfg.Rules = _rules.ToList();
        _cfg.Default = DefaultBox.SelectedValue as string ?? ProxyChoices.Direct;
        try
        {
            ProxifierService.SaveConfig(_dir, _cfg);
        }
        catch (Exception ex)
        {
            Warn($"Không lưu được:\n{ex.Message}");
            return;
        }
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void Warn(string msg) =>
        MessageBox.Show(this, msg, "Proxy rule", MessageBoxButton.OK, MessageBoxImage.Warning);
}
