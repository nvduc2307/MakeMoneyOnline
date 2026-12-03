using System.Globalization;
using System.Text.Json;
using System.Windows.Media;
using ManageLogin.tools.reSearch.action;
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
        private record Detail(string Listed, string Reviews, string ShopSales, string Carts,
                              IReadOnlyList<string> ReviewDates, string ShopAge, string ShopRating, string ShopReviews);

        private const string Script = @"(() => {
  const t = document.body ? document.body.innerText : '';
  if (!/Add to cart/i.test(t)) return '';
  const pick = (re) => (t.match(re) || [])[1] || '';
  // Ngày của các review mới nhất của chính listing (phần ""Reviews for this item"").
  const a = t.indexOf('Reviews for this item');
  const end = a >= 0 ? t.indexOf('View all reviews', a) : -1;
  const section = a >= 0 ? t.slice(a, end > a ? end : a + 3000) : '';
  const dateRe = /(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]* \d{1,2}, 20\d\d/;
  const rdates = [];
  for (const chunk of section.split(/\d(?:\.\d)? out of 5 stars/)) {
    if (!/This item/.test(chunk)) continue;   // review của listing khác trong shop không tính
    const m = chunk.match(dateRe);
    if (m) rdates.push(m[0]);
  }
  const age = t.match(/(\d+)\s+(year|month)s?\s+on Etsy/i);
  const shop = t.match(/([\d.]+)\s*\(([\d.,]+[kKmM]?)\)[\s·]*([\d.,]+[kKmM]?)\s+sales/);
  return JSON.stringify({
    listed: pick(/Listed on ([A-Za-z]+ \d{1,2}, \d{4})/),
    reviews: pick(/\((\d[\d,]*)\s+reviews?\)/),
    shop: shop ? shop[3] : pick(/([\d.,]+[kKmM]?)\s+sales/),
    carts: pick(/In (\d+\+?) carts?/),
    rdates,
    age: age ? age[1] + ' ' + age[2].toLowerCase() : '',
    srating: shop ? shop[1] : '',
    sreviews: shop ? shop[2] : ''
  });
})()";

        private const string EstimateHint = "Ước tính đơn 30 ngày từ số review trong 30 ngày; khi đã có khoảng 30 ngày lịch sử thì dùng đơn/review đo được của shop. Etsy không công khai doanh số từng listing.";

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
                        string S(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                        var dates = r.TryGetProperty("rdates", out var rd) && rd.ValueKind == JsonValueKind.Array
                            ? rd.EnumerateArray().Select(d => d.GetString() ?? "").Where(d => d.Length > 0).ToList()
                            : new List<string>();
                        return new Detail(S("listed"), S("reviews"), S("shop"), S("carts"), dates, S("age"), S("srating"), S("sreviews"));
                    }
                }
                catch (Exception) { /* trang đang chuyển hướng: thử lại */ }
                await Task.Delay(700, ct);
            }
            return null;
        }

        private void Apply(EtsyItem item, Detail d)
        {
            var today = DateTime.Today;
            var parts = new List<string>();

            // "Listed on" của Etsy là ngày đăng HOẶC gia hạn gần nhất, không phải ngày tạo. Có review cũ hơn ngày đó thì listing đã tồn tại
            // lâu hơn: lấy tuổi lớn hơn (ít nhất bằng khoảng từ review cũ nhất tới nay) để lọc "ngày đăng" và hiển thị cho đúng.
            int? listedDays = null;
            if (DateTime.TryParseExact(d.Listed, "MMM d, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var listed))
                listedDays = Math.Max(1, (int)(today - listed).TotalDays);

            var reviewDates = d.ReviewDates
                .Select(x => DateTime.TryParseExact(x, "MMM d, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var rd) ? rd : (DateTime?)null)
                .Where(x => x != null).Select(x => x!.Value).ToList();
            int? reviewAgeDays = reviewDates.Count > 0 ? Math.Max(1, (int)(today - reviewDates.Min()).TotalDays) : null;

            var age = listedDays;
            if (reviewAgeDays != null && (age == null || reviewAgeDays > age)) age = reviewAgeDays;
            item.ListedDays = age;

            if (listedDays != null && reviewAgeDays != null && reviewAgeDays > listedDays + 7)
                parts.Add($"Đăng lại: {d.Listed} · tồn tại ≥ {reviewAgeDays} ngày");
            else if (listedDays != null)
                parts.Add($"Đăng: {d.Listed} ({listedDays} ngày)");
            else
                parts.Add("Đăng: không rõ");

            var reviews = int.TryParse(d.Reviews.Replace(",", ""), out var r) ? r : 0;
            item.Reviews = reviews;
            parts.Add($"{reviews} reviews");
            if (d.Carts.Length > 0) parts.Add($"{d.Carts} giỏ hàng");

            var shopSales = EtsySalesEstimator.ParseCount(d.ShopSales);
            int? shopAgeMonths = null;
            var shopBits = new List<string>();
            if (d.ShopSales.Length > 0) shopBits.Add($"{d.ShopSales} sales");
            if (d.ShopAge.Length > 0)
            {
                var ageParts = d.ShopAge.Split(' ');
                if (ageParts.Length == 2 && int.TryParse(ageParts[0], out var n))
                {
                    var isYear = ageParts[1].StartsWith("year");
                    shopAgeMonths = isYear ? n * 12 : n;
                    shopBits.Add(isYear ? $"{n} năm" : $"{n} tháng");
                }
            }
            if (d.ShopRating.Length > 0) shopBits.Add($"{d.ShopRating}★" + (d.ShopReviews.Length > 0 ? $" ({d.ShopReviews})" : ""));
            if (shopBits.Count > 0) parts.Add("Shop " + string.Join(" · ", shopBits));
            item.DetailLine = string.Join(" · ", parts);

            // Ghi ảnh chụp hôm nay trước, rồi mới đo: mốc so sánh là các ngày trước đó.
            EtsySnapshotStore.Record(item.Shop, shopSales, EtsySalesEstimator.ParseCount(d.ShopReviews), item.Id, reviews, today);
            var shopRatio = EtsySnapshotStore.ShopSalesPerReview(item.Shop);
            var listingDelta = EtsySnapshotStore.ListingReviewsLast30(item.Id);
            var estimate = shopRatio is { } perReview && listingDelta is { } delta
                ? EtsySalesEstimator.Calibrated(delta, perReview)
                : EtsySalesEstimator.FromReviewDates(reviewDates, today, shopSales, shopAgeMonths);

            if (estimate == null)
            {
                item.EstimateLine = "30 ngày gần nhất: chưa đủ dữ liệu để ước tính";
                item.EstimateBrush = Solid("#6B7280");
                item.EstimateTip = "Chưa có review và chưa có giỏ hàng nên chưa ước tính được. Etsy không công khai doanh số từng listing.";
                item.Est30 = null;
                ItemLoaded?.Invoke();
                return;
            }

            var (label, color) = estimate.Mid < 5 ? ("Thấp", "#6B7280") : estimate.Mid < 30 ? ("Trung bình", "#B45309") : ("Cao", "#047857");
            item.EstimateLine = estimate.LowerBound
                ? $"30 ngày gần nhất: ít nhất ~{EtsySalesEstimator.Format(estimate.Mid)} đơn · {label}"
                : $"30 ngày gần nhất: ~{EtsySalesEstimator.Format(estimate.Mid)} đơn " +
                  $"(khoảng {EtsySalesEstimator.Format(estimate.Low)}–{EtsySalesEstimator.Format(estimate.High)}, tin cậy {estimate.Confidence}) · {label}";
            item.EstimateBrush = Solid(color);
            item.EstimateTip = $"Cơ sở: {estimate.Basis}. Etsy không công khai doanh số từng listing: chỉ dùng để so sánh tương đối. " +
                               "Giỏ hàng hiện tại không tính vào số đơn. Ngày đăng của Etsy có thể là ngày gia hạn nên app dùng ngày review.";
            item.Est30 = estimate.Mid;
            ItemLoaded?.Invoke();   // gọi sau khi đã có đủ ngày đăng và ước tính (ReSearch lọc theo ngày, Find Product lọc/ sắp xếp)
        }

        private static Brush Solid(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }
    }
}
