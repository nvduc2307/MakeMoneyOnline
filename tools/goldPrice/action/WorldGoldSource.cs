using System.Globalization;
using System.IO;
using System.Text.Json;
using ManageLogin.tools.goldPrice.model;

namespace ManageLogin.tools.goldPrice.action
{
    /// <summary>
    /// Giá vàng thế giới. Giá hiện tại là giá spot XAU/USD của xaus.com (miễn phí, không cần khóa).
    /// Chart lấy từ Yahoo Finance (hợp đồng vàng tương lai COMEX, GC=F, thường lệch giá spot vài USD), ghép nhiều độ phân giải
    /// để phóng to vào bất kỳ ngày nào trong 2 năm gần nhất vẫn thấy diễn biến theo giờ:
    /// nến 5 phút cho 5 ngày gần nhất, nến 1 giờ cho 2 năm, nến ngày cho 10 năm.
    /// </summary>
    public static class WorldGoldSource
    {
        private const string XausSpotUrl = "https://xaus.com/api/v1/spot?currency=USD";
        private const string XausHistoryUrl = "https://xaus.com/api/v1/history?days=1825";
        private const string YahooChartUrl = "https://query1.finance.yahoo.com/v8/finance/chart/GC=F";

        public const string HistoryNote =
            "Nguồn: Yahoo Finance · hợp đồng vàng tương lai COMEX (GC=F), có thể lệch vài USD so với giá spot · "
            + "nến 5 phút cho 5 ngày gần nhất, 1 giờ cho 2 năm, 1 ngày cho các năm trước · USD/oz";

        /// <summary>Một phần dữ liệu chart: khoảng Yahoo, độ phân giải, và thời gian giữ trong bộ nhớ trước khi tải lại.</summary>
        private sealed record Part(string Range, string Interval, TimeSpan CacheFor);

        private static readonly Part Fine = new("5d", "5m", TimeSpan.FromMinutes(2));
        private static readonly Part Hourly = new("2y", "1h", TimeSpan.FromMinutes(30));
        private static readonly Part Daily = new("10y", "1d", TimeSpan.FromHours(6));

        private static readonly Dictionary<Part, (DateTimeOffset FetchedAt, List<GoldPricePoint> Points)> Cache = new();
        private static readonly SemaphoreSlim CacheGate = new(1, 1);

        /// <param name="UsdPerOunce">Giá spot USD/oz.</param>
        /// <param name="VndPerUsd">Tỷ giá USD→VND xaus.com trả kèm, dùng khi chưa có tỷ giá từ nguồn chính.</param>
        public sealed record Spot(double UsdPerOunce, DateTimeOffset AsOf, double? VndPerUsd);

