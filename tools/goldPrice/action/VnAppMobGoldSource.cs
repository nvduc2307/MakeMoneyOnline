using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using ManageLogin.tools.goldPrice.model;

namespace ManageLogin.tools.goldPrice.action
{
    /// <summary>
    /// Giá vàng SJC (do công ty SJC niêm yết) qua API của VNAppMob, nguồn duy nhất tìm được có lịch sử giá trong nước.
    /// Dữ liệu có từ 23/01/2026, tối đa một mức giá mỗi ngày (chụp khoảng 9h sáng), thiếu các ngày nghỉ lễ.
    /// Mỗi bản ghi có dạng {"datetime":"1794621607","buy_1l":"134500000.0","sell_1l":"137500000.0","buy_nhan1c":...}, giá VND/lượng.
    /// </summary>
    public static class VnAppMobGoldSource
    {
        public const string Brand = "SJC";
        private const string Url = "https://vapi.vnappmob.com/api/v2/gold/sjc";

        // Lấy dư để chart Năm luôn đủ dữ liệu; cửa hàng lịch sử tự bỏ điểm quá cũ.
        private static readonly TimeSpan HistorySpan = TimeSpan.FromDays(2 * 365);

        /// <summary>Trường giá trong bản ghi ↔ loại vàng hiển thị.</summary>
        private static readonly (string Field, GoldProduct Product)[] Products =
        {
            ("1l", new GoldProduct("sjc:1l", "Vàng miếng SJC (1L, 10L, 1KG)", Brand, GoldMarket.Domestic)),
            ("nhan1c", new GoldProduct("sjc:nhan1c", "Nhẫn SJC 99,99 (1 chỉ)", Brand, GoldMarket.Domestic)),
            ("nutrang_9999", new GoldProduct("sjc:nutrang9999", "Nữ trang SJC 99,99", Brand, GoldMarket.Domestic)),
        };

        /// <param name="Quotes">Giá mới nhất của từng loại vàng.</param>
        /// <param name="History">Lịch sử theo Id loại vàng (rỗng khi không yêu cầu lịch sử).</param>
        public sealed record Result(IReadOnlyList<GoldQuote> Quotes, IReadOnlyDictionary<string, IReadOnlyList<GoldPricePoint>> History);

        /// <param name="includeHistory">true: tải toàn bộ lịch sử (vài trăm bản ghi); false: chỉ bản ghi mới nhất.</param>
        public static async Task<Result> GetAsync(bool includeHistory, CancellationToken ct)
        {
            var url = Url;
            if (includeHistory)
            {
                // Phải truyền cả date_from và date_to (giây Unix); thiếu một trong hai thì API chỉ trả bản ghi mới nhất.
                var now = DateTimeOffset.Now;
                url += $"?date_from={(now - HistorySpan).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)}"
                       + $"&date_to={now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)}";
            }

            using var doc = await GetWithKeyAsync(url, ct);
            var records = new List<(DateTimeOffset Time, JsonElement Row)>();
            foreach (var row in doc.RootElement.GetProperty("results").EnumerateArray())
            {
                if (!long.TryParse(GoldHttp.ReadString(row, "datetime"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)) continue;
                records.Add((DateTimeOffset.FromUnixTimeSeconds(seconds).ToLocalTime(), row));
            }
            if (records.Count == 0) throw new InvalidDataException("VNAppMob không trả về giá SJC.");
            records.Sort((a, b) => a.Time.CompareTo(b.Time));

            var quotes = new List<GoldQuote>();
            var history = new Dictionary<string, IReadOnlyList<GoldPricePoint>>();
            foreach (var (field, product) in Products)
            {
                var points = new List<GoldPricePoint>();
                foreach (var (time, row) in records)
                {
                    var buy = GoldHttp.ReadNumber(row, "buy_" + field);
                    var sell = GoldHttp.ReadNumber(row, "sell_" + field);
                    if (buy is > 0 && sell is > 0) points.Add(new GoldPricePoint(time, buy, sell));
                }
                if (points.Count == 0) continue;

                var latest = points[^1];
                quotes.Add(new GoldQuote(product, latest.Buy!.Value, latest.Sell!.Value, latest.Time));
                if (includeHistory) history[product.Id] = points;
            }

            if (quotes.Count == 0) throw new InvalidDataException("Bản ghi giá SJC của VNAppMob không có giá mua/bán.");
            return new Result(quotes, history);
        }

        /// <summary>Gọi API bằng khóa đang có; bị từ chối (khóa hết hạn hoặc bị thu hồi) thì xin khóa mới và thử lại một lần.</summary>
        private static async Task<JsonDocument> GetWithKeyAsync(string url, CancellationToken ct)
        {
            var key = await VnAppMobKeyStore.GetAsync(renew: false, ct);
            try
            {
                return await GoldHttp.GetJsonAsync(url, ct, key);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                key = await VnAppMobKeyStore.GetAsync(renew: true, ct);
                return await GoldHttp.GetJsonAsync(url, ct, key);
            }
        }
    }
}
