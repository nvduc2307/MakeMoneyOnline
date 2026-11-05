using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ManageLogin.tools.common;
using ManageLogin.tools.tikTok.model;

namespace ManageLogin.tools.tikTok.action
{
    /// <summary>Thống kê một ngành TikTok trong danh sách đang đọc.</summary>
    public sealed record IndustryStat(string Name, int HashtagCount, long Views, double ViewShare);

    /// <summary>Thống kê một chủ đề (từ) tách từ hashtag, ví dụ "halloween".</summary>
    public sealed record ThemeStat(string Theme, int HashtagCount, long Views, string Examples);

    /// <summary>Phân tích cục bộ (không cần AI): tách chủ đề, gom theo ngành, tính tỷ trọng lượt xem, và dựng prompt cho AI.</summary>
    public static class TikTokKeywordAnalyzer
    {
        // Từ không mang nghĩa chủ đề, và các hashtag chung của TikTok không nói lên điều gì về sản phẩm.
        private static readonly HashSet<string> Stopwords = new(StringComparer.OrdinalIgnoreCase)
        {
            "the", "and", "for", "you", "your", "with", "this", "that", "from", "are", "was", "our", "all",
            "new", "its", "not", "but", "how", "what", "who", "why", "when", "get", "day", "top", "best",
            "just", "out", "now", "one", "two", "vs", "tiktok", "fyp", "foryou", "foryoupage", "viral",
            "trend", "trending", "video", "videos", "love", "life", "like", "make", "time", "people",
            "world", "per", "via", "has", "have", "can", "will", "did", "does", "got",
        };

        private static readonly Regex NonLetters = new(@"[^\p{L}]+", RegexOptions.Compiled);
        private static readonly Regex CamelBoundary = new(@"(?<=\p{Ll})(?=\p{Lu})", RegexOptions.Compiled);

        /// <summary>Đổi "142.4K", "165.4M", "1.2B" hoặc "19000" thành số. Trả về 0 nếu không đọc được.</summary>
        public static long ParseCount(string? text)
        {
            var t = (text ?? string.Empty).Trim().Replace(",", string.Empty).Replace(" ", string.Empty).ToUpperInvariant();
            if (t.Length == 0) return 0;

            double multiplier = 1;
            switch (t[^1])
            {
                case 'K': multiplier = 1e3; t = t[..^1]; break;
                case 'M': multiplier = 1e6; t = t[..^1]; break;
                case 'B': multiplier = 1e9; t = t[..^1]; break;
            }

            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? (long)Math.Round(value * multiplier)
                : 0;
        }

        /// <summary>Gán ViewShare = lượt xem của hashtag / tổng lượt xem của cả danh sách.</summary>
        public static void ApplyViewShares(IReadOnlyList<TikTokKeywordRow> rows)
        {
            var total = rows.Sum(r => r.Views);
            foreach (var row in rows)
                row.ViewShare = total > 0 ? (double)row.Views / total : 0;
        }

        /// <summary>Tách từ có nghĩa trong một hashtag. "november1st" -> november; "HalloweenCostume" -> halloween, costume.</summary>
        public static IEnumerable<string> Tokenize(string keyword)
        {
            var spaced = CamelBoundary.Replace(keyword, " ");
            return NonLetters.Split(spaced)
                .Select(t => t.ToLowerInvariant())
                .Where(t => t.Length >= 3 && !Stopwords.Contains(t))
                .Distinct();
        }

        /// <summary>Các chủ đề xuất hiện nhiều hashtag nhất, xếp theo số hashtag rồi tới lượt xem.</summary>
        public static List<ThemeStat> ThemeStats(IReadOnlyList<TikTokKeywordRow> rows, int take = 15)
        {
            var map = new Dictionary<string, (int Count, long Views, List<string> Examples)>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                foreach (var token in Tokenize(row.Keyword))
                {
                    map.TryGetValue(token, out var entry);
                    if (entry.Examples == null) entry.Examples = new List<string>();
                    entry.Count++;
                    entry.Views += row.Views;
                    if (entry.Examples.Count < 3) entry.Examples.Add(row.Hashtag);
                    map[token] = entry;
                }
            }

            // Hashtag của TikTok thường nối liền chữ ("halloweekend"), nên nhiều chủ đề chỉ xuất hiện một lần:
            // vẫn hiển thị, xếp theo số hashtag rồi theo lượt xem.
            return map
                .OrderByDescending(kv => kv.Value.Count)
                .ThenByDescending(kv => kv.Value.Views)
                .Take(take)
                .Select(kv => new ThemeStat(kv.Key, kv.Value.Count, kv.Value.Views, string.Join(", ", kv.Value.Examples)))
                .ToList();
        }

