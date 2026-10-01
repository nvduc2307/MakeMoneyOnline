using System.Windows;
using System.Windows.Controls;

namespace ManageLogin.tools.reSearch.view
{
    /// <summary>Panel hiển thị kết quả phân tích title (hàng 2 của cột 2 và cột 3). DataContext = AnalysisState.</summary>
    public partial class AnalysisPanel : UserControl
    {
        public AnalysisPanel()
        {
            InitializeComponent();
        }

        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string text || text.Length == 0) return;
            try
            {
                Clipboard.SetDataObject(text, true);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                return; // clipboard đang bị ứng dụng khác giữ
            }

            btn.Content = "";
            btn.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x16, 0xA3, 0x4A));
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                btn.ClearValue(ContentControl.ContentProperty);
                btn.ClearValue(Control.ForegroundProperty);
            };
            timer.Start();
        }

        /// <summary>Điền title vào ô từ khóa Etsy (cột 3) rồi tìm luôn.</summary>
        private void SearchEtsy_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string title } && Window.GetWindow(this)?.DataContext is ManageLogin.tools.reSearch.viewModel.ReSearchViewModel vm)
                vm.SearchEtsyByTitleCommand.Execute(title);
        }

        /// <summary>Mở trang chi tiết của product đang phân tích (Amazon hoặc Etsy) trên web.</summary>
        private void OpenTitleLink_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is ManageLogin.tools.reSearch.viewModel.AnalysisState { TitleUrl: { } url })
                ReSearchView.OpenInChrome(url);
        }

        private void OpenSettings_Click(object sender, RoutedEventArgs e)
        {
            (Window.GetWindow(this) as ReSearchView)?.OpenSettings();
        }
    }
}
