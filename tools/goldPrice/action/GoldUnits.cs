using System.Globalization;
using System.Text;

namespace ManageLogin.tools.goldPrice.action
{
    /// <summary>Quy đổi đơn vị vàng và đọc giờ Việt Nam từ các nguồn trong nước.</summary>
    public static class GoldUnits
    {
        public const double GramsPerLuong = 37.5;
        public const double GramsPerTroyOunce = 31.1034768;
        public const double ChiPerLuong = 10;

        private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
        private static readonly string[] VietnamTimeFormats = { "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "d/M/yyyy H:mm:ss", "d/M/yyyy H:mm" };

        /// <summary>Giá thế giới USD/oz quy ra VND/lượng (chưa tính thuế, phí, chênh lệch thị trường trong nước).</summary>
        public static double UsdPerOunceToVndPerLuong(double usdPerOunce, double vndPerUsd) =>
            usdPerOunce * vndPerUsd * GramsPerLuong / GramsPerTroyOunce;

        /// <summary>Đọc "14/11/2026 09:10:06" theo giờ Việt Nam (UTC+7), bất kể máy đang đặt múi giờ nào.</summary>
        public static DateTimeOffset? ParseVietnamTime(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            return DateTime.TryParseExact(text.Trim(), VietnamTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
                ? new DateTimeOffset(local, VietnamOffset)
                : null;
        }

        /// <summary>Chuỗi không dấu, chữ thường, nối bằng "-" để làm Id/tên file: "VÀNG MIẾNG SJC (Vàng SJC)" → "vang-mieng-sjc-vang-sjc".</summary>
        public static string Slug(string text)
        {
            var normalized = text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            foreach (var c in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsAsciiLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
                else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
            }
            return sb.ToString().Trim('-');
        }
    }
}