        /// <summary>Các ngành TikTok chiếm nhiều lượt xem nhất trong danh sách.</summary>
        public static List<IndustryStat> IndustryStats(IReadOnlyList<TikTokKeywordRow> rows, int take = 10)
        {
            var total = rows.Sum(r => r.Views);
            var map = new Dictionary<string, (int Count, long Views)>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                foreach (var industry in row.Industries.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    map.TryGetValue(industry, out var entry);
                    entry.Count++;
                    entry.Views += row.Views;
                    map[industry] = entry;
                }
            }

            return map
                .OrderByDescending(kv => kv.Value.Views)
                .Take(take)
                .Select(kv => new IndustryStat(kv.Key, kv.Value.Count, kv.Value.Views, total > 0 ? (double)kv.Value.Views / total : 0))
                .ToList();
        }

        /// <summary>
        /// Prompt gửi AI: danh sách hashtag, chủ đề, ngành, cùng quy tắc Merch by Amazon, để AI gợi ý thiết kế và đánh giá rủi ro.
        /// Yêu cầu trình bày giống các prompt phân tích khác trong app (văn bản thuần, tiếng Việt).
        /// </summary>
        public static string BuildMerchPrompt(IReadOnlyList<TikTokKeywordRow> rows, string periodLabel,
            IReadOnlyList<ThemeStat> themes, IReadOnlyList<IndustryStat> industries)
        {
            var table = new StringBuilder();
            foreach (var r in rows.Take(40))
            {
                var industryText = r.Industries.Count > 0 ? r.IndustriesText : "không rõ";
                table.AppendLine($"{r.Rank}. {r.Hashtag} | bài đăng: {r.PostsText} | lượt xem: {r.ViewsText} | lượt xem/bài: {r.ViewsPerPost:0} | ngành: {industryText}");
            }

            var themeText = themes.Count == 0
                ? "(không có)"
                : string.Join("\n", themes.Select(t => $"- {t.Theme}: {t.HashtagCount} hashtag, {t.Views:N0} lượt xem (ví dụ: {t.Examples})"));

            var industryText2 = industries.Count == 0
                ? "(không có)"
                : string.Join("\n", industries.Select(i => $"- {i.Name}: {i.HashtagCount} hashtag, {i.ViewShare:P0} lượt xem"));

            return $@"Bạn là chuyên gia thiết kế và bán áo thun print-on-demand trên Amazon Merch on Demand và Etsy, am hiểu luật bản quyền và nhãn hiệu của Mỹ.
Dữ liệu bên dưới là các hashtag đang thịnh hành trên TikTok tại Hoa Kỳ ({periodLabel}), lấy từ TikTok Creative Center. Hãy phân tích để tìm chủ đề nên làm áo thun.

{MerchPolicyRules.Text}

DANH SÁCH HASHTAG (đã sắp theo thứ hạng):
{table}
CHỦ ĐỀ NỔI BẬT (tự tách từ hashtag):
{themeText}

NGÀNH TIKTOK NỔI BẬT:
{industryText2}

Yêu cầu trình bày: viết tiếng Việt, văn bản thuần, TUYỆT ĐỐI không dùng markdown (không dấu * hay #). Mỗi mục có một dòng tiêu đề viết IN HOA, bên dưới là các gạch đầu dòng bắt đầu bằng ""- "". Ngắn gọn, thực dụng.

Nguyên tắc trung thực: bạn KHÔNG có truy cập internet. Dữ liệu này KHÔNG phải số lượng tìm kiếm thật của người dùng TikTok mà là hashtag thịnh hành kèm số bài đăng và lượt xem. Chỉ nêu dẫn chứng bạn thực sự biết. Điều gì chưa chắc thì ghi ""chưa chắc"" và nêu cách kiểm tra (ví dụ TikTok search, Amazon search, USPTO Trademark Search, Google Trends).

Các mục:
XU HƯỚNG CHÍNH (3 đến 5 chủ đề nổi bật nhất, mỗi chủ đề nêu vì sao đang nóng)
TỪ KHÓA NÊN LÀM (tối đa 8 hashtag tiềm năng nhất: hashtag, lý do, một ý tưởng thiết kế áo, một gợi ý title)
TỪ KHÓA RỦI RO (hashtag liên quan thương hiệu, nhân vật, IP, chính trị, tôn giáo, nội dung nhạy cảm, hoặc vi phạm một điểm trong quy tắc trên; ghi rõ lý do)
TỪ KHÓA NÊN BỎ QUA (ngắn hạn, không bền, hoặc quá cạnh tranh)
VIỆC NÊN LÀM TIẾP (3 việc để xác minh trước khi đăng bán)";
        }
    }
}
