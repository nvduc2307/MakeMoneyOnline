using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using ManageLogin.tools.reSearch.model;
using Microsoft.Web.WebView2.Wpf;

namespace ManageLogin.tools.reSearch.view
{
    /// <summary>
    /// Mở trang sản phẩm Amazon (/dp/ASIN) trong một WebView2 ẩn (trình duyệt thật) rồi đọc brand, giá, ngày đăng, BSR, số đánh giá...
    /// HttpClient của .NET bị Amazon chặn (trả trang "Continue shopping"/CAPTCHA) dù cùng máy, cùng IP với trình duyệt thì vẫn vào được.
    /// Chạy từng ASIN một, cách nhau 1-2 giây; kết quả thành công được nhớ lại.
    /// </summary>
    public sealed class AmazonBrandLoader
    {
        // Trả về chuỗi JSON {state, brand, price, first, bsr, ratings, bought}. state: OK | CAPTCHA | "" (trang chưa vẽ xong).
        private const string Script = @"(() => {
  const t = document.body ? document.body.innerText : '';
  if (document.querySelector('form[action*=""validateCaptcha""]') || /Type the characters you see|Robot Check/i.test(t))
    return JSON.stringify({ state: 'CAPTCHA' });
  if (!document.getElementById('productTitle') && !/Add to Cart/i.test(t)) return '';

  let brand = '';
  const a = document.querySelector('#bylineInfo');
  if (a && a.innerText.trim()) brand = a.innerText.trim();
  else {
    const l = document.querySelector('a[href*=""field-brandtextbin""]');
    const m = l && l.href.match(/field-brandtextbin=([^&]+)/);
    if (m) brand = decodeURIComponent(m[1].replace(/\+/g, ' '));
  }
  // Giá ở khung mua hàng (priceToPay), không phải giá đầu tiên trong trang: trang còn nhiều giá của kiểu áo khác và sản phẩm gợi ý.
  const titleEl = document.getElementById('productTitle');
  const isRelated = (el) => !!el.closest('.a-carousel-container, [data-a-carousel-options], [id*=""sims""], [id*=""sponsored""], [id*=""similar""], [id*=""sp_detail""], #rhf, #navFooter');
  let priceEl = document.querySelector('#apex_desktop .priceToPay .a-offscreen') || document.querySelector('.priceToPay .a-offscreen')
    || document.querySelector('#corePrice_feature_div .a-offscreen') || document.querySelector('#corePrice_desktop .a-offscreen')
    || document.querySelector('#price-block-text .a-offscreen') || document.querySelector('#price_inside_buybox');
  if (!priceEl && titleEl) {
    // Dự phòng: giá đầu tiên nằm SAU tiêu đề sản phẩm, đang hiển thị và không thuộc mục gợi ý/quảng cáo/băng chuyền.
    priceEl = [...document.querySelectorAll('.a-price .a-offscreen')].find((e) =>
      (titleEl.compareDocumentPosition(e) & Node.DOCUMENT_POSITION_FOLLOWING) && !isRelated(e) && e.closest('.a-price').offsetParent !== null);
  }
  let price = priceEl ? (priceEl.textContent || '').trim() : '';
  if (!price) {
    // Dự phòng cuối: đọc giá từ chữ hiển thị, lấy giá đầu tiên ngay sau tiêu đề sản phẩm (cách này không phụ thuộc cấu trúc thẻ HTML).
    const head = titleEl ? titleEl.innerText.trim().slice(0, 30) : '';
    const from = head ? Math.max(0, t.indexOf(head)) : 0;
    const pm = t.slice(from, from + 1500).match(/(?:US\s?)?\$\s?\d[\d,]*(?:\.\d{2})?|(?:VND|USD|EUR|GBP)\s?\d[\d,.]*|[₫€£]\s?\d[\d,.]*/);
    if (pm) price = pm[0].trim();
  }
  if (!price && !__FINAL__) return '';
  const pick = (re) => (t.match(re) || [])[1] || '';
  const bsrMatch = t.match(/Best Sellers Rank[\s\S]{0,60}?#([\d,]+)\s+in\s+Clothing, Shoes & Jewelry/i) || t.match(/Best Sellers Rank[\s\S]{0,60}?#([\d,]+)/i);
  return JSON.stringify({
    state: 'OK', brand, price,
    first: pick(/Date First Available[\s‎‏:]*([A-Za-z]+ \d{1,2}, \d{4})/i),
    bsr: bsrMatch ? bsrMatch[1] : '',
    ratings: pick(/([\d,]+)\s+(?:global\s+)?ratings?/i),
    bought: pick(/([\d.,]+[KkMm]?\+?)\s+bought in past month/i),
    dbg: price ? '' : JSON.stringify({
      afterTitle: t.slice(Math.max(0, titleEl ? t.indexOf(titleEl.innerText.trim().slice(0, 30)) : 0), (titleEl ? t.indexOf(titleEl.innerText.trim().slice(0, 30)) : 0) + 700),
      prices: [...document.querySelectorAll('.a-price, [class*=price], [id*=price]')].slice(0, 12).map((e) => ({
        text: (e.innerText || '').slice(0, 40), visible: e.offsetParent !== null, tag: e.tagName, id: e.id, cls: String(e.className).slice(0, 60),
        up: [e.parentElement, e.parentElement && e.parentElement.parentElement].map((p) => p ? p.id + '.' + String(p.className).slice(0, 40) : '')
      }))
    })
  });
})()";

