using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ManageLogin.tools.manage.model;

namespace ManageLogin.tools.manage.action
{
    /// <summary>Chuyển <see cref="ProfileStatus"/> thành màu chấm tròn hiển thị trong cột "Trạng thái".</summary>
    public class ProfileStatusToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is ProfileStatus status
                ? status switch
                {
                    ProfileStatus.Online => new SolidColorBrush(Color.FromRgb(0x2F, 0x80, 0xED)),
                    ProfileStatus.Running => new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E)),
                    _ => new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1)),
                }
                : new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>Chuyển tỉ lệ 0..1 thành hình vòng cung (dùng vẽ vòng đếm ngược mã 2FA trong một hình 36x36).</summary>
    public class ProgressToArcGeometryConverter : IValueConverter
    {
        private const double Radius = 15;
        private const double Center = 18;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double fraction = value is double d ? Math.Clamp(d, 0d, 1d) : 0d;
            if (fraction <= 0.0005) return Geometry.Empty;

            const double startAngle = -90;
            double sweepAngle = fraction * 360.0;
            var start = PointOnCircle(startAngle);

            if (sweepAngle >= 359.9)
            {
                var mid = PointOnCircle(startAngle + 180);
                var fullFigure = new PathFigure { StartPoint = start, IsClosed = false };
                fullFigure.Segments.Add(new ArcSegment(mid, new Size(Radius, Radius), 0, true, SweepDirection.Clockwise, true));
                fullFigure.Segments.Add(new ArcSegment(start, new Size(Radius, Radius), 0, true, SweepDirection.Clockwise, true));
                return new PathGeometry(new[] { fullFigure });
            }

            var end = PointOnCircle(startAngle + sweepAngle);
            var figure = new PathFigure { StartPoint = start, IsClosed = false };
            figure.Segments.Add(new ArcSegment(end, new Size(Radius, Radius), 0, sweepAngle > 180, SweepDirection.Clockwise, true));
            return new PathGeometry(new[] { figure });
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();

        private static Point PointOnCircle(double angleDegrees)
        {
            double radians = angleDegrees * Math.PI / 180.0;
            return new Point(Center + Radius * Math.Cos(radians), Center + Radius * Math.Sin(radians));
        }
    }

    /// <summary>
    /// So sánh giá trị chuỗi (vd. ActiveTab.ContentKey) với ConverterParameter; bằng nhau -> Visible, khác -> Collapsed.
    /// Dùng để chọn UserControl nào hiển thị cho tab đang active trong ManageView.xaml.
    /// </summary>
    public class StringEqualsToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => string.Equals(value as string, parameter as string, StringComparison.Ordinal)
                ? Visibility.Visible
                : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// Chuyển chỉ số 0-based (vd. ItemsControl.AlternationIndex) thành số thứ tự hiển thị 1-based.
    /// Dùng để đánh số các dòng URL trong danh sách "URL mở khi bật profile".
    /// </summary>
    public class IndexToDisplayNumberConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is int index ? (index + 1).ToString() : "1";

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// So sánh hai giá trị trong MultiBinding; trả về true nếu bằng nhau (dạng chuỗi).
    /// Dùng cho toggle-button group trong hộp thoại Tạo Profile.
    /// </summary>
    public class EqualityConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length < 2) return false;
            return string.Equals(values[0]?.ToString(), values[1]?.ToString(), StringComparison.Ordinal);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
