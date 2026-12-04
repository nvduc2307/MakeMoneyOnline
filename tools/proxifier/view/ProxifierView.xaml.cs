using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ManageLogin.tools.manage.action;
using ManageLogin.tools.proxifier.action;

namespace ManageLogin.tools.proxifier.view;

public partial class ProxifierView : Window
{
    private static readonly Brush OnBrush = new SolidColorBrush(Color.FromRgb(0x05, 0x96, 0x69));
    private static readonly Brush OffBrush = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B));

    private readonly string _dir = ProxifierService.DataDir;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string _lastLog = "";

    public ProxifierView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) => { ReloadSummary(); Refresh(); _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>Đọc cấu hình và hiện tóm tắt + bảng rule. Trả về null nếu config.json hỏng.</summary>
    private AppConfig? ReloadSummary()
    {
        try
        {
            var cfg = ProxifierService.LoadConfig(_dir);
            var choices = ProxyChoices.Build(cfg);
            string defaultLabel = ProxyChoices.LabelOf(choices, cfg.Default);

            var rows = cfg.Rules
                .Select(r => new RuleRow(r.App, r.Ip, r.Ports, ProxyChoices.LabelOf(choices, r.Action)))
                .ToList();
            rows.Add(new RuleRow("(mọi app khác)", "", "", defaultLabel));
            RulesGrid.ItemsSource = rows;

            SummaryText.Text = $"{cfg.Proxies.Count} proxy · {cfg.Rules.Count} rule · mặc định: {defaultLabel}";
            return cfg;
        }
        catch (Exception ex)
        {
            RulesGrid.ItemsSource = null;
            SummaryText.Text = "Cấu hình lỗi";
            MessageBox.Show(this, $"config.json không hợp lệ:\n{ex.Message}\n\nMở lại Setting proxy hoặc Proxy rule để sửa.",
                "Proxifier", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
    }

    private void Refresh()
    {
        bool running = ProxifierService.IsRunning(_dir);
        StatusText.Text = running ? "● Đang chạy" : "○ Đã dừng";
        StatusText.Foreground = running ? OnBrush : OffBrush;
        StartButton.IsEnabled = !running && AccessControl.IsAdmin;
        StopButton.IsEnabled = running;

        string log = ProxifierService.ReadLogTail(_dir);
        if (log == _lastLog) return;
        _lastLog = log;
        LogBox.Text = log;
        LogBox.ScrollToEnd();
    }

    private void ProxySettings_Click(object sender, RoutedEventArgs e)
    {
        var cfg = ReloadSummary();
        if (cfg == null) return;
        new ProxySettingsWindow(_dir, cfg) { Owner = this }.ShowDialog();
        ReloadSummary();
    }

    private void ProxyRule_Click(object sender, RoutedEventArgs e)
    {
        var cfg = ReloadSummary();
        if (cfg == null) return;
        new ProxyRuleWindow(_dir, cfg) { Owner = this }.ShowDialog();
        ReloadSummary();
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        // Kiểm tra cấu hình trước khi nâng quyền, để lỗi hiện ngay chứ không chỉ trong nhật ký.
        if (ReloadSummary() == null) return;
        try
        {
            ProxifierService.Start(_dir);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // Người dùng bấm Cancel ở hộp UAC: không cần báo lỗi.
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không bật được Proxifier:\n{ex.Message}", "Proxifier", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        Refresh();
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        ProxifierService.Stop(_dir);
        Refresh();
    }
}

/// <summary>Một dòng trong bảng tóm tắt rule.</summary>
public sealed record RuleRow(string App, string Ip, string Ports, string Target);