        private static readonly ConcurrentDictionary<string, AmazonDetail> Cache = new();

        private readonly WebView2 _browser;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private bool _ready;
        private TaskCompletionSource? _navigated;
        private DateTime _last = DateTime.MinValue;

        public AmazonBrandLoader(WebView2 browser) => _browser = browser;

        private readonly CancellationTokenSource _shutdown = new();
        private bool _closed;

        /// <summary>Gọi khi cửa sổ đóng: hủy mọi lần đọc đang chờ và không nhận thêm yêu cầu.</summary>
        public void Shutdown()
        {
            _closed = true;
            _shutdown.Cancel();
        }

        /// <summary>true khi Amazon đòi người dùng tự xác nhận (view hiện khung trình duyệt); false khi xong hoặc hết hạn.</summary>
        public event Action<bool>? UserActionNeeded;

        /// <summary>Trả về thông tin sản phẩm, hoặc null nếu không lấy được (Amazon đòi xác nhận mà người dùng chưa làm, hoặc trang lỗi).</summary>
        public async Task<AmazonDetail?> FetchDetailAsync(string asin, CancellationToken ct)
        {
            if (_closed) throw new OperationCanceledException();
            if (Cache.TryGetValue(asin, out var cached)) return cached;
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _shutdown.Token);
            ct = linked.Token;

