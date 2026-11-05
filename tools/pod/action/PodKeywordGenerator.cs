using System.Text.RegularExpressions;
using ManageLogin.tools.common;
using ManageLogin.tools.pod.model;

namespace ManageLogin.tools.pod.action
{
    /// <summary>
    /// Sinh từ khóa POD bằng AI: dựng prompt (từ khóa gốc + quy tắc Merch by Amazon) và đọc danh sách AI trả về.
    /// AI không có internet và không có số liệu lượt tìm kiếm, nên đây là gợi ý, không phải dữ liệu thị trường.
    /// </summary>
    public static class PodKeywordGenerator
    {
        public const int MaxSeeds = 5;
        private const int MaxKeywordLength = 80;

        // Dòng dạng "- keyword | loại | rủi ro | ghi chú"
        private static readonly Regex BulletLine = new(@"^\s*[-*•]\s+(.+)$", RegexOptions.Compiled);

        // Bỏ ký hiệu đầu dòng thừa nếu AI viết kiểu "- 1. từ khóa" hoặc "- - từ khóa"
        private static readonly Regex LeadingMarker = new(@"^(?:[-*•]+\s*|\d+[\.\)]\s*)+", RegexOptions.Compiled);

        /// <summary>Tách từ khóa gốc nhập vào (ngăn cách bằng dấu phẩy, chấm phẩy hoặc xuống dòng).</summary>
        public static List<string> ParseSeeds(string? input) =>
            (input ?? string.Empty)
                .Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => s.Length is > 0 and <= 60)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxSeeds)
                .ToList();

        public static string BuildPrompt(IReadOnlyList<string> seeds)
        {
            var seedText = string.Join(", ", seeds);
            return $@"Bạn là chuyên gia nghiên cứu từ khóa cho áo thun print-on-demand (POD) bán trên Amazon Merch on Demand và Etsy tại thị trường Hoa Kỳ.

Từ khóa gốc: {seedText}

Nhiệm vụ: liệt kê khoảng 40 đến 60 từ khóa TIẾNG ANH mà người mua Mỹ thường gõ khi tìm áo thun. Ưu tiên các nhóm:
- Biến thể cụm từ (ví dụ ""funny dog mom shirt"", ""dog mom club tee"")
- Dịp lễ và mùa (ví dụ Mother's Day, Halloween, Christmas)
- Đối tượng mua (ví dụ ""gift for dog lovers"", ""teacher gift"")
- Sở thích và phong cách (ví dụ vintage, retro, minimalist)

Quy tắc bắt buộc:
- Không dùng tên thương hiệu, nhân vật hoặc IP có bản quyền.
- Đối chiếu từng từ khóa với quy tắc Merch by Amazon bên dưới. Điều gì chưa chắc thì xếp ""Chưa chắc"".
- Không bịa số liệu lượt tìm kiếm. Bạn không có dữ liệu thật và không truy cập internet.
- Không lặp lại từ khóa gốc nguyên văn.

{MerchPolicyRules.Text}

ĐỊNH DẠNG TRẢ VỀ (bắt buộc): mỗi dòng một từ khóa, bắt đầu bằng ""- "", theo mẫu:
- từ khóa tiếng Anh | loại | rủi ro | mức tìm kiếm | ghi chú ngắn bằng tiếng Việt
Trong đó:
loại là một trong: Biến thể, Dịp lễ, Đối tượng, Sở thích, Phong cách.
rủi ro là một trong: An toàn, Chưa chắc, Rủi ro.
mức tìm kiếm là một trong: Cao, Trung bình, Thấp. Đây CHỈ là ước lượng của bạn dựa trên kiến thức về độ phổ biến của cụm từ, KHÔNG phải số liệu thật. Cao: nhiều người thường gõ cụm này khi tìm áo. Thấp: ngách hẹp, ít người tìm. Không chắc thì chọn Trung bình.
Không viết thêm lời dẫn, tiêu đề hay phần kết luận nào khác ngoài danh sách.";
        }

        /// <summary>Đọc các dòng "- từ khóa | loại | rủi ro | ghi chú". Bỏ qua dòng sai định dạng và từ khóa trùng.</summary>
        public static List<PodKeywordItem> Parse(string? text)
        {
            var items = new List<PodKeywordItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var line in (text ?? string.Empty).Split('\n'))
            {
                var match = BulletLine.Match(line);
                if (!match.Success) continue;

                var parts = match.Groups[1].Value.Split('|').Select(p => p.Trim()).ToArray();
                if (parts.Length < 2) continue;

                var keyword = LeadingMarker.Replace(parts[0].Trim('*', '"', '“', '”', '\'', '`', ' '), string.Empty).Trim();
                if (keyword.Length == 0 || keyword.Length > MaxKeywordLength || !seen.Add(keyword)) continue;

                // Định dạng mới có cột mức tìm kiếm ở vị trí 4; dòng cũ (không có cột này) vẫn đọc được, mức tìm kiếm là "Chưa rõ".
                var hasDemand = TryParseDemand(parts.Length > 3 ? parts[3] : string.Empty, out var demand);
                items.Add(new PodKeywordItem
                {
                    Keyword = keyword,
                    Kind = parts[1],
                    Risk = ParseRisk(parts.Length > 2 ? parts[2] : string.Empty),
                    Demand = demand,
                    Note = string.Join(" | ", parts.Skip(hasDemand ? 4 : 3)),
                });
            }

            return items;
        }

        /// <summary>Chỉ nhận đúng ba giá trị Cao / Trung bình / Thấp để không nhầm với ghi chú tự do.</summary>
        private static bool TryParseDemand(string text, out PodKeywordDemand demand)
        {
            switch (text.Trim().ToLowerInvariant())
            {
                case "cao": demand = PodKeywordDemand.High; return true;
                case "trung bình": demand = PodKeywordDemand.Medium; return true;
                case "thấp": demand = PodKeywordDemand.Low; return true;
                case "không rõ": demand = PodKeywordDemand.Unknown; return true;
                default: demand = PodKeywordDemand.Unknown; return false;
            }
        }

        /// <summary>Không nhận ra mức rủi ro thì coi là "chưa chắc" để không xếp nhầm vào nhóm an toàn.</summary>
        private static PodKeywordRisk ParseRisk(string text)
        {
            var t = text.ToLowerInvariant();
            if (t.Contains("chưa chắc")) return PodKeywordRisk.Uncertain;
            if (t.Contains("rủi ro")) return PodKeywordRisk.Risky;
            if (t.Contains("an toàn")) return PodKeywordRisk.Safe;
            return PodKeywordRisk.Uncertain;
        }
    }
}
