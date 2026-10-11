using System.Text.RegularExpressions;
using System.Windows.Media;

namespace ManageLogin.tools.reSearch.viewModel
{
    /// <summary>Một dòng hiển thị của kết quả phân tích: tiêu đề mục (in đậm) hoặc nội dung; CopyText khác null thì có nút copy.</summary>
    public class AnalysisLine
    {
        public string Text { get; set; } = "";
        public bool IsHeading { get; init; }
        public string? CopyText { get; set; }
        public bool CanCopy => !string.IsNullOrEmpty(CopyText);

        /// <summary>Dòng là một title (gợi ý mới) nên có thêm nút tìm trên Etsy; nội dung tìm chính là CopyText.</summary>
        public bool CanSearch { get; init; }

        /// <summary>Màu chữ; mức rủi ro và kết luận được tô màu cảnh báo (kèm nền nhạt), còn lại là màu mặc định.</summary>
        public Brush Foreground { get; set; } = Solid("#374151");
        public Brush? Background { get; set; }
        public bool IsBold { get; set; }

        /// <summary>Dòng hiển thị như một khối có nền màu (có đệm xung quanh chữ).</summary>
        public bool IsBlock { get; set; }

        private static Brush Solid(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }

        // (từ khóa viết hoa, màu chữ, màu nền). Chọn từ khóa xuất hiện sớm nhất trong dòng.
        private static readonly (string Key, string Fg, string Bg)[] RiskLevels =
        {
            ("NGUY HIỂM", "#B91C1C", "#FEE2E2"),
            ("BÌNH THƯỜNG", "#475569", "#E2E8F0"),
            ("AN TOÀN", "#1D4ED8", "#DBEAFE"),
            ("TỐT", "#047857", "#D1FAE5"),
        };

        private static readonly (string Key, string Fg, string Bg)[] Actions =
        {
            ("NÊN BỎ QUA", "#B91C1C", "#FEE2E2"),
            ("DÙNG SAU KHI SỬA", "#B45309", "#FEF3C7"),
            ("NÊN DÙNG", "#047857", "#D1FAE5"),
        };

