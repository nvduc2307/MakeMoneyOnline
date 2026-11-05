using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace ManageLogin.tools.common.view
{
    /// <summary>
    /// Hộp xác nhận theo đúng giao diện của ứng dụng (thay cho MessageBox mặc định của Windows).
    /// Hành động xóa (danger = true) dùng nút đỏ và Enter sẽ là "Hủy" để tránh bấm nhầm.
    /// Esc = hủy.
    /// </summary>
    public partial class ConfirmDialog : Window
    {
        private ConfirmDialog(string title, string message, string? detail, string confirmText, string cancelText,
            bool danger, string? iconGlyph)
        {
            InitializeComponent();
            TitleText.Text = title;
            MessageText.Text = message;
            MessageText.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
            DetailText.Text = detail ?? string.Empty;
            DetailBox.Visibility = string.IsNullOrWhiteSpace(detail) ? Visibility.Collapsed : Visibility.Visible;
            CancelButton.Content = cancelText;
            ConfirmButton.Content = confirmText;

            IconText.Text = iconGlyph ?? (danger ? "" : "");
            IconBadge.Background = (Brush)FindResource(danger ? "CdDangerSoftBrush" : "CdPrimarySoftBrush");
            IconText.Foreground = (Brush)FindResource(danger ? "CdDangerBrush" : "CdPrimaryBrush");

            ConfirmButton.Style = (Style)FindResource(danger ? "CdDangerButtonStyle" : "CdPrimaryButtonStyle");
            ConfirmButton.IsDefault = !danger;
            CancelButton.IsDefault = danger;
        }

        /// <summary>true nếu người dùng bấm nút đồng ý.</summary>
        public bool Confirmed { get; private set; }

        /// <summary>
        /// Hiện hộp xác nhận ở giữa cửa sổ chủ và trả về true nếu người dùng đồng ý.
        /// <paramref name="danger"/> = true cho hành động xóa (nút đỏ); <paramref name="iconGlyph"/> đổi biểu tượng Segoe MDL2 nếu cần.
        /// </summary>
        public static bool Ask(Window? owner, string title, string message, string? detail = null,
            string confirmText = "Đồng ý", string cancelText = "Hủy", bool danger = false, string? iconGlyph = null)
        {
            var dialog = new ConfirmDialog(title, message, detail, confirmText, cancelText, danger, iconGlyph);
            if (owner != null && owner.IsVisible) dialog.Owner = owner;
            else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.ShowDialog();
            return dialog.Confirmed;
        }

        private void Confirm_Click(object sender, RoutedEventArgs e)
        {
            Confirmed = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Close();
        }
    }
}
