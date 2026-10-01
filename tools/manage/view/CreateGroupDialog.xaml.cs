using System.Windows;
using ManageLogin.tools.manage.viewModel;

namespace ManageLogin.tools.manage.view
{
    /// <summary>Hộp thoại "Tạo nhóm mới"/"Đổi tên nhóm" – hiện khi bấm "Tạo nhóm mới" hoặc nút "Sửa" của
    /// một dòng ở trang Quản lý nhóm.</summary>
    public partial class CreateGroupDialog : Window
    {
        /// <summary>Mở hộp thoại ở chế độ tạo mới.</summary>
        public CreateGroupDialog() : this(existingName: null)
        {
        }

        /// <summary>Mở hộp thoại; truyền <paramref name="existingName"/> để nạp sẵn tên nhóm và chuyển sang chế độ sửa.</summary>
        public CreateGroupDialog(string? existingName)
        {
            InitializeComponent();
            var vm = new GroupDialogViewModel();
            if (existingName != null)
            {
                vm.GroupName = existingName;
                vm.IsEditMode = true;
            }
            DataContext = vm;

            Loaded += (_, _) =>
            {
                TxtGroupName.Focus();
                TxtGroupName.SelectAll();
            };
        }

        /// <summary>ViewModel chứa tên nhóm đã nhập mà caller có thể đọc sau khi dialog đóng.</summary>
        public GroupDialogViewModel ViewModel => (GroupDialogViewModel)DataContext;

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (!ViewModel.Validate())
                return;

            DialogResult = true;
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
