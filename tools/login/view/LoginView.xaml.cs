using ManageLogin.tools.login.viewModel;
using System.Windows;
using System.Windows.Controls;

namespace ManageLogin.tools.login.view
{
    /// <summary>
    /// Màn hình đăng nhập, thiết kế phỏng theo giao diện đăng nhập của Omnilogin (app.omnilogin.net/login).
    /// </summary>
    public partial class LoginView : Window
    {
        public LoginView()
        {
            InitializeComponent();
            Title = $"{Title} v{ManageLogin.tools.update.action.UpdateService.CurrentVersion.ToString(3)}";
            var viewModel = new LoginViewModel();
            viewModel.LoginSucceeded += (_, _) => DialogResult = true;
            DataContext = viewModel;
        }

        /// <summary>Hiện sẵn thông báo (lý do phiên đã lưu không còn dùng được) ngay khi mở màn hình đăng nhập.</summary>
        public void ShowNotice(string message)
        {
            if (DataContext is LoginViewModel vm) vm.ShowNotice(message);
        }
    }
}
