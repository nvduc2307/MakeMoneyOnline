using System.Globalization;
using System.Windows.Media;

namespace ManageLogin.tools.reSearch.model
{
    /// <summary>Thông tin đọc từ trang sản phẩm Amazon (Date First Available, Best Sellers Rank, giá, đánh giá...).</summary>
    public record AmazonDetail(string Brand, string Price, string FirstAvailable, long? Bsr, int Ratings, string BoughtPastMonth)
    {
        /// <summary>
        /// Ghi thông tin lên dòng product. Amazon không công khai số bán, nên số bán 30 ngày là ước tính:
        /// dùng số "bought in past month" nếu Amazon có hiện, không thì quy đổi từ BSR (xem <see cref="EstimateFromBsr"/>).
        /// </summary>
        public void ApplyTo(ProductItem p)
        {
            var parts = new List<string>();
            p.PriceText = CurrencyConverter.ToUsd(Price);   // hiện thành dòng riêng, cùng kiểu giá bên Etsy

            if (DateTime.TryParseExact(FirstAvailable, "MMMM d, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var listed))
            {
                p.ListedDays = Math.Max(1, (int)(DateTime.Today - listed).TotalDays);
                parts.Add($"Đăng: {listed:MMM d, yyyy} ({p.ListedDays} ngày)");
            }
            if (Ratings > 0) parts.Add($"{Ratings:N0} ratings");
            p.DetailLine = parts.Count > 0 ? string.Join(" · ", parts) : (Bsr != null ? "" : "Không đọc được thông tin bán hàng");
            p.RankLine = Bsr != null ? $"Rank (BSR): #{Bsr:N0}" : "Rank (BSR): chưa đọc được";

            double? est30 = null;
            string source = "";
            if (BoughtPastMonth.Length > 0 && ParseCount(BoughtPastMonth) is { } real)
            {
                est30 = real;
                source = $"Amazon báo \"{BoughtPastMonth} bought in past month\"";
            }
            else if (Bsr != null)
            {
                est30 = EstimateFromBsr(Bsr.Value);
                source = "ước tính từ BSR";
            }

            p.Bsr = Bsr;
            p.Ratings = Ratings > 0 ? Ratings : null;
            p.Est30 = est30;

            if (est30 == null)
            {
                p.EstimateLine = "Nhu cầu 30 ngày: chưa đủ dữ liệu để ước tính";
                p.EstimateBrush = Solid("#6B7280");
                return;
            }

            var (label, color) = est30 < 10 ? ("Thấp", "#6B7280") : est30 < 60 ? ("Trung bình", "#B45309") : ("Cao", "#047857");
            p.EstimateLine = $"Nhu cầu 30 ngày: {label} · ~{Math.Round(est30.Value):N0} đơn ({source})";
            p.EstimateBrush = Solid(color);
        }

        /// <summary>
        /// Quy đổi BSR (hạng chung của Clothing, Shoes &amp; Jewelry) ra số bán 30 ngày bằng công thức gần đúng: 30000 / BSR^0.95 mỗi ngày.
        /// Đây là hệ số tôi tự chọn cho áo thun, chưa kiểm chứng với doanh số thật, nên chỉ để so sánh tương đối.
        /// </summary>
        public static double EstimateFromBsr(long bsr) => 30 * 30000.0 / Math.Pow(Math.Max(1, bsr), 0.95);

        // Các hàm mức cạnh tranh dưới đây không còn dùng ở tool reSearch (đã bỏ tô màu), nhưng tool findProduct vẫn dùng để lọc/hiển thị.

        /// <summary>Mức cạnh tranh của một trend theo số ASIN (ngưỡng do tôi đặt: dưới 50 thấp, dưới 200 trung bình, từ 200 trở lên cao).</summary>
        public static string CompetitionLevel(int totalAsins) =>
            totalAsins < 50 ? "Thấp" : totalAsins < 200 ? "Trung bình" : "Cao";

        /// <summary>Mức cạnh tranh của một từ khóa trên Etsy theo tổng số kết quả tìm được (ngưỡng do tôi đặt: dưới 300 thấp, dưới 1.000 trung bình, từ 1.000 trở lên cao).</summary>
        public static string EtsyCompetitionLevel(int totalResults) =>
            totalResults < 300 ? "Thấp" : totalResults < 1000 ? "Trung bình" : "Cao";

        /// <summary>Màu nền nhạt theo mức cạnh tranh.</summary>
        public static Brush CompetitionBackground(string level) => Solid(level switch
        {
            "Thấp" => "#ECFDF5",
            "Trung bình" => "#FEF9E7",
            _ => "#FEF2F2"
        });

        /// <summary>Màu chữ theo mức cạnh tranh: thấp là tốt (xanh lá), trung bình (vàng cam), cao là bất lợi (đỏ).</summary>
        public static Brush CompetitionBrush(string level) => Solid(level switch
        {
            "Thấp" => "#047857",
            "Trung bình" => "#B45309",
            _ => "#B91C1C"
        });

        /// <summary>Đọc số như "50", "1K", "2.5K", "1,000+".</summary>
        private static double? ParseCount(string text)
        {
            var t = text.Trim().TrimEnd('+').Replace(",", "");
            var mult = 1.0;
            if (t.EndsWith("K", StringComparison.OrdinalIgnoreCase)) { mult = 1000; t = t[..^1]; }
            else if (t.EndsWith("M", StringComparison.OrdinalIgnoreCase)) { mult = 1_000_000; t = t[..^1]; }
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n * mult : null;
        }

        private static Brush Solid(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }
    }
}
