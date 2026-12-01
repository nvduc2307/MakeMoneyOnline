using System.Globalization;

namespace ManageLogin.tools.reSearch.model
{
    /// <summary>Kết quả ước tính số bán 30 ngày của một listing Etsy.</summary>
    public record EtsyEstimate(double Mid, double Low, double High, string Confidence, string Basis);

    /// <summary>
    /// Ước tính số đơn 30 ngày gần nhất của một listing Etsy từ các tín hiệu công khai trên trang listing.
    /// Etsy KHÔNG công khai doanh số từng listing nên đây chỉ là ước tính để so sánh tương đối; hệ số review→đơn là giả định chưa kiểm chứng.
    ///
    /// Cách tính:
    ///  1. Tốc độ review: các review mới nhất kèm ngày (thường 4 cái) trải từ ngày cũ nhất tới hôm nay. Dùng khoảng đó (không dùng "Listed on"
    ///     vì đó là ngày gia hạn gần nhất chứ không phải ngày tạo) nên khoảng im lặng sau review cuối cũng kéo ước tính xuống.
    ///  2. Quy đổi review thành đơn: mỗi review ≈ 10 đơn (giả định).
    ///  3. Giỏ hàng: "In N carts" là tín hiệu đang có người sắp mua, làm mức sàn (N × 0.3 đơn).
    ///  4. Trần theo shop: không vượt 1.5 lần doanh số trung bình mỗi tháng của cả shop (tổng bán ÷ số tháng hoạt động).
    ///  5. Khoảng giá trị = 0.5× đến 2× điểm giữa, và độ tin cậy theo lượng dữ liệu (số review có ngày, tổng review, độ mới của review cuối,
    ///     doanh số shop, giỏ hàng).
    /// </summary>
    public static class EtsySalesEstimator
    {
        private const double SalesPerReview = 10;
        private const double CartConversion = 0.3;
        private const double ShopCapFactor = 1.5;
        private const double MinWindowDays = 14;

        public static EtsyEstimate? Estimate(int reviews, IReadOnlyList<DateTime> reviewDates, int? listedDays, int? carts,
                                             double? shopSales, int? shopAgeMonths, DateTime today)
        {
            double? fromReviews = null;
            var basis = new List<string>();

            if (reviews > 0)
            {
                if (reviewDates.Count > 0)
                {
                    var window = Math.Max(MinWindowDays, (today - reviewDates.Min()).TotalDays);
                    fromReviews = reviewDates.Count / window * 30 * SalesPerReview;
                    basis.Add($"{reviewDates.Count} review mới nhất trải trên {window:0} ngày");
                }
                else if (listedDays is { } days)
                {
                    // Không đọc được ngày review: quay về cách cũ (kém tin cậy vì ngày đăng có thể là ngày gia hạn).
                    fromReviews = reviews / Math.Max(MinWindowDays, days) * 30 * SalesPerReview;
                    basis.Add($"{reviews} review trên {days} ngày kể từ ngày đăng/gia hạn");
                }
            }

            double? fromCarts = carts is > 0 ? carts * CartConversion : null;
            if (fromCarts != null) basis.Add($"{carts} giỏ hàng");

            if (fromReviews == null && fromCarts == null) return null;
            var mid = Math.Max(fromReviews ?? 0, fromCarts ?? 0);

            if (shopSales is > 0 && shopAgeMonths is > 0)
            {
                var cap = shopSales.Value / shopAgeMonths.Value * ShopCapFactor;
                if (mid > cap)
                {
                    mid = cap;
                    basis.Add($"giới hạn theo trung bình shop ~{shopSales.Value / shopAgeMonths.Value:N0} đơn/tháng");
                }
            }

            var score = 0;
            if (reviewDates.Count >= 4) score++;
            if (reviews >= 10) score++;
            if (reviewDates.Count > 0 && (today - reviewDates.Max()).TotalDays <= 90) score++;
            if (shopSales is >= 1000) score++;
            if (carts != null) score++;
            // "Cao" đòi hỏi đủ nhiều review (>= 10): ít review thì dù các tín hiệu khác tốt, tốc độ review vẫn là mẫu nhỏ.
            var confidence = score >= 4 && reviews >= 10 ? "cao" : score >= 2 ? "trung bình" : "thấp";

            return new EtsyEstimate(mid, mid * 0.5, mid * 2, confidence, string.Join("; ", basis));
        }

        /// <summary>Đọc số kiểu Etsy: "26.7k", "5.9k", "1,234", "2M".</summary>
        public static double? ParseCount(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var t = text.Trim().Replace(",", "");
            var mult = 1.0;
            if (t.EndsWith("k", StringComparison.OrdinalIgnoreCase)) { mult = 1_000; t = t[..^1]; }
            else if (t.EndsWith("m", StringComparison.OrdinalIgnoreCase)) { mult = 1_000_000; t = t[..^1]; }
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n * mult : null;
        }

        /// <summary>Số đơn dạng gọn: dưới 1 ghi "&lt;1", còn lại làm tròn.</summary>
        public static string Format(double value) => value < 1 ? "<1" : Math.Round(value).ToString("N0", CultureInfo.InvariantCulture);
    }
}
