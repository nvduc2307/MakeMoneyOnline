using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.login.action;
using ManageLogin.tools.login.model;

namespace ManageLogin.tools.login.viewModel
{
    /// <summary>ViewModel của RegisterControl (hiện ngay trong LoginView). Tài khoản mới ở trạng thái chờ duyệt.</summary>
    public class RegisterViewModel : ObservableObject
    {
        private string _username = string.Empty;
        private string _displayName = string.Empty;
        private string _password = string.Empty;
        private string _confirmPassword = string.Empty;
        private string? _errorMessage;
        private bool _isBusy;
        private bool _isPasswordVisible;
        private bool _isSucceeded;

        /// <summary>Thông báo hiển thị sau khi tạo tài khoản xong (tài khoản mới ở trạng thái chưa kích hoạt).</summary>
        public const string SuccessMessage = "Vui lòng liên hệ nhà cung cấp để kích hoạt tài khoản.";

        /// <summary>true sau khi server đã tạo tài khoản: View chuyển từ form sang màn hình thành công.</summary>
        public bool IsSucceeded
        {
            get => _isSucceeded;
            private set => SetProperty(ref _isSucceeded, value);
        }

        public RegisterViewModel()
        {
            RegisterCommand = new AsyncRelayCommand(ExecuteRegisterAsync, () => !IsBusy);
            TogglePasswordVisibilityCommand = new RelayCommand(() => IsPasswordVisible = !IsPasswordVisible);
            BackCommand = new RelayCommand(() => BackRequested?.Invoke(this, EventArgs.Empty), () => !IsBusy);
        }

        /// <summary>Quay lại màn hình đăng nhập (bị khóa khi đang chờ máy chủ tạo tài khoản).</summary>
        public RelayCommand BackCommand { get; }

        /// <summary>Phát khi người dùng muốn quay lại đăng nhập; LoginViewModel lắng nghe để đổi màn hình.</summary>
        public event EventHandler? BackRequested;

        /// <summary>true = hiện mật khẩu dạng chữ (áp dụng cho cả ô mật khẩu và nhập lại).</summary>
        public bool IsPasswordVisible
        {
            get => _isPasswordVisible;
            set => SetProperty(ref _isPasswordVisible, value);
        }

        public RelayCommand TogglePasswordVisibilityCommand { get; }

        public string Username
        {
            get => _username;
            set { if (SetProperty(ref _username, value)) ErrorMessage = null; }
        }

        public string DisplayName
        {
            get => _displayName;
            set => SetProperty(ref _displayName, value);
        }

        public string Password
        {
            get => _password;
            set { if (SetProperty(ref _password, value)) ErrorMessage = null; }
        }

        public string ConfirmPassword
        {
            get => _confirmPassword;
            set { if (SetProperty(ref _confirmPassword, value)) ErrorMessage = null; }
        }

        public string? ErrorMessage
        {
            get => _errorMessage;
            set => SetProperty(ref _errorMessage, value);
        }

        public bool IsBusy
        {
            get => _isBusy;
            set
            {
                if (!SetProperty(ref _isBusy, value)) return;
                RegisterCommand.NotifyCanExecuteChanged();
                BackCommand.NotifyCanExecuteChanged();
            }
        }

        public AsyncRelayCommand RegisterCommand { get; }

        /// <summary>Phát khi đăng ký thành công, kèm thông báo của server.</summary>
        public event EventHandler<string>? Registered;

        private async Task ExecuteRegisterAsync()
        {
            string? invalid = Validate();
            if (invalid != null)
            {
                ErrorMessage = invalid;
                return;
            }

            IsBusy = true;
            ErrorMessage = null;
            try
            {
                AuthResult result = await AuthService.RegisterAsync(Username, DisplayName, Password);
                if (result.IsSuccess)
                {
                    IsSucceeded = true;
                    Registered?.Invoke(this, SuccessMessage);
                }
                else
                    ErrorMessage = result.Message;
            }
            finally
            {
                IsBusy = false;
            }
        }

        private string? Validate()
        {
            string name = Username.Trim();
            if (name.Length < 3) return "Tên đăng nhập phải có ít nhất 3 ký tự.";
            if (!char.IsAsciiLetterOrDigit(name[0]) || !name.All(c => char.IsAsciiLetterOrDigit(c) || "._@-".Contains(c)))
                return "Tên đăng nhập chỉ gồm chữ, số, dấu . _ @ - và bắt đầu bằng chữ hoặc số.";
            if (Password.Length < 8) return "Mật khẩu phải có ít nhất 8 ký tự.";
            if (Password != ConfirmPassword) return "Mật khẩu nhập lại không khớp.";
            return null;
        }
    }
}
