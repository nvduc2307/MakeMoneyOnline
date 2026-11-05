using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using ManageLogin.tools.manage.model;
using ManageLogin.tools.manage.viewModel;

namespace ManageLogin.tools.manage.view
{
    /// <summary>Hộp thoại "Hồ sơ mới"/"Chỉnh sửa hồ sơ" – hiện khi bấm "Tạo Profile" hoặc nút "Sửa" của một
    /// dòng ở trang Quản lý Profile (xem <see cref="CreateProfileViewModel.LoadFromProfile"/>).</summary>
    public partial class CreateProfileDialog : Window
    {
        /// <summary>
        /// Chặn đệ quy khi đồng bộ hai chiều giữa PasswordBox.Password (không hỗ trợ Binding) và
        /// ViewModel.ProxyPassword: gõ vào PasswordBox → cập nhật ViewModel → PropertyChanged →
        /// set lại PasswordBox.Password → lại phát PasswordChanged... nếu không có cờ này sẽ lặp vô hạn.
        /// </summary>
        private bool _suppressPasswordSync;

        /// <summary>Mở hộp thoại ở chế độ tạo mới. <paramref name="sourceProfiles"/> là các hồ sơ đã có, để chọn "Sao chép từ".</summary>
        public CreateProfileDialog(IEnumerable<string>? groups = null, IEnumerable<ProfileStorageItem>? sourceProfiles = null)
            : this(editItem: null, groups, sourceProfiles)
        {
        }

        /// <summary>Mở hộp thoại; truyền <paramref name="editItem"/> để nạp sẵn dữ liệu và chuyển sang chế độ sửa.
        /// <paramref name="groups"/> là danh sách nhóm hiện có (từ trang Quản lý nhóm) để đổ vào ComboBox chọn nhóm.</summary>
        public CreateProfileDialog(ProfileStorageItem? editItem, IEnumerable<string>? groups = null, IEnumerable<ProfileStorageItem>? sourceProfiles = null)
        {
            InitializeComponent();
            var vm = new CreateProfileViewModel(groups, sourceProfiles);
            if (editItem != null)
                vm.LoadFromProfile(editItem);
            vm.PropertyChanged += ViewModel_PropertyChanged;
            DataContext = vm;

            // PasswordBox không hỗ trợ Binding nên phải tự đổ giá trị ban đầu khi mở ở chế độ sửa.
            if (editItem != null)
                PwdProxyPassword.Password = vm.ProxyPassword;
        }

        /// <summary>
        /// Giữ PasswordBox (ô ẩn mật khẩu) luôn khớp với ViewModel.ProxyPassword, kể cả khi giá trị này
        /// thay đổi từ nơi khác - vd. người dùng dán chuỗi "host:port:user:pass" vào ô "Kết nối" khiến
        /// ProxyPassword được tách/gán tự động, hoặc người dùng gõ trực tiếp vào ô hiện rõ mật khẩu.
        /// </summary>
        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(CreateProfileViewModel.ProxyPassword)) return;
            if (_suppressPasswordSync) return;
            if (PwdProxyPassword.Password == ViewModel.ProxyPassword) return;

            _suppressPasswordSync = true;
            try { PwdProxyPassword.Password = ViewModel.ProxyPassword; }
            finally { _suppressPasswordSync = false; }
        }

        private void PwdProxyPassword_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressPasswordSync) return;

            _suppressPasswordSync = true;
            try { ViewModel.ProxyPassword = PwdProxyPassword.Password; }
            finally { _suppressPasswordSync = false; }
        }

        /// <summary>Kết quả trả về: true nếu người dùng nhấn "Tạo hồ sơ".</summary>
        public bool IsCreated { get; private set; }

        /// <summary>ViewModel chứa dữ liệu form mà caller có thể đọc sau khi dialog đóng.</summary>
        public CreateProfileViewModel ViewModel => (CreateProfileViewModel)DataContext;

        private void CreateButton_Click(object sender, RoutedEventArgs e)
        {
            // Kiểm tra dữ liệu form; nếu không hợp lệ, ViewModel sẽ cập nhật ValidationMessage
            // và các cờ *Invalid để giao diện tô viền đỏ / hiển thị lỗi, dialog vẫn giữ nguyên để người dùng sửa.
            if (!ViewModel.Validate())
                return;

            IsCreated = true;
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
