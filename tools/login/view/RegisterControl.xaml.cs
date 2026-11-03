using System.Windows.Controls;

namespace ManageLogin.tools.login.view
{
    /// <summary>
    /// Thẻ đăng ký, hiện ngay trong LoginView (cùng cửa sổ, cùng vị trí giữa màn hình với thẻ đăng nhập).
    /// DataContext là RegisterViewModel do LoginViewModel tạo khi bấm "Đăng ký".
    /// </summary>
    public partial class RegisterControl : UserControl
    {
        public RegisterControl()
        {
            InitializeComponent();
        }
    }
}
