using System.Windows;
using ManageLogin.tools.reSearch.view;
using ManageLogin.tools.reSearch.viewModel;
using ManageLogin.tools.tikTok.action;
using ManageLogin.tools.tikTok.model;
using ManageLogin.tools.tikTok.viewModel;

namespace ManageLogin.tools.tikTok.view
{
    /// <summary>
    /// Cửa sổ TikTok Keyword: đọc hashtag thịnh hành ở Hoa Kỳ từ TikTok Creative Center qua WebView2 (đi qua proxy đã cấu hình),
    /// phân tích cục bộ và tùy chọn gửi cho AI để gợi ý thiết kế áo Merch.
    /// </summary>
    public partial class TikTokView : Window
    {
        private readonly TikTokViewModel _vm;
        private readonly AiSettingsViewModel _aiSettings;
        private TikTokTrendScraper? _scraper;
        private Task? _attachTask;

        public TikTokView()
        {
            InitializeComponent();

            _aiSettings = new AiSettingsViewModel();
            _vm = new TikTokViewModel(_aiSettings);
            DataContext = _vm;

            _vm.FetchRequested += async (_, _) => await FetchAsync();
            _vm.OpenBrowserRequested += async (_, _) => await OpenBrowserAsync();
            _vm.ProxyRequested += (_, _) => EditProxy();
            _vm.LogoutRequested += async (_, _) => await LogoutAsync();
            _vm.AiSettingsRequested += (_, _) => OpenAiSettings();
        }

        // Dùng chung một Task để "Mở TikTok" và "Đọc danh sách" bấm liền nhau không gắn trình duyệt hai lần.
        private Task EnsureBrowserAsync() => _attachTask ??= TikTokBrowserSession.AttachAsync(Browser, _vm.Proxy);

        /// <summary>Mở đúng trang Hoa Kỳ để người dùng tự đăng nhập TikTok trong khung bên trái nếu cần.</summary>
        private async Task OpenBrowserAsync()
        {
            try
            {
                await EnsureBrowserAsync();
                Browser.CoreWebView2.Navigate(TikTokTrendScraper.BuildUrl(_vm.SelectedPeriod.Days));
                _vm.Error = null;
                _vm.Status = "Đăng nhập TikTok trong khung bên trái (nếu cần), rồi bấm \"Đọc danh sách\".";
            }
            catch (Exception ex)
            {
                _vm.Error = "Không mở được TikTok: " + ex.Message;
            }
        }

        /// <summary>Đọc danh sách hashtag theo khoảng thời gian đang chọn.</summary>
        private async Task FetchAsync()
        {
            _vm.IsLoading = true;
            _vm.Error = null;
            try
            {
                await EnsureBrowserAsync();
                _scraper ??= new TikTokTrendScraper(Browser);

                var progress = new Progress<string>(text => _vm.Status = text);
                var rows = await _scraper.FetchAsync(_vm.SelectedPeriod.Days, progress, CancellationToken.None);
                _vm.ApplyRows(rows);
            }
            catch (Exception ex)
            {
                _vm.ShowError(ex.Message);
            }
            finally
            {
                _vm.IsLoading = false;
            }
        }

        /// <summary>Xóa phiên TikTok đã lưu trên máy (cookie và dữ liệu DOM của cấu hình proxy hiện tại), rồi mở lại trang để thấy trạng thái chưa đăng nhập.</summary>
        private async Task LogoutAsync()
        {
            var answer = MessageBox.Show(this,
                "Xóa phiên đăng nhập TikTok đã lưu trên máy này? Lần sau bạn cần đăng nhập lại.",
                "TikTok Keyword", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;

            _vm.IsLoading = true;
            _vm.Error = null;
            try
            {
                await EnsureBrowserAsync();
                await TikTokBrowserSession.ClearSessionAsync(Browser);
                Browser.CoreWebView2.Navigate(TikTokTrendScraper.BuildUrl(_vm.SelectedPeriod.Days));
                _vm.Status = "Đã xóa phiên TikTok trên máy này. Bấm \"Mở TikTok\" để đăng nhập lại.";
            }
            catch (Exception ex)
            {
                _vm.Error = "Không xóa được phiên TikTok: " + ex.Message;
            }
            finally
            {
                _vm.IsLoading = false;
            }
        }

        private void EditProxy()
        {
            var dialog = new TikTokProxyDialog(_vm.Proxy) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.Result is not { } saved) return;

            var error = TikTokSettingsStore.SaveProxy(saved);
            if (error != null)
            {
                _vm.Error = error;
                return;
            }

            // Trình duyệt đã gắn vào proxy cũ: phải mở lại cửa sổ để môi trường WebView2 dùng proxy mới.
            var changed = saved.Key != _vm.Proxy.Key;
            _vm.SetProxy(saved);
            if (changed && Browser.CoreWebView2 != null)
            {
                MessageBox.Show(this,
                    "Đã lưu proxy. Cửa sổ sẽ đóng để áp dụng proxy mới; hãy mở lại TikTok Keyword từ menu.",
                    "TikTok Keyword", MessageBoxButton.OK, MessageBoxImage.Information);
                Close();
                return;
            }

            _vm.Status = $"Đã lưu proxy: {saved.Summary}.";
        }

        private void OpenAiSettings() => new SettingsDialog(_aiSettings) { Owner = this }.ShowDialog();
    }
}