            await _gate.WaitAsync(ct);
            try
            {
                if (Cache.TryGetValue(asin, out cached)) return cached;

                var gap = TimeSpan.FromMilliseconds(Random.Shared.Next(1000, 2000)) - (DateTime.UtcNow - _last);
                if (gap > TimeSpan.Zero) await Task.Delay(gap, ct);

                await EnsureReadyAsync();

                _navigated = new TaskCompletionSource();
                _browser.CoreWebView2.Navigate($"https://www.amazon.com/dp/{asin}");
                await Task.WhenAny(_navigated.Task, Task.Delay(20000, ct));
                ct.ThrowIfCancellationRequested();

                var data = await ReadAsync(ct);

                // Amazon đòi xác nhận (trang "Continue shopping" / CAPTCHA): không tự vượt, mà hiện khung trình duyệt để người dùng
                // tự bấm, rồi chờ trang chuyển sang sản phẩm (tối đa 2 phút).
                if (data?.State == "CAPTCHA")
                {
                    UserActionNeeded?.Invoke(true);
                    try
                    {
                        for (var wait = 0; wait < 120 && data?.State == "CAPTCHA"; wait++)
                        {
                            await Task.Delay(1000, ct);
                            data = await ReadAsync(ct, attempts: 1);
                        }
                    }
                    finally
                    {
                        UserActionNeeded?.Invoke(false);
                    }
                }
                _last = DateTime.UtcNow;

                if (data is not { State: "OK" }) return null;

                // Không tìm được giá: ghi lại những gì thấy trên trang để chỉnh bộ chọn giá (chỉ là chữ của trang sản phẩm công khai).
                if (data.Price.Length == 0 && data.Dbg.Length > 0)
                {
                    try
                    {
                        File.AppendAllText(Path.Combine(Path.GetTempPath(), "merch-amazon-price-debug.txt"),
                            $"=== {asin} {DateTime.Now:HH:mm:ss}{Environment.NewLine}{data.Dbg}{Environment.NewLine}{Environment.NewLine}");
                    }
                    catch { /* bỏ qua lỗi ghi file */ }
                }

                var brand = Regex.Replace(data.Brand, @"^Brand:\s*", "");
                brand = Regex.Replace(brand, @"^Visit the\s+(.*?)\s+Store$", "$1").Trim();
                var detail = new AmazonDetail(
                    brand, data.Price, data.First,
                    long.TryParse(data.Bsr.Replace(",", ""), out var bsr) ? bsr : null,
                    int.TryParse(data.Ratings.Replace(",", ""), out var ratings) ? ratings : 0,
                    data.Bought);
                if (brand.Length > 0) Cache[asin] = detail;   // chỉ nhớ khi đọc được brand, để còn thử lại nếu trang chưa đủ
                return detail;
            }
            catch (Exception) when (_closed)
            {
                throw new OperationCanceledException();   // cửa sổ đã đóng, trình duyệt nhúng không còn dùng được
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task EnsureReadyAsync()
        {
            if (_ready) return;
            await _browser.EnsureCoreWebView2Async();
            _browser.CoreWebView2.NavigationCompleted += (_, _) => _navigated?.TrySetResult();
            // Hiện giá bằng USD (cookie tùy chọn tiền tệ của chính trang Amazon), thay vì theo vị trí đặt hàng.
            var cookies = _browser.CoreWebView2.CookieManager;
            cookies.AddOrUpdateCookie(cookies.CreateCookie("i18n-prefs", "USD", ".amazon.com", "/"));
            _ready = true;
        }

        /// <summary>
        /// Mở trang chủ Amazon trong khung trình duyệt để người dùng tự đặt "Deliver to" sang một địa chỉ Mỹ (ví dụ zip 10001).
        /// Vị trí giao hàng mặc định (Việt Nam) khiến Amazon ẩn giá của áo Merch ("cannot be shipped to your selected delivery location").
        /// </summary>
        public async Task OpenHomeAsync()
        {
            await _gate.WaitAsync();
            try
            {
                await EnsureReadyAsync();
                _browser.CoreWebView2.Navigate("https://www.amazon.com/");
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>Bỏ các kết quả đã nhớ (sau khi đổi vị trí giao hàng, giá lấy trước đó không còn đúng).</summary>
        public static void ClearCache() => Cache.Clear();

        /// <summary>Chỉ lấy brand (tương thích nơi chỉ cần brand); null nếu không lấy được hoặc không có brand.</summary>
        public async Task<string?> FetchBrandAsync(string asin, CancellationToken ct)
        {
            var d = await FetchDetailAsync(asin, ct);
            return d is { Brand.Length: > 0 } ? d.Brand : null;
        }

        private sealed record PageData(string State, string Brand, string Price, string First, string Bsr, string Ratings, string Bought, string Dbg);

        private async Task<PageData?> ReadAsync(CancellationToken ct, int attempts = 8)
        {
            for (var attempt = 0; attempt < attempts; attempt++)
            {
                try
                {
                    // Lần đọc cuối (final) mới chấp nhận trang không có giá; các lần đầu chờ giá hiện ra (Amazon vẽ giá bằng JavaScript).
                    var raw = await _browser.CoreWebView2.ExecuteScriptAsync(Script.Replace("__FINAL__", attempt == attempts - 1 ? "true" : "false"));
                    var json = JsonSerializer.Deserialize<string>(raw);
                    if (!string.IsNullOrEmpty(json))
                    {
                        using var doc = JsonDocument.Parse(json);
                        var r = doc.RootElement;
                        string S(string name) => r.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
                        return new PageData(S("state"), S("brand"), S("price"), S("first"), S("bsr"), S("ratings"), S("bought"), S("dbg"));
                    }
                }
                catch (Exception) { /* trang đang chuyển hướng: thử lại */ }
                await Task.Delay(600, ct);
            }
            return null;
        }
    }
}
