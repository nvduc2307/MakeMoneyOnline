using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;

namespace ManageLogin.tools.reSearch.model
{
    /// <summary>Một trend (entity) lấy từ https://merchtrends.io/api/trends/feed.</summary>
    public class TrendItem
    {
        private const double SparkW = 70, SparkH = 26;

        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("label")] public string Label { get; set; } = "";
        [JsonPropertyName("tier")] public string Tier { get; set; } = "";
        [JsonPropertyName("state")] public string State { get; set; } = "";
        [JsonPropertyName("classification")] public string Classification { get; set; } = "";
        [JsonPropertyName("score")] public double Score { get; set; }
        [JsonPropertyName("smoothed_score")] public double SmoothedScore { get; set; }
        [JsonPropertyName("velocity")] public double Velocity { get; set; }
        [JsonPropertyName("total_asins")] public int TotalAsins { get; set; }
        [JsonPropertyName("new_asins_latest_crawl")] public int NewAsins { get; set; }
        [JsonPropertyName("keywords")] public List<string> Keywords { get; set; } = new();
        [JsonPropertyName("sparkline")] public List<double> Sparkline { get; set; } = new();
        [JsonPropertyName("gt_validated")] public bool GtValidated { get; set; }
        [JsonPropertyName("reason")] public string? Reason { get; set; }

        /// <summary>Số thứ tự hiển thị (gán lại theo danh sách đang lọc).</summary>
        public int Rank { get; set; }

        /// <summary>Link Google Trends (US) cho từ khóa chính, tức phần đầu của nhãn "A / B / C".</summary>
        public Uri TrendUrl
        {
            get
            {
                var term = Label.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                                .FirstOrDefault() ?? Label;
                return new Uri($"https://trends.google.com/trends/explore?geo=US&q={Uri.EscapeDataString(term)}");
            }
        }

        public string ScoreText => Math.Round(SmoothedScore, MidpointRounding.AwayFromZero).ToString("0");
        public string AsinsText => $"{TotalAsins} ASINs";
        public string NewAsinsText => $"+{NewAsins} this crawl";
        public string VelocityText => $"▲{Velocity:0.0}×";

        public string TierText => Tier switch
        {
            "FRESH" => "Breakout",
            "H24" => "24h",
            "D3" => "3 Days",
            "D7" => "7 Days",
            _ => Tier
        };

        public string ClassificationText => Classification switch
        {
            "NEW_TREND" => "New Trend",
            "SEASONAL" => "Seasonal",
            "EVERGREEN" => "Evergreen",
            _ => Classification
        };

        public Brush TierBackground => Tier == "FRESH" ? Brush("#FFEDE5") : Brush("#EEF2F7");
        public Brush TierForeground => Tier == "FRESH" ? Brush("#EA580C") : Brush("#475569");

        public Brush ClassificationBackground => Classification switch
        {
            "NEW_TREND" => Brush("#D1FAE5"),
            "SEASONAL" => Brush("#DBEAFE"),
            "EVERGREEN" => Brush("#FEF3C7"),
            _ => Brush("#F3F4F6")
        };

        public Brush ClassificationForeground => Classification switch
        {
            "NEW_TREND" => Brush("#047857"),
            "SEASONAL" => Brush("#1D4ED8"),
            "EVERGREEN" => Brush("#B45309"),
            _ => Brush("#4B5563")
        };

        public Brush SparklineBrush => Classification switch
        {
            "NEW_TREND" => Brush("#2563EB"),
            "SEASONAL" => Brush("#F97316"),
            "EVERGREEN" => Brush("#10B981"),
            _ => Brush("#6B7280")
        };

        /// <summary>Các điểm của đường sparkline, đã chuẩn hóa vào khung 70×26.</summary>
        public PointCollection SparklinePoints
        {
            get
            {
                var points = new PointCollection();
                if (Sparkline.Count == 0) return points;
                var min = Sparkline.Min();
                var max = Sparkline.Max();
                var range = max - min;
                for (var i = 0; i < Sparkline.Count; i++)
                {
                    var x = Sparkline.Count == 1 ? SparkW / 2 : i * SparkW / (Sparkline.Count - 1);
                    var y = range <= 0 ? SparkH / 2 : SparkH - (Sparkline[i] - min) / range * SparkH;
                    points.Add(new Point(x, y));
                }
                points.Freeze();
                return points;
            }
        }

        private static Brush Brush(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }
    }

    public class TrendFeedResponse
    {
        [JsonPropertyName("total_count")] public int TotalCount { get; set; }
        [JsonPropertyName("sections")] public List<TrendSection> Sections { get; set; } = new();
    }

    public class TrendSection
    {
        [JsonPropertyName("tier")] public string Tier { get; set; } = "";
        [JsonPropertyName("entities")] public List<TrendItem> Entities { get; set; } = new();
    }
}
