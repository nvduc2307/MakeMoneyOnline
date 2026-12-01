using System.Globalization;
using System.IO;
using ManageLogin.tools.goldPrice.model;

namespace ManageLogin.tools.goldPrice.action
{
    /// <summary>
    /// Bảng giá công khai của Bảo Tín Minh Châu. Mỗi dòng có dạng {"@row":"23","@n_23":"NHẪN TRÒN TRƠN (...)","@k_23":"24k","@pb_23":"13380000",...};
    /// danh sách còn giữ vài lần cập nhật gần nhất trong ngày nên cùng một loại vàng có thể xuất hiện nhiều lần.
    /// </summary>
    public static class BtmcGoldSource
    {
        public const string Brand = "Bảo Tín Minh Châu";

        // Khóa công khai BTMC cấp để nhúng bảng giá lên website.
        private const string Url = "https://api.btmc.vn/api/BTMCAPI/getpricebtmc?key=3kd8ub1llcg9t45hnoh8hmn7t5kc2v";

        private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

        // Sau khi đổi tên về chữ thường, viết hoa lại tên riêng và chữ viết tắt.
        private static readonly (string From, string To)[] NameFixes =
        {
            ("vàng rồng thăng long", "Vàng Rồng Thăng Long"),
            ("rồng thăng long", "Rồng Thăng Long"),
            ("bản vị vàng", "Bản Vị Vàng"),
            ("đắc lộc", "Đắc Lộc"),
            ("vrtl", "VRTL"),
            ("btmc", "BTMC"),
            ("sjc", "SJC"),
        };

        /// <param name="Quotes">Giá mới nhất của từng loại vàng.</param>
        /// <param name="Recent">Các lần cập nhật trước đó trong ngày (theo Id loại vàng), dùng để bổ sung lịch sử.</param>
        public sealed record Result(IReadOnlyList<GoldQuote> Quotes, IReadOnlyDictionary<string, IReadOnlyList<GoldPricePoint>> Recent);

        public static async Task<Result> GetAsync(CancellationToken ct)
        {
            using var doc = await GoldHttp.GetJsonAsync(Url, ct);
            var rows = doc.RootElement.GetProperty("DataList").GetProperty("Data");

            var entries = new List<(string Name, DateTimeOffset Time, double Buy, double Sell)>();
            foreach (var row in rows.EnumerateArray())
            {
                var id = GoldHttp.ReadString(row, "@row");
                if (id == null) continue;
                var name = GoldHttp.ReadString(row, $"@n_{id}")?.Trim();
                var karat = GoldHttp.ReadString(row, $"@k_{id}");
                var buy = GoldHttp.ReadNumber(row, $"@pb_{id}");
                var sell = GoldHttp.ReadNumber(row, $"@ps_{id}");
                var time = GoldUnits.ParseVietnamTime(GoldHttp.ReadString(row, $"@d_{id}"));

                // Dòng không ghi tuổi vàng là bạc; dòng giá bán 0 là chỉ thu mua.
                if (string.IsNullOrEmpty(name) || string.IsNullOrWhiteSpace(karat) || buy is not > 0 || sell is not > 0 || time == null) continue;
                // BTMC niêm yết vàng theo đồng/chỉ.
                entries.Add((name, time.Value, buy.Value * GoldUnits.ChiPerLuong, sell.Value * GoldUnits.ChiPerLuong));
            }

            // Vàng BTMC đều là 24K nên quy ra lượng phải gần bằng nhau. Dòng lệch hẳn (như "ĐỒNG XU VRTL 0.1" niêm yết giá
            // mỗi đồng xu 0,1 chỉ) không theo đơn vị chỉ, bỏ qua để không hiện sai.
            if (entries.Count > 0)
            {
                var median = entries.Select(e => e.Sell).OrderBy(v => v).ElementAt(entries.Count / 2);
                entries.RemoveAll(e => e.Sell < median * 0.5 || e.Sell > median * 2);
            }

            var quotes = new List<GoldQuote>();
            var recent = new Dictionary<string, IReadOnlyList<GoldPricePoint>>();
            foreach (var group in entries.GroupBy(e => e.Name))
            {
                var ordered = group.OrderBy(e => e.Time).ToList();
                var latest = ordered[^1];
                var product = new GoldProduct($"btmc:{GoldUnits.Slug(group.Key)}", PrettyName(group.Key), Brand, GoldMarket.Domestic);
                quotes.Add(new GoldQuote(product, latest.Buy, latest.Sell, latest.Time));
                recent[product.Id] = ordered.Select(e => new GoldPricePoint(e.Time, e.Buy, e.Sell)).ToList();
            }

            if (quotes.Count == 0) throw new InvalidDataException("BTMC trả về bảng giá không có dòng vàng nào.");
            return new Result(quotes, recent);
        }

        /// <summary>"TRANG SỨC VÀNG RỒNG THĂNG LONG 99.9 (Vàng BTMC)" → "Trang sức Vàng Rồng Thăng Long 99.9".</summary>
        private static string PrettyName(string raw)
        {
            var main = raw;
            var paren = raw.IndexOf(" (", StringComparison.Ordinal);
            if (paren > 0) main = raw[..paren];
            main = main.Trim().ToLower(Vi);
            if (main.Length == 0) return raw;

            var text = char.ToUpper(main[0], Vi) + main[1..];
            foreach (var (from, to) in NameFixes)
                text = text.Replace(from, to, StringComparison.OrdinalIgnoreCase);
            return text;
        }
    }
}
