using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ManageLogin.tools.reSearch.model;
using ManageLogin.tools.reSearch.viewModel;

namespace ManageLogin.tools.reSearch.view
{
    /// <summary>
    /// Interaction logic for ReSearchView.xaml
    /// </summary>
    public partial class ReSearchView : Window, ManageLogin.tools.common.IAiSettingsHost
    {
        private readonly SearchBrowser _etsy;
        private readonly EtsyDetailLoader _etsyDetails;
        private readonly AmazonBrandLoader _amazonBrands;

        public ReSearchView()
        {
            InitializeComponent();
            var vm = new ReSearchViewModel();
            DataContext = vm;

            _etsy = new SearchBrowser(EtsyBrowser, EtsyScrapeScript);
            _etsy.Completed += json =>
            {
                if (json == null) { vm.SetEtsyResults(null, null); return; }
                var total = json.Value.GetProperty("total").GetString();
                vm.SetEtsyResults(ParseEtsy(json.Value.GetProperty("items")), string.IsNullOrEmpty(total) ? null : total);
            };
            _etsy.Failed += msg => { vm.SetEtsyResults(null, null); vm.EtsyError = "Không khởi tạo được trình duyệt nhúng (cần Edge WebView2 Runtime): " + msg; };
            vm.EtsySearchRequested += async (_, _) => await _etsy.NavigateAsync(vm.EtsyUrl);

            // Lấy ngày đăng / review / ước tính bán 30 ngày của từng listing Etsy (nền, từng cái một).
            _etsyDetails = new EtsyDetailLoader(EtsyDetailBrowser);
            _amazonBrands = new AmazonBrandLoader(AmazonBrandBrowser);
            vm.AmazonHomeRequested += async (_, _) => await _amazonBrands.OpenHomeAsync();
            vm.AmazonLocationChanged += (_, _) => AmazonBrandLoader.ClearCache();
            _amazonBrands.UserActionNeeded += needed =>
            {
                vm.ShowAmazonBrowser = needed;
                vm.ProductsError = needed ? "Amazon yêu cầu xác nhận trước khi lấy brand: hãy bấm nút (Continue shopping / giải CAPTCHA) trong khung bên dưới, brand sẽ tự lấy tiếp." : null;
            };
            vm.DetailProvider = _amazonBrands.FetchDetailAsync;
            vm.EtsySearchRequested += (_, _) => _etsyDetails.Cancel();
            _etsyDetails.ItemLoaded += vm.RefreshEtsyFilter;
            vm.EtsyResultsReady += (_, _) => _etsyDetails.Restart(vm.EtsyItems.ToList());


            Loaded += (_, _) => vm.RefreshCommand.Execute(null);

            // Đóng cửa sổ: dừng các tác vụ nền trước khi trình duyệt nhúng bị hủy, tránh lỗi khi chúng còn gọi vào trình duyệt.
            Closed += (_, _) =>
            {
                vm.Shutdown();
                _etsyDetails.Cancel();
                _amazonBrands.Shutdown();
            };
        }

        // ===== Script chạy trong trang tìm kiếm để lấy kết quả =====
        internal const string EtsyScrapeScript = @"(() => {
  const cards = [...document.querySelectorAll('div[data-listing-id].v2-listing-card, div.js-merch-stash-check-listing[data-listing-id]')];
  const seen = new Set(); const out = [];
  for (const c of cards) {
    const id = c.getAttribute('data-listing-id');
    if (!id || seen.has(id)) continue; seen.add(id);
    const a = c.querySelector('a[href*=""/listing/""]');
    const img = c.querySelector('img');
    const h = c.querySelector('h3');
    const lines = c.innerText.split('\n').map(s => s.trim()).filter(Boolean);
    const by = lines.find(l => /^(Ad・)?By /.test(l)) || '';
    const price = (c.querySelector('.currency-value') || {}).innerText || '';
    const sym = (c.querySelector('.currency-symbol') || {}).innerText || '';
    out.push({ id, title: (h && h.innerText) || (a && a.title) || '', img: img ? (img.currentSrc || img.src || img.dataset.src || '') : '',
               shop: by.replace(/^(Ad・)?By\s*/, ''), price: price ? sym + price : '', ad: by.startsWith('Ad・') });
  }
  const m = document.body.innerText.match(/([\d.,]+\+?)\s*(items|results)/i);
  return JSON.stringify({ total: m ? m[1] : '', items: out });
})()";

        internal static List<EtsyItem> ParseEtsy(System.Text.Json.JsonElement root) =>
            root.EnumerateArray().Select(e => new EtsyItem
            {
                Id = e.GetProperty("id").GetString() ?? "",
                Title = e.GetProperty("title").GetString() ?? "",
                ImageUrl = e.GetProperty("img").GetString(),
                Shop = e.GetProperty("shop").GetString() ?? "",
                Price = e.GetProperty("price").GetString() ?? "",
                IsAd = e.GetProperty("ad").GetBoolean()
            }).ToList();

        /// <summary>Copy title vào clipboard; icon đổi thành dấu ✓ trong 1,5 giây để báo đã copy.</summary>
        private void CopyTitle_Click(object sender, RoutedEventArgs e)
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

        private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

        /// <summary>Mở hộp thoại Settings (chọn Gemini/Claude, API key, mô hình).</summary>
        public void OpenSettings()
        {
            if (DataContext is ReSearchViewModel vm)
                new SettingsDialog(vm.AiSettings) { Owner = this }.ShowDialog();
        }

        // Analyze: chuyển product của dòng vừa bấm cho ViewModel (Amazon hoặc Etsy).
        private void AnalyzeProduct_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is ReSearchViewModel vm && sender is FrameworkElement el)
                vm.AnalyzeCommand.Execute(el.DataContext);
        }

        private void EtsyOpenInChrome_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is ReSearchViewModel vm && Uri.TryCreate(vm.EtsyUrl, UriKind.Absolute, out var uri))
                OpenInChrome(uri);
        }

        // Bấm vào dòng listing (ngoài link title) -> lấy brand của áo đó.
        private void ProductRow_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (DataContext is ReSearchViewModel vm && sender is FrameworkElement el && el.DataContext is ProductItem p)
                vm.LoadBrandCommand.Execute(p);
        }

        // Bấm tiêu đề trend -> chọn trend, cột giữa tải listing.
        private void TrendTitle_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is ReSearchViewModel vm && sender is FrameworkContentElement el && el.DataContext is TrendItem trend)
                vm.SelectedTrend = trend;
        }

        private void TrendLink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            OpenInChrome(e.Uri);
            e.Handled = true;
        }

        private void ProductLink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            OpenInChrome(e.Uri);
            e.Handled = true;
        }

        /// <summary>Mở link bằng Chrome; không có Chrome thì dùng trình duyệt mặc định.</summary>
        internal static void OpenInChrome(Uri uri)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("chrome", $"\"{uri.AbsoluteUri}\"") { UseShellExecute = true });
            }
            catch
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
        }

        private void WindowFilter_Checked(object sender, RoutedEventArgs e)
        {
            if (DataContext is ReSearchViewModel vm && sender is RadioButton rb)
                vm.WindowFilter = (string)rb.Tag;
        }
    }
}
