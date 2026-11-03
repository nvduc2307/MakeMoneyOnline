using System.Windows;
using System.Windows.Input;

namespace ManageLogin.tools.common.view
{
    /// <summary>
    /// Hộp xác nhận cùng phong cách với màn hình đăng nhập/đăng ký (thay cho MessageBox mặc định của Windows).
    /// Enter = đồng ý, Esc = hủy.
    /// </summary>
    public partial class ConfirmDialog : Window
    {
        private ConfirmDialog(string title, string message, string? detail, string confirmText, string cancelText)
        {
            InitializeComponent();
            TitleText.Text = title;
            MessageText.Text = message;
            DetailText.Text = detail ?? string.Empty;
            DetailText.Visibility = string.IsNullOrWhiteSpace(detail) ? Visibility.Collapsed : Visibility.Visible;
            ConfirmButton.Content = confirmText;
            CancelButton.Content = cancelText;
        }

        /// <summary>true nếu người dùng bấm nút đồng ý.</summary>
        public bool Confirmed { get; private set; }

        /// <summary>Hiện hộp xác nhận ở giữa cửa sổ chủ và trả về true nếu người dùng đồng ý.</summary>
        public static bool Ask(Window? owner, string title, string message, string? detail = null,
            string confirmText = "Đồng ý", string cancelText = "Hủy")
        {
            var dialog = new ConfirmDialog(title, message, detail, confirmText, cancelText);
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
