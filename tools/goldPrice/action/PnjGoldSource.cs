using System.IO;
using ManageLogin.tools.goldPrice.model;

namespace ManageLogin.tools.goldPrice.action
{
    /// <summary>
    /// Bảng giá vàng công khai của PNJ. Có cả vàng miếng SJC (giá trùng với giá SJC niêm yết), nhẫn trơn PNJ và vàng nữ trang.
    /// API này chỉ trả giá hiện tại, không có lịch sử.
    /// </summary>
    public static class PnjGoldSource
    {
        public const string Brand = "PNJ";
        private const string Url = "https://edge-api.pnj.io/ecom-frontend/v1/get-gold-price?zone=00";

        // PNJ niêm yết theo nghìn đồng/chỉ: 13750 nghĩa là 13.750.000 đ/chỉ = 137.500.000 đ/lượng.
        private const double ToVndPerLuong = 1000 * GoldUnits.ChiPerLuong;

        public static async Task<IReadOnlyList<GoldQuote>> GetQuotesAsync(CancellationToken ct)
        {
            using var doc = await GoldHttp.GetJsonAsync(Url, ct);
            var root = doc.RootElement;
            var updatedAt = GoldUnits.ParseVietnamTime(GoldHttp.ReadString(root, "updateDate")) ?? DateTimeOffset.Now;

            var quotes = new List<GoldQuote>();
            if (root.TryGetProperty("data", out var data))
            {
                foreach (var item in data.EnumerateArray())
                {
                    var code = GoldHttp.ReadString(item, "masp")?.Trim();
                    var name = GoldHttp.ReadString(item, "tensp")?.Trim();
                    var buy = GoldHttp.ReadNumber(item, "giamua");
                    var sell = GoldHttp.ReadNumber(item, "giaban");
                    // Bỏ các dòng chỉ thu mua (vàng nguyên liệu): không có giá bán.
                    if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name) || buy is not > 0 || sell is not > 0) continue;

                    var product = new GoldProduct($"pnj:{code}", name, Brand, GoldMarket.Domestic);
                    quotes.Add(new GoldQuote(product, buy.Value * ToVndPerLuong, sell.Value * ToVndPerLuong, updatedAt));
                }
            }

            if (quotes.Count == 0) throw new InvalidDataException("PNJ trả về bảng giá rỗng.");
            return quotes;
        }
    }
}
