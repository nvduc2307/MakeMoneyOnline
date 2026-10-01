using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ManageLogin.tools.manage.viewModel
{
    /// <summary>ViewModel dùng chung cho khối "Trạng thái dịch vụ" (Xoay Proxy, Tạo Proxy IPv6, DCOM Proxy 5G...).</summary>
    public class ServiceToggleViewModel : ObservableObject
    {
        private bool _isOn;

        public ServiceToggleViewModel()
        {
            ToggleCommand = new RelayCommand(() => IsOn = !IsOn);
        }

        public bool IsOn
        {
            get => _isOn;
            set
            {
                if (SetProperty(ref _isOn, value))
                {
                    OnPropertyChanged(nameof(StatusText));
                    OnPropertyChanged(nameof(ToggleButtonText));
                }
            }
        }

        public string StatusText => IsOn ? "Đang bật" : "Đang tắt";
        public string ToggleButtonText => IsOn ? "Tắt đi" : "Bật lên";

        public RelayCommand ToggleCommand { get; }
    }
}
