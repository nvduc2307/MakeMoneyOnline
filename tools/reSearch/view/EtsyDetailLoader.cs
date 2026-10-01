using System.Globalization;
using System.Text.Json;
using System.Windows.Media;
using ManageLogin.tools.reSearch.model;
using Microsoft.Web.WebView2.Wpf;

namespace ManageLogin.tools.reSearch.view
{
    /// <summary>
    /// Mở lần lượt trang listing Etsy trong một WebView2 ẩn để lấy ngày đăng, số review, số giỏ hàng và tổng bán của shop,
    /// rồi ước tính số bán 30 ngày gần nhất. Etsy không công khai doanh số từng listing nên phần 30 ngày chỉ là ước tính.
    /// Chạy tuần tự, cách nhau 1-2 giây; bị chặn liên tiếp thì dừng để khỏi làm Etsy nghi ngờ.
    /// </summary>
    public sealed class EtsyDetailLoader
    {
        private record Detail(string Listed, string Reviews, string ShopSales, string Carts);

        private const string Script = @"(() => {
  const t = document.body ? document.body.innerText : '';
  if (!/Add to cart/i.test(t)) return '';
  const pick = (re) => (t.match(re) || [])[1] || '';
  return JSON.stringify({
    listed: pick(/Listed on ([A-Za-z]+ \d{1,2}, \d{4})/),
    reviews: pick(/\((\d[\d,]*)\s+reviews?\)/),
    shop: pick(/([\d.,]+[kKmM]?)\s+sales/),
    carts: pick(/In (\d+\+?) carts?/)
  });
})()";

        private const string EstimateHint = "Ước tính = số review × 10, quy đổi theo số ngày đã đăng. Etsy không công khai doanh số từng listing.";

        private static readonly Dictionary<string, Detail> Cache = new();

        private readonly WebView2 _browser;
        private CancellationTokenSource? _cts;
        private bool _ready;
        private TaskCompletionSource? _navigated;

        public EtsyDetailLoader(WebView2 browser) => _browser = browser;

        public static string Hint => EstimateHint;

        /// <summary>Phát ra mỗi khi một listing có xong ngày đăng (để lọc lại theo số ngày).</summary>
        public event Action? ItemLoaded;

        /// <summary>Dừng lần tải đang chạy (khi bắt đầu tìm kiếm mới).</summary>
        public void Cancel()
        {
            _cts?.Cancel();
            _cts = null;
        }

        /// <summary>Bỏ việc đang làm và tải thông tin cho danh sách mới.</summary>
        public async void Restart(IReadOnlyList<EtsyItem> items)
        {
            Cancel();
            var cts = _cts = new CancellationTokenSource();
            await RunAsync(items, cts.Token);
        }

        private async Task RunAsync(IReadOnlyList<EtsyItem> items, CancellationToken ct)
        {
            var pending = items.Where(i => !Cache.ContainsKey(i.Id)).ToList();
            foreach (var cached in items.Where(i => Cache.ContainsKey(i.Id))) Apply(cached, Cache[cached.Id]);

            var random = new Random();
            var failures = 0;
            try
            {
                if (pending.Count > 0) await EnsureReadyAsync();

                for (var n = 0; n < pending.Count; n++)
                {
                    ct.ThrowIfCancellationRequested();
                    var item = pending[n];
                    var detail = await FetchAsync(item.Id, ct);

                    if (detail == null)
                    {
                        item.DetailLine = "Không đọc được thông tin bán hàng";
                        if (++failures >= 3)
                        {
                            foreach (var rest in pending.Skip(n + 1))
                                rest.DetailLine = "Bỏ qua do Etsy đang chặn (mở Etsy, giải CAPTCHA rồi bấm Tải lại)";
                            return;
                        }
                    }
                    else
                    {
                        failures = 0;
                        Cache[item.Id] = detail;
                        Apply(item, detail);
                    }

                    await Task.Delay(random.Next(1200, 2200), ct);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                foreach (var item in pending.Where(i => i.EstimateLine.Length == 0 && i.DetailLine.StartsWith("Đang")))
                    item.DetailLine = "Không tải được thông tin bán hàng: " + ex.Message;
            }
        }

        private async Task EnsureReadyAsync()
        {
            if (_ready) return;
            await _browser.EnsureCoreWebView2Async();
            _browser.CoreWebView2.NavigationCompleted += (_, _) => _navigated?.TrySetResult();
            _ready = true;
        }

        private async Task<Detail?> FetchAsync(string id, CancellationToken ct)
        {
            _navigated = new TaskCompletionSource();
            _browser.CoreWebView2.Navigate($"https://www.etsy.com/listing/{id}");
            await Task.WhenAny(_navigated.Task, Task.Delay(20000, ct));
            ct.ThrowIfCancellationRequested();

            for (var attempt = 0; attempt < 8; attempt++)
            {
                try
                {
                    var raw = await _browser.CoreWebView2.ExecuteScriptAsync(Script);
                    var json = JsonSerializer.Deserialize<string>(raw);
                    if (!string.IsNullOrEmpty(json))
                    {
                        using var doc = JsonDocument.Parse(json);
                        var r = doc.RootElement;
                        return new Detail(r.GetProperty("listed").GetString() ?? "", r.GetProperty("reviews").GetString() ?? "",
                                          r.GetProperty("shop").GetString() ?? "", r.GetProperty("carts").GetString() ?? "");
                    }
                }
                catch (Exception) { /* trang đang chuyển hướng: thử lại */ }
                await Task.Delay(700, ct);
            }
            return null;
        }

        private void Apply(EtsyItem item, Detail d)
        {
            var parts = new List<string>();
            int? days = null;
            if (DateTime.TryParseExact(d.Listed, "MMM d, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var listed))
            {
                days = Math.Max(1, (int)(DateTime.Today - listed).TotalDays);
                parts.Add($"Đăng: {d.Listed} ({days} ngày)");
            }
            else parts.Add("Đăng: không rõ");
            item.ListedDays = days;
            ItemLoaded?.Invoke();

            var reviews = int.TryParse(d.Reviews.Replace(",", ""), out var r) ? r : 0;
            parts.Add($"{reviews} reviews");
            if (d.Carts.Length > 0) parts.Add($"{d.Carts} giỏ hàng");
            if (d.ShopSales.Length > 0) parts.Add($"Shop {d.ShopSales} sales");
            item.DetailLine = string.Join(" · ", parts);

            if (reviews == 0 || days == null)
            {
                item.EstimateLine = "30 ngày gần nhất: chưa đủ dữ liệu để ước tính";
                item.EstimateBrush = Solid("#6B7280");
                return;
            }

            var total = reviews * 10.0;
            var est30 = days <= 30 ? total : total * 30.0 / days.Value;
            var (label, color) = est30 < 5 ? ("Thấp", "#6B7280") : est30 < 30 ? ("Trung bình", "#B45309") : ("Cao", "#047857");
            item.EstimateLine = $"30 ngày gần nhất: ~{Math.Round(est30)} đơn (ước tính) · {label}";
            item.EstimateBrush = Solid(color);
        }

        private static Brush Solid(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }
    }
}
