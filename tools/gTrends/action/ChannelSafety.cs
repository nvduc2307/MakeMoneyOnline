using ManageLogin.tools.gTrends.model;

namespace ManageLogin.tools.gTrends.action
{
    /// <summary>Đánh giá nhanh độ an toàn của kênh theo số liệu (không cần AI): xác minh, tuổi kênh, số người đăng ký, số video.</summary>
    public static class ChannelSafety
    {
        public static (ChannelSafetyLevel Level, string Reason) Evaluate(YoutubeChannelInfo info, bool verified)
        {
            var score = 0;
            var good = new List<string>();
            var bad = new List<string>();

            if (verified) { score += 3; good.Add("đã xác minh"); }

            if (info.AgeYears is { } age)
            {
                if (age >= 3) { score += 2; good.Add($"kênh lâu năm ({info.AgeText})"); }
                else if (age >= 1) score += 1;
                else if (age < 0.5) { score -= 2; bad.Add($"kênh mới tạo ({info.AgeText})"); }
            }

            if (info.Subscribers >= 100_000) { score += 2; good.Add($"{info.SubscribersText}"); }
            else if (info.Subscribers >= 10_000) score += 1;
            else if (info.Subscribers < 1_000 && info.SubscribersText.Length > 0) { score -= 1; bad.Add("ít người đăng ký"); }

            if (info.VideoCount is > 0 and < 5) { score -= 1; bad.Add("rất ít video"); }

            var level = score >= 4 ? ChannelSafetyLevel.Safe
                      : score >= 1 ? ChannelSafetyLevel.Normal
                      : ChannelSafetyLevel.Danger;

            var reason = level == ChannelSafetyLevel.Safe ? string.Join(", ", good)
                       : level == ChannelSafetyLevel.Danger ? string.Join(", ", bad.Count > 0 ? bad : new List<string> { "chưa đủ dấu hiệu uy tín" })
                       : string.Join(", ", good.Concat(bad).DefaultIfEmpty("không có dấu hiệu nổi bật"));

            return (level, "Đánh giá theo số liệu kênh: " + reason + ". Bấm nút AI ở tiêu đề để AI đánh giá kỹ hơn.");
        }
    }
}
