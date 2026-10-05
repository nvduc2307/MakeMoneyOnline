using System.Windows.Media;

namespace ManageLogin.tools.gTrends.model
{
    /// <summary>Một dòng của bảng trang https://trends.google.com/trending.</summary>
    public class GoogleTrendRow
    {
        public int Rank { get; set; }
        public string Title { get; set; } = "";
        /// <summary>Lượng tìm kiếm, ví dụ "200 N+".</summary>
        public string Volume { get; set; } = "";
        /// <summary>Mức tăng, ví dụ "1.000%".</summary>
        public string Change { get; set; } = "";
        /// <summary>Thời điểm bắt đầu, ví dụ "23 giờ trước".</summary>
        public string Started { get; set; } = "";
        /// <summary>"Đang hoạt động" hoặc "Kéo dài 15 giờ".</summary>
        public string Status { get; set; } = "";
        public bool IsActive { get; set; }
        /// <summary>Các truy vấn liên quan (kể cả mục "+ N mục khác" nếu có).</summary>
        public List<string> Breakdown { get; set; } = new();
        /// <summary>Điểm polyline của sparkline lấy từ trang (viewBox riêng của Google), rỗng nếu trang chưa vẽ.</summary>
        public string SparkPoints { get; set; } = "";

        /// <summary>Lượng tìm kiếm dạng số để sắp xếp: "200 N+" = 200 nghìn, "1 Tr+" = 1 triệu.</summary>
        public double VolumeValue
        {
            get
            {
                var match = System.Text.RegularExpressions.Regex.Match(Volume, @"^([\d.,]+)\s*(N|Tr)?");
                if (!match.Success) return 0;
                var digits = match.Groups[1].Value.Replace(".", "").Replace(",", ".");
                if (!double.TryParse(digits, System.Globalization.CultureInfo.InvariantCulture, out var n)) return 0;
                return match.Groups[2].Value switch { "N" => n * 1_000, "Tr" => n * 1_000_000, _ => n };
            }
        }

        /// <summary>Số giờ kể từ lúc bắt đầu ("23 giờ trước", "3 ngày trước", "Hôm qua") để sắp xếp theo độ mới.</summary>
        public double StartedHoursAgo
        {
            get
            {
                if (Started.StartsWith("Hôm qua", StringComparison.OrdinalIgnoreCase)) return 24;
                var match = System.Text.RegularExpressions.Regex.Match(Started, @"(\d+)\s*(phút|giờ|ngày)");
                if (!match.Success) return double.MaxValue;
                var n = double.Parse(match.Groups[1].Value);
                return match.Groups[2].Value switch { "phút" => n / 60, "giờ" => n, _ => n * 24 };
            }
        }

        public string BreakdownText => string.Join("   ", Breakdown);
        public bool HasChange => Change.Length > 0;
        public bool HasSpark => SparkPoints.Length > 0;

        public Uri ExploreUrl => new($"https://trends.google.com/trends/explore?q={Uri.EscapeDataString(Title)}");

        private static readonly Brush ActiveBrush = Freeze("#1E9E4A");
        private static readonly Brush EndedBrush = Freeze("#9AA0A6");
        public Brush SparkBrush => IsActive ? ActiveBrush : EndedBrush;

        public PointCollection SparkPointCollection
        {
            get
            {
                var result = new PointCollection();
                foreach (var pair in SparkPoints.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var xy = pair.Split(',');
                    if (xy.Length == 2
                        && double.TryParse(xy[0], System.Globalization.CultureInfo.InvariantCulture, out var x)
                        && double.TryParse(xy[1], System.Globalization.CultureInfo.InvariantCulture, out var y))
                        result.Add(new System.Windows.Point(x, y));
                }
                result.Freeze();
                return result;
            }
        }

        private static Brush Freeze(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }
    }
}