        public static async Task<Spot> GetSpotAsync(CancellationToken ct)
        {
            using var doc = await GoldHttp.GetJsonAsync(XausSpotUrl, ct);
            var root = doc.RootElement;
            var price = GoldHttp.ReadNumber(root, "spot_usd_oz")
                        ?? (root.TryGetProperty("xau", out var xau) ? GoldHttp.ReadNumber(xau, "price") : null);
            if (price is not > 0) throw new InvalidDataException("xaus.com không trả giá spot.");

            var asOf = DateTimeOffset.TryParse(GoldHttp.ReadString(root, "price_as_of"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t)
                ? t
                : DateTimeOffset.Now;
            double? vnd = root.TryGetProperty("fx_rates", out var fx) ? GoldHttp.ReadNumber(fx, "VND") : null;
            return new Spot(price.Value, asOf, vnd is > 0 ? vnd : null);
        }

        /// <summary>
        /// Toàn bộ lịch sử cho chart, theo thứ tự thời gian: phần cũ dùng nến ngày, gần hơn dùng nến giờ, mới nhất dùng nến 5 phút.
        /// Phần nào tải lỗi thì phần thô hơn lấp vào; Yahoo lỗi hẳn thì dùng giá spot theo ngày của xaus.com.
        /// </summary>
        public static async Task<IReadOnlyList<GoldPricePoint>> GetHistoryAsync(CancellationToken ct)
        {
            var fineTask = TryGetPartAsync(Fine, ct);
            var hourlyTask = TryGetPartAsync(Hourly, ct);
            var dailyTask = TryGetPartAsync(Daily, ct);
            var fine = await fineTask;
            var hourly = await hourlyTask;
            var daily = await dailyTask;

            if (daily.Count == 0 && hourly.Count == 0 && fine.Count == 0)
                daily = await GetXausDailyAsync(ct);   // ném lỗi nếu cả nguồn dự phòng cũng hỏng

            var result = new List<GoldPricePoint>(daily.Count + hourly.Count + fine.Count);
            var hourlyStart = hourly.Count > 0 ? hourly[0].Time : DateTimeOffset.MaxValue;
            var fineStart = fine.Count > 0 ? fine[0].Time : DateTimeOffset.MaxValue;
            result.AddRange(daily.Where(p => p.Time < hourlyStart && p.Time < fineStart));
            result.AddRange(hourly.Where(p => p.Time < fineStart));
            result.AddRange(fine);
            return result;
        }

        private static async Task<List<GoldPricePoint>> TryGetPartAsync(Part part, CancellationToken ct)
        {
            await CacheGate.WaitAsync(ct);
            try
            {
                if (Cache.TryGetValue(part, out var cached) && DateTimeOffset.Now - cached.FetchedAt < part.CacheFor)
                    return cached.Points;
            }
            finally
            {
                CacheGate.Release();
            }

            try
            {
                var points = await GetYahooAsync(part.Range, part.Interval, ct);
                await CacheGate.WaitAsync(ct);
                try { Cache[part] = (DateTimeOffset.Now, points); }
                finally { CacheGate.Release(); }
                return points;
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Tải lỗi: dùng bản cũ nếu có, không thì để phần khác lấp vào.
                return Cache.TryGetValue(part, out var stale) ? stale.Points : new List<GoldPricePoint>();
            }
        }

        private static async Task<List<GoldPricePoint>> GetXausDailyAsync(CancellationToken ct)
        {
            using var doc = await GoldHttp.GetJsonAsync(XausHistoryUrl, ct);
            var points = new List<GoldPricePoint>();
            foreach (var p in doc.RootElement.GetProperty("points").EnumerateArray())
            {
                var close = GoldHttp.ReadNumber(p, "c");
                if (close is not > 0) continue;
                if (!DateTime.TryParseExact(GoldHttp.ReadString(p, "d"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
                points.Add(new GoldPricePoint(new DateTimeOffset(day), null, close));
            }
            points.Sort((a, b) => a.Time.CompareTo(b.Time));
            return points;
        }

        private static async Task<List<GoldPricePoint>> GetYahooAsync(string range, string interval, CancellationToken ct)
        {
            using var doc = await GoldHttp.GetJsonAsync($"{YahooChartUrl}?range={range}&interval={interval}", ct);
            var chart = doc.RootElement.GetProperty("chart");
            if (chart.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
                throw new InvalidDataException("Yahoo Finance báo lỗi: " + GoldHttp.ReadString(error, "description"));

            var points = new List<GoldPricePoint>();
            var result = chart.GetProperty("result")[0];
            if (!result.TryGetProperty("timestamp", out var timestamps)) return points;   // không có phiên nào trong khoảng này
            var closes = result.GetProperty("indicators").GetProperty("quote")[0].GetProperty("close");

            var count = Math.Min(timestamps.GetArrayLength(), closes.GetArrayLength());
            for (int i = 0; i < count; i++)
            {
                var close = GoldHttp.ReadNumber(closes[i]);
                if (close is not > 0) continue;   // Yahoo để null ở các nến không có giao dịch
                points.Add(new GoldPricePoint(DateTimeOffset.FromUnixTimeSeconds(timestamps[i].GetInt64()).ToLocalTime(), null, close));
            }
            points.Sort((a, b) => a.Time.CompareTo(b.Time));
            return points;
        }
    }
}
