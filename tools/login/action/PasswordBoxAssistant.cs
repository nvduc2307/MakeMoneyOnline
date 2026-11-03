using System.Windows;
using System.Windows.Controls;

namespace ManageLogin.tools.login.action
{
    /// <summary>
    /// Attached property cho phép binding PasswordBox.Password trong MVVM
    /// (PasswordBox không hỗ trợ binding trực tiếp vì lý do bảo mật của WPF).
    /// </summary>
    public static class PasswordBoxAssistant
    {
        public static readonly DependencyProperty BoundPassword = DependencyProperty.RegisterAttached(
            "BoundPassword", typeof(string), typeof(PasswordBoxAssistant),
            // BindsTwoWayByDefault: nếu không, binding mặc định một chiều và chữ gõ vào ô không bao giờ lên ViewModel.
            // Mặc định null (không phải ""): binding khởi tạo bằng "" phải được coi là một thay đổi
            // thì OnBoundPasswordChanged mới chạy và gắn PasswordChanged.
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnBoundPasswordChanged));

        private static readonly DependencyProperty IsUpdating = DependencyProperty.RegisterAttached(
            "IsUpdating", typeof(bool), typeof(PasswordBoxAssistant), new PropertyMetadata(false));

        public static void SetBoundPassword(DependencyObject dp, string? value) => dp.SetValue(BoundPassword, value);

        public static string? GetBoundPassword(DependencyObject dp) => (string?)dp.GetValue(BoundPassword);

        private static void OnBoundPasswordChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not PasswordBox box) return;

            box.PasswordChanged -= HandlePasswordChanged;

            if (!(bool)box.GetValue(IsUpdating))
            {
                box.Password = e.NewValue as string ?? string.Empty;
            }

            box.PasswordChanged += HandlePasswordChanged;
        }

        private static void HandlePasswordChanged(object sender, RoutedEventArgs e)
        {
            var box = (PasswordBox)sender;
            box.SetValue(IsUpdating, true);
            SetBoundPassword(box, box.Password);
            box.SetValue(IsUpdating, false);
        }
    }
}
