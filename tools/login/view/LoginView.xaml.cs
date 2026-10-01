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
            DataContext = new LoginViewModel();
        }
    }
}
