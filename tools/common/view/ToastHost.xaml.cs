using System.Windows.Controls;

namespace ManageLogin.tools.common.view
{
    /// <summary>Overlay hiển thị ToastService.Instance. Xem hướng dẫn sử dụng trong ToastHost.xaml.</summary>
    public partial class ToastHost : UserControl
    {
        public ToastHost()
        {
            InitializeComponent();
            DataContext = ToastService.Instance;
        }
    }
}
