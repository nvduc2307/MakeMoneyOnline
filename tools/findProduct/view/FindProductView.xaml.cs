using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ManageLogin.tools.findProduct.viewModel;
using ManageLogin.tools.reSearch.model;
using ManageLogin.tools.reSearch.view;

namespace ManageLogin.tools.findProduct.view
{
    /// <summary>
    /// Find Product: 3 cột chia đều (Amazon | Etsy | AI tra cứu), bố cục giống ReSearch.
    /// Amazon và Etsy chặn HttpClient nên các trang tìm kiếm và trang sản phẩm đều được tải trong WebView2.
    /// </summary>
    public partial class FindProductView : Window, ManageLogin.tools.common.IAiSettingsHost
    {
        private readonly SearchBrowser _etsy;
        private readonly SearchBrowser _amazon;
        private readonly EtsyDetailLoader _etsyDetails;
        private readonly AmazonBrandLoader _amazonBrands;

        // Script đọc danh sách sản phẩm trong trang kết quả tìm kiếm Amazon (bỏ sản phẩm được quảng cáo).
        private const string AmazonScrapeScript = @"(() => {
  const cards = [...document.querySelectorAll('div[data-component-type=""s-search-result""][data-asin]')]
    .filter(c => c.getAttribute('data-asin'));
  const items = [];
  for (const c of cards) {
    const asin = c.getAttribute('data-asin');
    const h = c.querySelector('h2');
    const img = c.querySelector('img.s-image');
    const title = ((h && h.innerText) || (img && img.alt) || '').trim();
    if (!title) continue;
    const sponsored = /^\s*Sponsored/im.test(c.innerText) || !!c.querySelector('[aria-label*=""Sponsored"" i], .puis-sponsored-label-text');
    if (sponsored) continue;
    const price = ((c.querySelector('.a-price:not(.a-text-price) .a-offscreen') || c.querySelector('.a-price .a-offscreen') || {}).textContent || '').trim();
    items.push({ asin, title, img: img ? (img.currentSrc || img.src || '') : '', price });
  }
  const m = document.body.innerText.match(/of\s+(?:over\s+)?([\d,]+)\+?\s+results/i);
  return JSON.stringify({ total: m ? m[1] : '', items });
})()";

        // Thị trường mặc định: Los Angeles (zip 90001). Amazon lưu "Deliver to" theo phiên trình duyệt, nên đặt một lần ở đầu.
        private const string LocationZip = "90001";
        private bool _locationReady;

        // Gọi chính API của ô "Deliver to" trên Amazon (cùng thứ trang Amazon gọi khi bạn nhập zip); kết quả ghi vào window.__loc.
        private const string SetLocationScript = @"(() => {
  window.__loc = '';
  (async () => {
    try {
      // Token chống giả mạo nằm sẵn trong thuộc tính của nút Deliver to trên trang (ajaxHeaders).
      let token = '';
      const el = document.getElementById('nav-global-location-data-modal-action');
      try { token = JSON.parse(el.getAttribute('data-a-modal')).ajaxHeaders['anti-csrftoken-a2z'] || ''; } catch (e) { }
      await fetch('/portal-migration/hz/glow/address-change?actionSource=glow', {
        method: 'POST', credentials: 'include',
        headers: { 'content-type': 'application/x-www-form-urlencoded; charset=UTF-8', 'accept': 'text/html,*/*', 'anti-csrftoken-a2z': token, 'x-requested-with': 'XMLHttpRequest' },
        body: 'locationType=LOCATION_INPUT&zipCode=__ZIP__&storeContext=generic&deviceType=web&pageType=Gateway&actionSource=glow&almBrandId=undefined'
      });
      window.__loc = 'done';
    } catch (e) { window.__loc = 'error:' + e; }
  })();
  return '';
})()";

        /// <summary>Đặt địa chỉ giao hàng Amazon về Los Angeles trước lần tìm đầu tiên, rồi đọc lại nhãn "Deliver to" để hiển thị đúng thị trường đang dùng.</summary>
        private async Task EnsureAmazonLocationAsync(FindProductViewModel vm)
        {
            if (_locationReady) return;
            _locationReady = true;
            try
            {
                await AmazonSearchBrowser.EnsureCoreWebView2Async();
                var web = AmazonSearchBrowser.CoreWebView2;

                await NavigateAndWaitAsync(web, "https://www.amazon.com/");
                await web.ExecuteScriptAsync(SetLocationScript.Replace("__ZIP__", LocationZip));
                for (var i = 0; i < 20; i++)
                {
                    await Task.Delay(500);
                    if ((System.Text.Json.JsonSerializer.Deserialize<string>(await web.ExecuteScriptAsync("window.__loc||''")) ?? "").Length > 0) break;
                }

                await NavigateAndWaitAsync(web, "https://www.amazon.com/");
                await Task.Delay(1500);
                var label = System.Text.Json.JsonSerializer.Deserialize<string>(
                    await web.ExecuteScriptAsync("(document.getElementById('glow-ingress-line2')?.innerText||'').replace(/\\s+/g,' ').trim()")) ?? "";
                vm.AmazonLocationText = label.Length > 0 ? "Giao đến: " + label.Trim('‌', ' ') : "";
            }
            catch (Exception)
            {
                // Không đặt được vị trí thì vẫn tìm bình thường; người dùng có thể dùng nút "Vị trí Amazon".
            }
        }

        // Thị trường Etsy: Etsy lưu vùng/tiền tệ trong cookie user_prefs, đặt bằng chính trang "Update your settings"
        // (form có sẵn mã chống giả mạo nên phải dùng form thật của trang, chọn Region = United States, Currency = USD rồi Save).
        // Đặt một lần ở đầu; cookie dùng chung với trình duyệt đọc chi tiết listing.
        private const string EtsyRegionPage = "https://www.etsy.com/your/account/locale_preferences?from_page=https%3A%2F%2Fwww.etsy.com%2Fsearch%3Fq%3Dt-shirt";

        private const string FillEtsyRegionScript = @"(() => {
  const f = [...document.querySelectorAll('form')].find(x => x.querySelector('select[name=currency_code]'));
  if (!f) return 'noform';
  const set = (n, v) => { const s = f.querySelector('select[name=' + n + ']'); if (s) { s.value = v; s.dispatchEvent(new Event('change', { bubbles: true })); } };
  set('region_code', 'US'); set('language_code', 'en-US');
  return 'ok';
})()";

        private const string SubmitEtsyRegionScript = @"(() => {
  const f = [...document.querySelectorAll('form')].find(x => x.querySelector('select[name=currency_code]'));
  if (!f) return 'noform';
  const cur = f.querySelector('select[name=currency_code]');
  cur.value = 'USD'; cur.dispatchEvent(new Event('change', { bubbles: true }));
  f.requestSubmit(f.querySelector('[name=save]'));
  return 'submitted';
})()";

        private bool _etsyRegionReady;

        /// <summary>Đặt Etsy về vùng Mỹ / USD trước lần tìm đầu tiên, rồi đọc lại nhãn vùng ở chân trang để hiển thị thị trường đang dùng.</summary>
        private async Task EnsureEtsyRegionAsync(FindProductViewModel vm)
        {
            if (_etsyRegionReady) return;
            _etsyRegionReady = true;
            try
            {
                await EtsyBrowser.EnsureCoreWebView2Async();
                var web = EtsyBrowser.CoreWebView2;

                await NavigateAndWaitAsync(web, EtsyRegionPage);
                await Task.Delay(1000);
                await web.ExecuteScriptAsync(FillEtsyRegionScript);
                await Task.Delay(800);   // đổi vùng làm trang tự cập nhật danh sách tiền tệ; chọn USD sau đó

                var done = new TaskCompletionSource();
                void OnDone(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e) => done.TrySetResult();
                web.NavigationCompleted += OnDone;
                try
                {
                    await web.ExecuteScriptAsync(SubmitEtsyRegionScript);
                    await Task.WhenAny(done.Task, Task.Delay(20000));
                }
                finally { web.NavigationCompleted -= OnDone; }

                await NavigateAndWaitAsync(web, "https://www.etsy.com/search?q=t-shirt");
                await Task.Delay(1500);
                var label = System.Text.Json.JsonSerializer.Deserialize<string>(
                    await web.ExecuteScriptAsync("(document.querySelector('a[href*=\"locale_preferences\"]')?.innerText||'').replace(/\\s+/g,' ').trim()")) ?? "";
                vm.EtsyRegionText = label.Length > 0 ? "Thị trường Etsy: " + label : "";
            }
            catch (Exception)
            {
                // Không đặt được vùng thì vẫn tìm bình thường (giá sẽ được quy đổi sang USD như ReSearch).
            }
        }

        private static async Task NavigateAndWaitAsync(Microsoft.Web.WebView2.Core.CoreWebView2 web, string url)
        {
            var done = new TaskCompletionSource();
            void OnDone(object? s, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e) => done.TrySetResult();
            web.NavigationCompleted += OnDone;
            try
            {
                web.Navigate(url);
                await Task.WhenAny(done.Task, Task.Delay(20000));
            }
            finally { web.NavigationCompleted -= OnDone; }
        }

        public FindProductView()
        {
            InitializeComponent();
            var vm = new FindProductViewModel();
            DataContext = vm;

            // ----- Etsy: tìm kiếm + thông tin bán hàng từng listing (giống ReSearch) -----
            _etsy = new SearchBrowser(EtsyBrowser, ReSearchView.EtsyScrapeScript);
            _etsy.Completed += json =>
            {
                if (json == null) { vm.SetEtsyResults(null, null); return; }
                var total = json.Value.GetProperty("total").GetString();
                vm.SetEtsyResults(ReSearchView.ParseEtsy(json.Value.GetProperty("items")), string.IsNullOrEmpty(total) ? null : total);
            };
            _etsy.Failed += msg => { vm.SetEtsyResults(null, null); vm.EtsyError = "Không khởi tạo được trình duyệt nhúng (cần Edge WebView2 Runtime): " + msg; };
            vm.EtsySearchRequested += async (_, _) =>
            {
                await EnsureEtsyRegionAsync(vm);
                await _etsy.NavigateAsync(vm.EtsyUrl);
            };

            _etsyDetails = new EtsyDetailLoader(EtsyDetailBrowser);
            vm.EtsySearchRequested += (_, _) => _etsyDetails.Cancel();
            _etsyDetails.ItemLoaded += vm.RefreshEtsyFilter;
            _etsyDetails.ItemLoaded += vm.RefreshEtsyConditions;
            vm.EtsyResultsReady += (_, _) => _etsyDetails.Restart(vm.EtsyItems.ToList());

            // ----- Amazon: trang tìm kiếm + brand/giá/ngày đăng/BSR từng sản phẩm -----
            _amazon = new SearchBrowser(AmazonSearchBrowser, AmazonScrapeScript);
            _amazon.Completed += json =>
            {
                if (json == null) { vm.SetAmazonResults(null, null); return; }
                var total = json.Value.GetProperty("total").GetString();
                vm.SetAmazonResults(ParseAmazon(json.Value.GetProperty("items")), string.IsNullOrEmpty(total) ? null : total);
            };
            _amazon.Failed += msg =>
            {
                vm.SetAmazonResults(null, null);
                vm.ProductsError = "Không khởi tạo được trình duyệt nhúng (cần Edge WebView2 Runtime): " + msg;
            };
            vm.AmazonSearchRequested += async (_, page) =>
            {
                await EnsureAmazonLocationAsync(vm);
                await _amazon.NavigateAsync(vm.AmazonUrl(page));
            };

            _amazonBrands = new AmazonBrandLoader(AmazonBrandBrowser);
            vm.AmazonHomeRequested += async (_, _) => await _amazonBrands.OpenHomeAsync();
            vm.AmazonLocationChanged += (_, _) => AmazonBrandLoader.ClearCache();
            _amazonBrands.UserActionNeeded += needed =>
            {
                vm.ShowAmazonBrowser = needed;
                vm.ProductsError = needed ? "Amazon yêu cầu xác nhận trước khi lấy brand: hãy bấm nút (Continue shopping / giải CAPTCHA) trong khung bên dưới, brand sẽ tự lấy tiếp." : null;
            };
            vm.DetailProvider = _amazonBrands.FetchDetailAsync;

            // Mở cửa sổ là tự lấy ngay áo thun mới nhất của Amazon và Etsy, không cần nhập từ khóa.
            Loaded += (_, _) =>
            {
                vm.SearchAmazonCommand.Execute(null);
                vm.SearchEtsyCommand.Execute(null);
            };

            // Đóng cửa sổ: dừng các tác vụ nền trước khi trình duyệt nhúng bị hủy.
            Closed += (_, _) =>
            {
                vm.Shutdown();
                _etsyDetails.Cancel();
                _amazonBrands.Shutdown();
            };
        }

        private static List<ProductItem> ParseAmazon(System.Text.Json.JsonElement items) =>
            items.EnumerateArray().Select(e =>
            {
                var p = new ProductItem
                {
                    Asin = e.GetProperty("asin").GetString() ?? "",
                    Title = e.GetProperty("title").GetString() ?? "",
                    ImageUrl = e.GetProperty("img").GetString(),
                };
                var price = e.GetProperty("price").GetString();
                if (!string.IsNullOrEmpty(price)) p.PriceText = CurrencyConverter.ToUsd(price);   // giá tạm từ trang tìm kiếm, được thay bằng giá ở trang sản phẩm
                return p;
            }).Where(p => p.Asin.Length > 0).ToList();

        /// <summary>Copy title / link vào clipboard; icon đổi thành dấu ✓ trong 1,5 giây để báo đã copy.</summary>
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

        /// <summary>Mở hộp thoại cài đặt AI (dùng chung với ReSearch).</summary>
        public void OpenSettings()
        {
            if (DataContext is FindProductViewModel vm)
                new SettingsDialog(vm.AiSettings) { Owner = this }.ShowDialog();
        }

        // Analyze: chuyển sản phẩm của dòng vừa bấm cho ViewModel (Amazon hoặc Etsy).
        private void AnalyzeProduct_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is FindProductViewModel vm && sender is FrameworkElement el)
                vm.AnalyzeCommand.Execute(el.DataContext);
        }

        private void EtsyOpenInChrome_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is FindProductViewModel vm && Uri.TryCreate(vm.EtsyUrl, UriKind.Absolute, out var uri))
                ReSearchView.OpenInChrome(uri);
        }

        private void AmazonOpenInChrome_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is FindProductViewModel vm && !string.IsNullOrWhiteSpace(vm.AmazonKeyword)
                && Uri.TryCreate(vm.AmazonUrl(1), UriKind.Absolute, out var uri))
                ReSearchView.OpenInChrome(uri);
        }

        // Bấm vào dòng sản phẩm Amazon (ngoài link title) -> lấy lại brand/thông tin của áo đó.
        private void ProductRow_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (DataContext is FindProductViewModel vm && sender is FrameworkElement el && el.DataContext is ProductItem p)
                vm.LoadBrandCommand.Execute(p);
        }

        private void ProductLink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            ReSearchView.OpenInChrome(e.Uri);
            e.Handled = true;
        }
    }
}