        private static readonly Regex ListingField =
            new(@"^-?\s*(Brand|Title|Bullet\s*\d|Description)\s*:\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex TrailingCount = new(@"\s*\(\s*\d+\s*(ký tự|chars?|characters?)?\s*\)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex OptionLabel = new(@"^(Phương án|Option)\s*\d*\s*[:\-–]\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Tách văn bản AI trả về thành dòng: nhận diện tiêu đề mục, gom các trường của listing đề xuất và các title gợi ý để copy.</summary>
        public static List<AnalysisLine> Parse(string? text)
        {
            var result = new List<AnalysisLine>();
            if (string.IsNullOrWhiteSpace(text)) return result;

            var section = "";
            (string Label, string Value)? field = null;   // trường listing đang gom (mô tả có thể xuống nhiều dòng)
            var listingCopy = new List<string>();          // nội dung các trường listing, copy một lần bằng nút ở tiêu đề mục

            void FlushField()
            {
                if (field is not { } f) return;
                var value = f.Value.Trim();
                var shown = value;
                if (f.Label.StartsWith("Title", StringComparison.OrdinalIgnoreCase))
                    value = TrailingCount.Replace(value, "").Trim();
                else if (f.Label.StartsWith("Bullet", StringComparison.OrdinalIgnoreCase))
                    // Bullet 1 / Bullet 2 của listing Merch tối đa 256 ký tự: AI đôi khi viết dài hơn dù prompt đã dặn,
                    // nên cắt cứng tại đây để cả nội dung hiển thị lẫn bản copy dán vào Merch đều không vượt giới hạn.
                    value = shown = ClampBullet(value);
                result.Add(new AnalysisLine { Text = $"{f.Label}: {shown}" });
                listingCopy.Add($"{f.Label}: {value}");
                field = null;
            }

            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                var line = raw.Replace("**", "").Replace("__", "").Trim().TrimStart('#').Trim();
                if (line.Length == 0) continue;

                if (LooksLikeHeading(line))
                {
                    FlushField();
                    section = line.TrimEnd(':').Trim();
                    result.Add(new AnalysisLine { Text = section, IsHeading = true, Foreground = Solid("#111827") });
                    continue;
                }

                if (section.StartsWith("ĐỀ XUẤT LISTING", StringComparison.Ordinal))
                {
                    var m = ListingField.Match(line);
                    if (m.Success)
                    {
                        FlushField();
                        field = (System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(m.Groups[1].Value.ToLowerInvariant()), m.Groups[2].Value);
                        continue;
                    }
                    if (field is { } f)
                    {
                        field = (f.Label, f.Value + "\n" + line.TrimStart('-', ' '));
                        continue;
                    }
                }

                if (section.StartsWith("GỢI Ý TITLE MỚI", StringComparison.Ordinal))
                {
                    var title = OptionLabel.Replace(line.TrimStart('-', ' ').Trim(), "").Trim().Trim('"', '“', '”');
                    title = TrailingCount.Replace(title, "").Trim();
                    result.Add(new AnalysisLine { Text = line, CopyText = title, CanSearch = title.Length > 0 });
                    continue;
                }

                result.Add(new AnalysisLine { Text = line });
            }

            FlushField();
            var listingHeading = result.FindIndex(l => l.IsHeading && l.Text.StartsWith("ĐỀ XUẤT LISTING", StringComparison.Ordinal));
            if (listingHeading >= 0 && listingCopy.Count > 0)
                result[listingHeading] = new AnalysisLine { Text = result[listingHeading].Text, IsHeading = true, Foreground = result[listingHeading].Foreground, CopyText = string.Join("\n", listingCopy) };
            var risk = Colorize(result, "MỨC ĐỘ RỦI RO", RiskLevels, colorHeading: true, null);
            // Kết luận dùng cùng màu với mức rủi ro (nếu đã xác định được mức), không dùng màu riêng của kết luận.
            Colorize(result, "HƯỚNG XỬ LÝ", Actions, colorHeading: false, risk is { } r ? (r.Fg, r.Bg) : null);

            // Mỗi tiêu đề mục có nút copy nội dung của chính mục đó (mục đề xuất listing đã có sẵn bản copy riêng các trường để đăng Merch).
            for (var i = 0; i < result.Count; i++)
            {
                if (!result[i].IsHeading || result[i].CanCopy) continue;
                var body = new List<string>();
                for (var j = i + 1; j < result.Count && !result[j].IsHeading; j++) body.Add(result[j].Text);
                if (body.Count > 0) result[i].CopyText = string.Join("\n", body);
            }

            return result;
        }

        /// <summary>Giới hạn ký tự của mỗi Bullet trong listing Amazon Merch.</summary>
        public const int MaxBulletLength = 256;

        /// <summary>
        /// Gộp bullet về một dòng và nếu dài quá <see cref="MaxBulletLength"/> thì cắt cho gọn: ưu tiên cắt ở cuối câu
        /// gần giới hạn nhất (nếu không quá sớm), không thì cắt ở khoảng trắng để không đứt giữa từ; bỏ dấu câu thừa ở đuôi.
        /// </summary>
        private static string ClampBullet(string value)
        {
            var text = Regex.Replace(value, @"\s+", " ").Trim();
            if (text.Length <= MaxBulletLength) return text;

            var head = text[..MaxBulletLength];
            var cut = head.LastIndexOfAny(new[] { '.', '!', '?' });
            if (cut < MaxBulletLength / 2)
            {
                // Không có cuối câu hợp lý: cắt tại khoảng trắng cuối cùng, chỉ khi nó không làm mất quá nửa nội dung.
                var space = head.LastIndexOf(' ');
                cut = space >= MaxBulletLength / 2 ? space - 1 : MaxBulletLength - 1;
            }
            return head[..(cut + 1)].TrimEnd(' ', ',', ';', ':', '-', '–', '—');
        }

        /// <summary>Tìm dòng kết luận đầu tiên của mục rồi tô màu dòng đó (và tiêu đề mục nếu cần).</summary>
        private static (string Key, string Fg, string Bg)? Colorize(List<AnalysisLine> lines, string sectionStart, (string Key, string Fg, string Bg)[] levels, bool colorHeading, (string Fg, string Bg)? colorOverride)
        {
            var h = lines.FindIndex(l => l.IsHeading && l.Text.StartsWith(sectionStart, StringComparison.Ordinal));
            if (h < 0) return null;

            for (var i = h + 1; i < lines.Count && !lines[i].IsHeading; i++)
            {
                // So khớp không phân biệt dấu và theo từ nguyên vẹn, vì AI có thể viết "TOT" thay vì "TỐT".
                var norm = Norm(lines[i].Text);
                var hits = levels.Select(l => (Level: l, Match: Regex.Match(norm, @"(?<![A-Z])" + Regex.Escape(Norm(l.Key)) + @"(?![A-Z])")))
                                 .Where(x => x.Match.Success).OrderBy(x => x.Match.Index).ToList();
                if (hits.Count == 0) continue;

                var level = hits[0].Level;
                if (!colorHeading)
                {
                    // Chỉ dòng kết luận được tô màu (mục hướng xử lý), theo màu của mức rủi ro nếu có.
                    var (fg, bg) = colorOverride ?? (level.Fg, level.Bg);
                    lines[i].Foreground = Solid(fg);
                    lines[i].Background = Solid(bg);
                    lines[i].IsBold = true;
                    lines[i].IsBlock = true;
                    return level;
                }

                // Mục mức độ rủi ro: tiêu đề tô màu và ghi trạng thái bên cạnh, ví dụ "MỨC ĐỘ RỦI RO (NGUY HIỂM)";
                // toàn bộ phần giải thích bên dưới tô cùng màu; dòng chỉ có mỗi tên trạng thái thì bỏ vì đã nằm ở tiêu đề.
                lines[h].Text = $"{lines[h].Text.Split('(')[0].TrimEnd(':', ' ')} ({level.Key})";
                lines[h].Foreground = Solid(level.Fg);
                lines[h].Background = Solid(level.Bg);
                lines[h].IsBlock = true;

                var end = h + 1;
                while (end < lines.Count && !lines[end].IsHeading) end++;
                for (var j = end - 1; j > h; j--)
                {
                    if (levels.Any(l => Norm(l.Key) == Norm(lines[j].Text.TrimEnd(':', '.', ' '))))
                    {
                        lines.RemoveAt(j);
                        continue;
                    }
                    lines[j].Foreground = Solid(level.Fg);
                    lines[j].Background = Solid(level.Bg);
                    lines[j].IsBlock = true;
                }
                return level;
            }
            return null;
        }

        /// <summary>Bỏ dấu tiếng Việt và viết HOA (Đ thành D) để so khớp từ khóa không phụ thuộc AI có viết đủ dấu hay không.</summary>
        private static string Norm(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (var c in s.Normalize(System.Text.NormalizationForm.FormD))
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
                sb.Append(c is 'đ' or 'Đ' ? 'D' : c);
            }
            return sb.ToString().ToUpperInvariant();
        }

        /// <summary>Dòng không phải gạch đầu dòng và phần chữ trước dấu "(" viết IN HOA hết.</summary>
        private static bool LooksLikeHeading(string line)
        {
            if (line.StartsWith('-') || line.StartsWith('•')) return false;
            var head = line.Split('(')[0].TrimEnd(':', ' ');
            // Dòng chỉ gồm trạng thái/kết luận (ví dụ "AN TOÀN") là nội dung, không phải tiêu đề mục mới.
            if (RiskLevels.Concat(Actions).Any(l => Norm(l.Key) == Norm(head))) return false;
            return head.Any(char.IsLetter) && head == head.ToUpperInvariant() && head.Length <= 80;
        }
    }
}
