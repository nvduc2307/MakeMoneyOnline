using System.Globalization;
using System.Windows.Data;

namespace ManageLogin.tools.gTrends.view
{
    /// <summary>Đảo giá trị bool (dùng để tắt nút khi đang chạy).</summary>
    public class InverseBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is bool b && !b;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is bool b && !b;
    }
}
