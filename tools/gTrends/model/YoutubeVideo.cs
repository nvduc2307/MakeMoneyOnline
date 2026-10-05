using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ManageLogin.tools.gTrends.model
{
    /// <summary>Mức an toàn của kênh (dùng để tô màu nhãn).</summary>
    public enum ChannelSafetyLevel { Checking, Unknown, Safe, Normal, Danger }

    /// <summary>Thông tin kênh YouTube đọc từ trang giới thiệu kênh.</summary>
    public class YoutubeChannelInfo
    {
        public string Name { get; set; } = "";
        public DateTime? Joined { get; set; }
        public string JoinedText { get; set; } = "";
        public double Subscribers { get; set; }
        public string SubscribersText { get; set; } = "";
        public int VideoCount { get; set; }
        public double TotalViews { get; set; }
        public string Country { get; set; } = "";

        /// <summary>Tuổi kênh theo năm (null nếu không đọc được ngày tham gia).</summary>
        public double? AgeYears => Joined == null ? null : (DateTime.Today - Joined.Value).TotalDays / 365.25;

        public string AgeText
        {
            get
            {
                if (AgeYears is not { } y) return "";
                if (y >= 1) return $"{Math.Floor(y):0} năm";
                var months = (int)Math.Floor(y * 12);
                return months >= 1 ? $"{months} tháng" : "dưới 1 tháng";
            }
        }
    }

    /// <summary>Một kết quả tìm kiếm trên YouTube, kèm thông tin và mức an toàn của kênh (nạp sau khi hiển thị).</summary>
    public partial class YoutubeVideo : ObservableObject
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Channel { get; set; } = "";
        public string ChannelId { get; set; } = "";
        public bool IsVerified { get; set; }
        public string Views { get; set; } = "";
        public string Published { get; set; } = "";
        public string Duration { get; set; } = "";
        public string ThumbnailUrl { get; set; } = "";
        public string Snippet { get; set; } = "";

        /// <summary>Link trang kênh (null nếu không đọc được mã kênh).</summary>
        public Uri? ChannelUrl => ChannelId.Length > 0 ? new Uri($"https://www.youtube.com/channel/{ChannelId}") : null;
        public bool HasChannelUrl => ChannelId.Length > 0;

        public Uri Url => new($"https://www.youtube.com/watch?v={Id}");

        /// <summary>Dòng phụ dưới tiêu đề: kênh · lượt xem · thời gian đăng.</summary>
        public string MetaText => string.Join(" · ", new[] { Channel, Views, Published }.Where(s => s.Length > 0));
        public bool HasDuration => Duration.Length > 0;

        // ----- Thông tin và độ an toàn của kênh -----
        public YoutubeChannelInfo? ChannelInfo { get; private set; }

        [ObservableProperty] private string _channelInfoText = "Đang tải thông tin kênh...";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(SafetyBackground), nameof(SafetyForeground), nameof(SafetyLabel))]
        private ChannelSafetyLevel _safetyLevel = ChannelSafetyLevel.Checking;

        /// <summary>Lý do của mức đánh giá (hiện ở tooltip).</summary>
        [ObservableProperty] private string _safetyReason = "";

        /// <summary>Mức đánh giá đến từ AI (ghi đè đánh giá tự động theo số liệu).</summary>
        [ObservableProperty, NotifyPropertyChangedFor(nameof(SafetyLabel))] private bool _safetyFromAi;

        public string SafetyLabel
        {
            get
            {
                var label = SafetyLevel switch
                {
                    ChannelSafetyLevel.Safe => "An toàn",
                    ChannelSafetyLevel.Normal => "Bình thường",
                    ChannelSafetyLevel.Danger => "Nguy hiểm",
                    ChannelSafetyLevel.Unknown => "Chưa rõ",
                    _ => "Đang kiểm tra",
                };
                return SafetyFromAi ? label + " · AI" : label;
            }
        }

        public Brush SafetyBackground => SafetyLevel switch
        {
            ChannelSafetyLevel.Safe => Solid("#D1FAE5"),
            ChannelSafetyLevel.Normal => Solid("#E2E8F0"),
            ChannelSafetyLevel.Danger => Solid("#FEE2E2"),
            _ => Solid("#F3F4F6"),
        };

        public Brush SafetyForeground => SafetyLevel switch
        {
            ChannelSafetyLevel.Safe => Solid("#047857"),
            ChannelSafetyLevel.Normal => Solid("#475569"),
            ChannelSafetyLevel.Danger => Solid("#B91C1C"),
            _ => Solid("#9CA3AF"),
        };

        public void SetChannelInfo(YoutubeChannelInfo info)
        {
            ChannelInfo = info;
            var parts = new List<string>();
            if (info.JoinedText.Length > 0) parts.Add($"Tham gia {info.JoinedText}" + (info.AgeText.Length > 0 ? $" ({info.AgeText})" : ""));
            if (info.SubscribersText.Length > 0) parts.Add(info.SubscribersText);
            ChannelInfoText = parts.Count > 0 ? string.Join(" · ", parts) : "Không đọc được thông tin kênh";
        }

        public void SetSafety(ChannelSafetyLevel level, string reason, bool fromAi)
        {
            SafetyFromAi = fromAi;
            SafetyReason = reason;
            SafetyLevel = level;
        }

        private static readonly Dictionary<string, Brush> BrushCache = new();

        private static Brush Solid(string hex)
        {
            if (BrushCache.TryGetValue(hex, out var cached)) return cached;
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return BrushCache[hex] = b;
        }
    }

    /// <summary>Thông tin chi tiết của video (lấy từ trang xem) để gửi cho AI phân tích.</summary>
    public class YoutubeVideoDetails
    {
        public string Title { get; set; } = "";
        public string Author { get; set; } = "";
        public string Description { get; set; } = "";
        public string Duration { get; set; } = "";
        public List<string> Keywords { get; set; } = new();
    }
}
