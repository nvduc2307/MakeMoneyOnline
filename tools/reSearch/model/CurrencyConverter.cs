using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ManageLogin.tools.reSearch.model
{
    /// <summary>
    /// Đổi giá hiển thị theo vị trí (₫559,812, VND388,651, €19,99...) sang USD để so sánh giữa Amazon và Etsy.
    /// Tỷ giá lấy một lần mỗi lần mở app từ open.er-api.com (miễn phí, không cần khóa, chỉ gửi yêu cầu tỷ giá, không gửi dữ liệu của bạn).
    /// Không lấy được tỷ giá (mất mạng) thì giữ nguyên giá gốc. Giá đã quy đổi có dấu ~ phía trước vì tỷ giá chỉ gần đúng.
    /// </summary>
    public static class CurrencyConverter
    {
        private static Dictionary<string, double>? _rates;   // số đơn vị tiền tệ cho 1 USD
        private static Task? _loading;

        private static readonly Dictionary<string, string> Symbols = new()
        {
            ["US$"] = "USD", ["CA$"] = "CAD", ["A$"] = "AUD", ["AU$"] = "AUD", ["R$"] = "BRL", ["NZ$"] = "NZD", ["HK$"] = "HKD",
            ["₫"] = "VND", ["€"] = "EUR", ["£"] = "GBP", ["¥"] = "JPY", ["₩"] = "KRW", ["₹"] = "INR", ["฿"] = "THB", ["₱"] = "PHP",
            ["zł"] = "PLN", ["kr"] = "SEK", ["Kč"] = "CZK", ["₺"] = "TRY", ["₪"] = "ILS", ["$"] = "USD"
        };

        // Tiền tệ không có số lẻ: mọi dấu , . trong số đều là dấu ngăn nghìn.
        private static readonly HashSet<string> ZeroDecimal = new() { "VND", "JPY", "KRW", "IDR", "CLP", "ISK", "HUF" };

        private static readonly Regex CodeRegex = new(@"(?<![A-Za-z])([A-Z]{3})(?![A-Za-z])", RegexOptions.Compiled);   // "VND388,651": mã dính liền với số

        /// <summary>Tải tỷ giá (một lần). Gọi nhiều lần vẫn an toàn; lỗi thì lần gọi sau thử lại.</summary>
        public static Task EnsureRatesAsync() => _loading ??= LoadAsync();

        /// <summary>Số đơn vị <paramref name="currency"/> đổi được 1 USD (ví dụ "VND" → 25729), hoặc null khi chưa tải được tỷ giá.</summary>
        public static double? GetRate(string currency) =>
            _rates != null && _rates.TryGetValue(currency, out var rate) ? rate : null;

        private static async Task LoadAsync()
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                var json = await http.GetStringAsync("https://open.er-api.com/v6/latest/USD");
                using var doc = JsonDocument.Parse(json);
                var rates = new Dictionary<string, double>();
                foreach (var p in doc.RootElement.GetProperty("rates").EnumerateObject())
                    if (p.Value.TryGetDouble(out var r) && r > 0) rates[p.Name] = r;
                if (rates.Count > 0) _rates = rates;
                else _loading = null;
            }
            catch
            {
                _loading = null;   // mất mạng: để lần sau thử lại
            }
        }

        /// <summary>Trả về giá dạng USD ("$19.99" nếu vốn là USD, "~$22.54" nếu đã quy đổi); không đọc được hoặc chưa có tỷ giá thì trả nguyên giá gốc.</summary>
        public static string ToUsd(string? price)
        {
            if (string.IsNullOrWhiteSpace(price)) return "";
            var text = price.Trim();

            var currency = DetectCurrency(text);
            var amount = ParseAmount(text, currency);
            if (currency == null || amount == null) return text;

            if (currency == "USD") return $"${amount.Value.ToString("N2", CultureInfo.InvariantCulture)}";
            if (_rates == null || !_rates.TryGetValue(currency, out var rate)) return text;
            return $"~${(amount.Value / rate).ToString("N2", CultureInfo.InvariantCulture)}";
        }

        private static string? DetectCurrency(string text)
        {
            var code = CodeRegex.Match(text);
            if (code.Success && (_rates?.ContainsKey(code.Groups[1].Value) ?? Symbols.ContainsValue(code.Groups[1].Value)))
                return code.Groups[1].Value;
            // Ký hiệu dài trước ("US$", "CA$") rồi mới đến "$".
            foreach (var (symbol, cur) in Symbols.OrderByDescending(s => s.Key.Length))
                if (text.Contains(symbol, StringComparison.Ordinal)) return cur;
            return null;
        }

        private static double? ParseAmount(string text, string? currency)
        {
            var m = Regex.Match(text, @"\d[\d.,]*");
            if (!m.Success) return null;
            var raw = m.Value.TrimEnd('.', ',');

            if (currency != null && ZeroDecimal.Contains(currency))
                return double.TryParse(raw.Replace(",", "").Replace(".", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var whole) ? whole : null;

            // Có cả hai dấu: dấu đứng sau cùng là dấu thập phân. Chỉ có một loại: là thập phân nếu theo sau đúng 1-2 chữ số.
            var lastComma = raw.LastIndexOf(',');
            var lastDot = raw.LastIndexOf('.');
            var decimalIndex = lastComma >= 0 && lastDot >= 0 ? Math.Max(lastComma, lastDot)
                : lastComma >= 0 ? (raw.Length - lastComma - 1 is 1 or 2 ? lastComma : -1)
                : lastDot >= 0 ? (raw.Length - lastDot - 1 is 1 or 2 ? lastDot : -1)
                : -1;

            var digits = decimalIndex >= 0
                ? Regex.Replace(raw[..decimalIndex], @"[.,]", "") + "." + raw[(decimalIndex + 1)..]
                : Regex.Replace(raw, @"[.,]", "");
            return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
        }
    }
}
