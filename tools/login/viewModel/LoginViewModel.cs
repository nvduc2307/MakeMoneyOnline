using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
            GoToSignupCommand = new RelayCommand(() => MessageBox.Show("TODO: mở màn hình đăng ký.", "Signup"));
            ForgotPasswordCommand = new RelayCommand(() => MessageBox.Show("TODO: mở màn hình quên mật khẩu.", "Forget password"));
        }

        public string Username
        {
            get => _username;
            set { if (SetProperty(ref _username, value)) ErrorMessage = null; }
        }

        public string Password
        {
            get => _password;
            set { if (SetProperty(ref _password, value)) ErrorMessage = null; }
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
            set => SetProperty(ref _isBusy, value);
        }

        public RelayCommand<object> LoginCommand { get; }
        public RelayCommand TogglePasswordVisibilityCommand { get; }
        public RelayCommand GoToSignupCommand { get; }
        public RelayCommand ForgotPasswordCommand { get; }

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

                // TODO: thay đoạn giả lập dưới đây bằng lời gọi service xác thực thật (API/local DB).
                await Task.Delay(600);
                bool success = true;

                if (!success)
                {
                    ErrorMessage = "Tên đăng nhập hoặc mật khẩu không đúng.";
                }
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
