using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ManageLogin.tools.gTrends.model;
using Microsoft.Web.WebView2.Wpf;
using ManageLogin.tools.gTrends.action;
using ManageLogin.tools.gTrends.viewModel;
using ManageLogin.tools.reSearch.view;

namespace ManageLogin.tools.gTrends.view
{
    /// <summary>Cửa sổ full màn hình, chia 2 cột; cột 1 hiển thị dữ liệu crawl từ trends.google.com/trending.</summary>
    public partial class GoogleTrendsView : Window, ManageLogin.tools.common.IAiSettingsHost
    {
        // Google chỉ vẽ sparkline khi trang thật sự hiển thị, nên trình duyệt crawl nằm trong cửa sổ riêng đặt ngoài màn hình.
        private readonly Window _scrapeHost;

        public GoogleTrendsView()
        {
            InitializeComponent();

            var browser = new WebView2();
            _scrapeHost = new Window
            {
                Content = browser,
                Width = 1280,
                Height = 900,
                Left = -32000,
                Top = -32000,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ShowActivated = false,
            };
            _scrapeHost.Show();

            var vm = new GoogleTrendsViewModel(new GoogleTrendsScraper(browser));
            DataContext = vm;

            Loaded += (_, _) => vm.RefreshCommand.Execute(null);
            Closed += (_, _) =>
            {
                vm.Shutdown();
                _scrapeHost.Close();
            };
        }

        /// <summary>Copy nội dung trong Tag (title hoặc link) vào clipboard; icon đổi thành dấu ✓ trong 1,5 giây để báo đã copy.</summary>
        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn) return;
            var text = btn.Tag switch { Uri uri => uri.AbsoluteUri, string str => str, _ => "" };
            if (text.Length == 0) return;
            try
            {
                Clipboard.SetDataObject(text, true);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                return; // clipboard đang bị ứng dụng khác giữ
            }

            btn.Content = "\uE73E";
            btn.Foreground = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                btn.ClearValue(ContentControl.ContentProperty);
                btn.ClearValue(Control.ForegroundProperty);
            };
            timer.Start();
        }

        /// <summary>Bấm title video: mở trên YouTube.</summary>
        private void TitleLink_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Hyperlink { DataContext: YoutubeVideo video })
                Process.Start(new ProcessStartInfo(video.Url.AbsoluteUri) { UseShellExecute = true });
        }

        /// <summary>Mở video trên YouTube bằng trình duyệt mặc định.</summary>
        private void OpenVideo_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: Uri url })
                Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
        }

        /// <summary>Hộp thoại cài đặt AI dùng chung với ReSearch (Gemini / Claude / Claude Code / Codex).</summary>
        public void OpenSettings()
        {
            if (DataContext is GoogleTrendsViewModel vm)
                new SettingsDialog(vm.Youtube.Settings) { Owner = this }.ShowDialog();
        }
    }
}
