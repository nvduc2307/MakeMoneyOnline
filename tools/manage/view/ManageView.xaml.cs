using System.Windows;
using System.Windows.Input;
using ManageLogin.tools.manage.model;
using ManageLogin.tools.manage.viewModel;

namespace ManageLogin.tools.manage.view
{
    /// <summary>Màn hình quản lý profile hiển thị sau khi đăng nhập Omnilogin thành công.</summary>
    public partial class ManageView : Window
    {
        public ManageView()
        {
            InitializeComponent();
            Title = $"{Title} v{ManageLogin.tools.update.action.UpdateService.CurrentVersion.ToString(3)}";
            DataContext = new ManageViewModel();
        }

        /// <summary>Bấm chuột giữa vào tên tab để đóng nhanh tab đó (CloseTabCommand tự chặn khi chỉ còn 1 tab).</summary>
        private void TabButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            if (sender is not FrameworkElement { DataContext: ManageTabItem tab }) return;
            if (DataContext is not ManageViewModel vm) return;

            if (vm.CloseTabCommand.CanExecute(tab))
                vm.CloseTabCommand.Execute(tab);
        }
    }
}
