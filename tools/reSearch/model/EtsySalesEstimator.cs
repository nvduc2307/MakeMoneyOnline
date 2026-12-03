using System.Globalization;

namespace ManageLogin.tools.reSearch.model
{
    /// <summary>
    /// Kết quả ước tính số bán 30 ngày của một listing Etsy. LowerBound = true: chỉ biết là ít nhất Mid (còn review cũ hơn chưa thấy).
    /// </summary>
    public record EtsyEstimate(double Mid, double Low, double High, string Confidence, string Basis, bool LowerBound);

    /// <summary>
    /// Ước tính số đơn 30 ngày gần nhất của một listing Etsy. Etsy KHÔNG công khai doanh số từng listing nên đây chỉ là ước tính.
    ///
    /// Có hai cách, ưu tiên cách đo được:
    ///  1. Lịch sử đã lưu (EtsySnapshotStore, sau ~30 ngày): đơn/review của chính shop × số review của listing trong 30 ngày.
    ///  2. Chưa có lịch sử: đếm review có ngày trên trang listing trong 30 ngày, nhân 10 đơn/review (giả định chưa kiểm chứng).
    ///     Trang chỉ hiện các review mới nhất: nếu review cũ nhất đã quá 30 ngày thì số đếm là đủ, không thì chỉ là cận dưới.
    /// Giỏ hàng ("In N carts") không cộng vào số đơn: đó là trạng thái hiện tại, không cùng khoảng 30 ngày; chỉ hiển thị riêng.
    /// </summary>
    public static class EtsySalesEstimator
    {
        private const double SalesPerReview = 10;   // giả định chưa kiểm chứng, chỉ dùng khi chưa có lịch sử của shop
        private const double ShopCapFactor = 1.5;
        private const int WindowDays = 30;

        /// <summary>Cách 2: từ các review có ngày trên trang listing.</summary>
        public static EtsyEstimate? FromReviewDates(IReadOnlyList<DateTime> reviewDates, DateTime today, double? shopSales, int? shopAgeMonths)
        {
            if (reviewDates.Count == 0) return null;

            var inWindow = reviewDates.Count(d => (today - d).TotalDays <= WindowDays);
            var complete = (today - reviewDates.Min()).TotalDays > WindowDays;   // đã thấy review cũ hơn 30 ngày → mọi review trong 30 ngày đều đã đếm
            var mid = inWindow * SalesPerReview;
            var basis = new List<string>
            {
                $"{inWindow} review trong 30 ngày" + (complete ? "" : " (còn review cũ hơn chưa thấy, đây là cận dưới)"),
                "mỗi review ≈ 10 đơn (giả định)"
            };

            if (shopSales is > 0 && shopAgeMonths is > 0)
            {
                var cap = shopSales.Value / shopAgeMonths.Value * ShopCapFactor;
                if (mid > cap)
                {
                    mid = cap;
                    basis.Add($"giới hạn theo trung bình shop ~{shopSales.Value / shopAgeMonths.Value:N0} đơn/tháng");
                }
            }

            var text = string.Join("; ", basis);
            if (!complete) return new EtsyEstimate(mid, mid, mid, "thấp", text, LowerBound: true);
            return new EtsyEstimate(mid, mid * 0.5, mid * 2, "trung bình", text, LowerBound: false);
        }

        /// <summary>
        /// Cách 1: số review của listing trong 30 ngày × đơn/review đo từ chính shop. Khoảng ±30% là lựa chọn của tôi, không phải số đo.
        /// </summary>
        public static EtsyEstimate Calibrated(double listingReviews30, double shopSalesPerReview)
        {
            var mid = listingReviews30 * shopSalesPerReview;
            var basis = $"{listingReviews30:0} review của listing trong 30 ngày × {shopSalesPerReview:0.0} đơn/review đo từ lịch sử shop";
            return new EtsyEstimate(mid, mid * 0.7, mid * 1.3, "trung bình", basis, LowerBound: false);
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

        /// <summary>Số đơn dạng gọn: 0 ghi "0", dưới 1 ghi "&lt;1", còn lại làm tròn.</summary>
        public static string Format(double value) =>
            value == 0 ? "0" : value < 1 ? "<1" : Math.Round(value).ToString("N0", CultureInfo.InvariantCulture);
    }
}
