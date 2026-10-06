using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ManageLogin.tools.findProduct.viewModel
{
    /// <summary>Tên các trường có thể dùng để lọc sản phẩm.</summary>
    public static class FilterFields
    {
        public const string Days = "Ngày đăng (ngày)";
        public const string Sales = "Bán 30 ngày (đơn)";
        public const string Price = "Giá ($)";
        public const string Rank = "Rank BSR";
        public const string Reviews = "Số đánh giá";
        public const string Level = "Cạnh tranh từ khóa";
        public const string Brand = "Brand";
        public const string Shop = "Shop";
        public const string Title = "Tiêu đề";

        public static readonly string[] LevelValues = { "Thấp", "Trung bình", "Cao" };

        public static bool IsNumeric(string field) => field is Days or Sales or Price or Rank or Reviews;
    }

    /// <summary>
    /// Một điều kiện lọc: trường + phép so sánh + giá trị (ví dụ "Giá ($) ≤ 20", "Mức độ = Cao", "Tiêu đề chứa cat").
    /// Sản phẩm chưa có dữ liệu cho trường đó (đang chờ tải chi tiết) thì chưa bị loại, giống bộ lọc ngày đăng của ReSearch.
    /// </summary>
    public partial class FilterCondition : ObservableObject
    {
        private static readonly string[] NumericOps = { "≤", "≥", "=" };
        private static readonly string[] LevelOps = { "=", "≠" };
        private static readonly string[] TextOps = { "chứa", "không chứa" };

        private readonly Action _changed;

        public FilterCondition(IReadOnlyList<string> fields, Action changed)
        {
            Fields = fields;
            _changed = changed;
            _field = fields[0];
            _operator = Operators[0];
        }

        public IReadOnlyList<string> Fields { get; }
        public IReadOnlyList<string> LevelValues => FilterFields.LevelValues;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Operators), nameof(IsLevel))]
        private string _field;

        [ObservableProperty] private string _operator;
        [ObservableProperty] private string _value = "";

        public bool IsLevel => Field == FilterFields.Level;

        public IReadOnlyList<string> Operators =>
            FilterFields.IsNumeric(Field) ? NumericOps : IsLevel ? LevelOps : TextOps;

        partial void OnFieldChanged(string value)
        {
            Operator = Operators[0];
            Value = IsLevel ? FilterFields.LevelValues[2] : "";
            _changed();
        }

        partial void OnOperatorChanged(string value) => _changed();
        partial void OnValueChanged(string value) => _changed();

        // Quy ước chung: điều kiện chưa có giá trị thì bị bỏ qua. Sản phẩm chưa có dữ liệu cho trường đó thì chỉ được giữ lại khi còn
        // đang chờ tải chi tiết (pending); đã tải xong mà vẫn không có dữ liệu thì không thỏa điều kiện.

        /// <summary>Điều kiện số: so với giá trị đã nhập.</summary>
        public bool MatchesNumber(double? actual, bool pending)
        {
            if (!double.TryParse(Value.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var target)) return true;
            if (actual == null) return pending;
            return Operator switch
            {
                "≤" => actual <= target,
                "≥" => actual >= target,
                _ => Math.Abs(actual.Value - target) < 0.0001,
            };
        }

        /// <summary>Điều kiện chữ: chứa / không chứa (không phân biệt hoa thường).</summary>
        public bool MatchesText(string? actual, bool pending)
        {
            var needle = Value.Trim();
            if (needle.Length == 0) return true;
            if (actual == null) return pending;
            var contains = actual.Contains(needle, StringComparison.CurrentCultureIgnoreCase);
            return Operator == "không chứa" ? !contains : contains;
        }

        /// <summary>
        /// Điều kiện mức cạnh tranh của từ khóa (Thấp / Trung bình / Cao: 0, 1, 2) — chính là mức "Cạnh tranh" của từ khóa đang tìm,
        /// nên giống nhau với mọi sản phẩm của lần tìm. Chưa biết mức (Amazon/Etsy chưa báo tổng số kết quả) thì cho qua.
        /// </summary>
        public bool MatchesLevel(int? keywordLevel)
        {
            var target = Array.IndexOf(FilterFields.LevelValues, Value);
            if (target < 0 || keywordLevel == null) return true;
            return Operator == "≠" ? keywordLevel != target : keywordLevel == target;
        }
    }
}
