using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ManageLoginMac.ViewModels;

/// <summary>ViewModel của cửa sổ chính: thanh điều hướng 3 mục (Profile / Nhóm / 2FA) và thông báo (toast) dùng chung.</summary>
public partial class MainViewModel : ObservableObject
{
    private int _toastVersion;

    [ObservableProperty] private int _selectedTab;
    [ObservableProperty] private string _toastMessage = string.Empty;
    [ObservableProperty] private bool _toastVisible;
    [ObservableProperty] private bool _toastIsError;

    public MainViewModel()
    {
        Toast = this;
        Groups = new GroupsViewModel();
        Profiles = new ProfilesViewModel(() => Groups.GroupLabels());
        Groups.AttachProfiles(Profiles);
        TwoFactor = new TwoFactorViewModel();
    }

    /// <summary>Thể hiện duy nhất, để các ViewModel con gọi Toast.Success()/Error() mà không cần tham chiếu cửa sổ.</summary>
    public static MainViewModel? Toast { get; private set; }

    public ProfilesViewModel Profiles { get; }
    public GroupsViewModel Groups { get; }
    public TwoFactorViewModel TwoFactor { get; }

    public bool IsProfilesTab => SelectedTab == 0;
    public bool IsGroupsTab => SelectedTab == 1;
    public bool IsTwoFactorTab => SelectedTab == 2;

    partial void OnSelectedTabChanged(int value)
    {
        OnPropertyChanged(nameof(IsProfilesTab));
        OnPropertyChanged(nameof(IsGroupsTab));
        OnPropertyChanged(nameof(IsTwoFactorTab));
    }

    [RelayCommand]
    private void SelectTab(string index) => SelectedTab = int.Parse(index);

    public void Success(string message) => Show(message, false);

    public void Error(string message) => Show(message, true);

    private async void Show(string message, bool isError)
    {
        var version = ++_toastVersion;
        ToastMessage = message;
        ToastIsError = isError;
        ToastVisible = true;

        await Task.Delay(isError ? 5000 : 3000);
        if (version == _toastVersion)
            Dispatcher.UIThread.Post(() => ToastVisible = false);
    }
}
