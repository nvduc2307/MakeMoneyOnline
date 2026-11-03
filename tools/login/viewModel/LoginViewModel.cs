using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.login.action;
using ManageLogin.tools.login.model;

namespace ManageLogin.tools.login.viewModel
{
    /// <summary>ViewModel cho màn hình đăng nhập (view/LoginView.xaml).</summary>
    public class LoginViewModel : ObservableObject
    {
        private string _username = string.Empty;
        private string _password = string.Empty;
        private bool _rememberMe;
        private bool _isOwnerSelected = true;
        private bool _isPasswordVisible;
        private string? _errorMessage;
        private bool _isBusy;

        public LoginViewModel()
        {
            LoginCommand = new RelayCommand<object>(ExecuteLogin, CanExecuteLogin);
            TogglePasswordVisibilityCommand = new RelayCommand(() => IsPasswordVisible = !IsPasswordVisible);
            GoToSignupCommand = new RelayCommand(OpenRegister);
            ForgotPasswordCommand = new RelayCommand(() => MessageBox.Show("TODO: mở màn hình quên mật khẩu.", "Forget password"));
        }

        // RelayCommand của CommunityToolkit không tự kiểm tra lại CanExecute khi dữ liệu đổi (khác RelayCommand cũ của WPF),
        // nên phải gọi NotifyCanExecuteChanged mỗi khi một điều kiện của CanExecuteLogin thay đổi; nếu không nút "Đăng nhập" bị khóa mãi.
        public string Username
        {
            get => _username;
            set
            {
                if (!SetProperty(ref _username, value)) return;
                ErrorMessage = null;
                LoginCommand.NotifyCanExecuteChanged();
            }
        }

        public string Password
        {
            get => _password;
            set
            {
                if (!SetProperty(ref _password, value)) return;
                ErrorMessage = null;
                LoginCommand.NotifyCanExecuteChanged();
            }
        }

        public bool RememberMe
        {
            get => _rememberMe;
            set => SetProperty(ref _rememberMe, value);
        }

        /// <summary>true = tab "Owner" đang chọn, false = tab "Member" đang chọn.</summary>
        public bool IsOwnerSelected
        {
            get => _isOwnerSelected;
            set
            {
                if (SetProperty(ref _isOwnerSelected, value))
                    OnPropertyChanged(nameof(AccountType));
            }
        }

        public LoginAccountType AccountType => IsOwnerSelected ? LoginAccountType.Owner : LoginAccountType.Member;

        public bool IsPasswordVisible
        {
            get => _isPasswordVisible;
            set => SetProperty(ref _isPasswordVisible, value);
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
                if (SetProperty(ref _isBusy, value)) LoginCommand.NotifyCanExecuteChanged();
            }
        }

        public RelayCommand<object> LoginCommand { get; }
        public RelayCommand TogglePasswordVisibilityCommand { get; }
        public RelayCommand GoToSignupCommand { get; }
        public RelayCommand ForgotPasswordCommand { get; }

        /// <summary>Hiện sẵn một thông báo khi mở màn hình (ví dụ lý do phiên đã lưu bị từ chối lúc khởi động).</summary>
        public void ShowNotice(string message) => ErrorMessage = message;

        private RegisterViewModel? _register;

        /// <summary>ViewModel của thẻ đăng ký; khác null khi đang ở chế độ đăng ký (LoginView hiện RegisterControl thay cho thẻ đăng nhập).</summary>
        public RegisterViewModel? Register
        {
            get => _register;
            private set
            {
                if (!SetProperty(ref _register, value)) return;
                OnPropertyChanged(nameof(IsRegisterMode));
            }
        }

        public bool IsRegisterMode => Register != null;

        /// <summary>Chuyển sang thẻ đăng ký ngay trong cửa sổ đăng nhập (cùng vị trí giữa màn hình).</summary>
        private void OpenRegister()
        {
            ErrorMessage = null;
            var register = new RegisterViewModel();
            register.BackRequested += OnRegisterBackRequested;
            Register = register;
        }

        private void OnRegisterBackRequested(object? sender, EventArgs e)
        {
            if (sender is not RegisterViewModel register) return;
            register.BackRequested -= OnRegisterBackRequested;

            // Đăng ký xong thì điền sẵn tên đăng nhập vừa tạo cho tiện.
            if (register.IsSucceeded)
            {
                Username = register.Username.Trim();
                Password = string.Empty;
            }
            Register = null;
        }

        private bool CanExecuteLogin(object? _)
            => !IsBusy && !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrWhiteSpace(Password);

        private async void ExecuteLogin(object? _)
        {
            IsBusy = true;
            ErrorMessage = null;
            try
            {
                var model = new LoginModel
                {
                    Username = Username,
                    Password = Password,
                    RememberMe = RememberMe,
                    AccountType = AccountType
                };

                AuthResult result = await AuthService.LoginAsync(
                    model.Username, model.Password, model.RememberMe, model.AccountType);

                if (result.IsSuccess)
                    LoginSucceeded?.Invoke(this, EventArgs.Empty);
                else
                    ErrorMessage = result.Message;
            }
            finally
            {
                IsBusy = false;
                LoginCommand.NotifyCanExecuteChanged();
            }
        }

        /// <summary>Phát khi đăng nhập thành công để cửa sổ đóng lại và mở màn hình chính.</summary>
        public event EventHandler? LoginSucceeded;
    }
}
