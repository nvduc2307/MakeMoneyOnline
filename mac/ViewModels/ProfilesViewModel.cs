using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.manage.action;
using ManageLogin.tools.manage.model;
using ManageLoginMac.Views;

namespace ManageLoginMac.ViewModels;

/// <summary>Màn "Quản lý Profile": danh sách, tạo/sửa/xóa, mở/đóng Chrome theo từng profile.</summary>
public partial class ProfilesViewModel : ObservableObject
{
    private readonly Func<List<string>> _groupLabels;
    private bool _isAllSelected;

    [ObservableProperty] private string _searchKeyword = string.Empty;
    [ObservableProperty] private string _sortField = "ID";
    [ObservableProperty] private bool _isSortDescending;
    [ObservableProperty] private string _pageSize = "10 / trang";
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _totalPages = 1;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _selectedCount;

    public ProfilesViewModel(Func<List<string>> groupLabels)
    {
        _groupLabels = groupLabels;

        foreach (var stored in ProfileStorageService.Load().Profiles)
            Profiles.Add(ToItem(stored, stored.CreatedAt));
        foreach (var profile in Profiles)
            profile.PropertyChanged += Profile_PropertyChanged;
        Refresh();
    }

    public ObservableCollection<ProfileItem> Profiles { get; } = new();
    public ObservableCollection<ProfileItem> PageItems { get; } = new();
    public string[] SortFields { get; } = { "ID", "Tên", "Nhóm" };
    public string[] PageSizes { get; } = { "10 / trang", "20 / trang", "50 / trang" };

    /// <summary>Báo cho GroupsViewModel tính lại "Số Profile" khi một profile đổi nhóm.</summary>
    public event Action? GroupsChanged;

    public bool IsAllSelected
    {
        get => _isAllSelected;
        set
        {
            foreach (var profile in PageItems) profile.IsSelected = value;
            _isAllSelected = value;
            OnPropertyChanged();
        }
    }

    partial void OnSearchKeywordChanged(string value) { CurrentPage = 1; Refresh(); }
    partial void OnSortFieldChanged(string value) => Refresh();
    partial void OnIsSortDescendingChanged(bool value) => Refresh();
    partial void OnPageSizeChanged(string value) { CurrentPage = 1; Refresh(); }
    partial void OnCurrentPageChanged(int value) => Refresh();

    private int PageSizeNumber => int.TryParse(PageSize.Split('/')[0].Trim(), out var n) ? n : 10;

    private static string ProxyDisplay(ProfileStorageItem item) =>
        string.IsNullOrWhiteSpace(item.ProxyAddress) ? item.ProxySource : $"{item.ProxyProtocol}://{item.ProxyAddress}";

    private static ProfileItem ToItem(ProfileStorageItem item, string lastAccessed) => new()
    {
        Id = item.Id,
        Name = item.Name,
        GroupName = item.Group,
        Proxy = ProxyDisplay(item),
        Version = item.BrowserVersion,
        Status = ProfileStatus.Offline,
        LastAccessed = lastAccessed,
    };

    private bool Matches(ProfileItem p) =>
        string.IsNullOrWhiteSpace(SearchKeyword) ||
        p.Name.Contains(SearchKeyword, StringComparison.OrdinalIgnoreCase) ||
        p.GroupName.Contains(SearchKeyword, StringComparison.OrdinalIgnoreCase) ||
        p.Proxy.Contains(SearchKeyword, StringComparison.OrdinalIgnoreCase) ||
        p.Id.ToString().Contains(SearchKeyword, StringComparison.OrdinalIgnoreCase);

    private void Refresh()
    {
        IEnumerable<ProfileItem> q = Profiles.Where(Matches);
        q = SortField switch
        {
            "Tên" => q.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase),
            "Nhóm" => q.OrderBy(p => p.GroupName, StringComparer.OrdinalIgnoreCase),
            _ => q.OrderBy(p => p.Id),
        };
        if (IsSortDescending) q = q.Reverse();
        var list = q.ToList();

        TotalCount = Profiles.Count;
        TotalPages = Math.Max(1, (int)Math.Ceiling(list.Count / (double)PageSizeNumber));
        if (CurrentPage > TotalPages) { CurrentPage = TotalPages; return; }
        if (CurrentPage < 1) { CurrentPage = 1; return; }

        PageItems.Clear();
        foreach (var p in list.Skip((CurrentPage - 1) * PageSizeNumber).Take(PageSizeNumber))
            PageItems.Add(p);
        UpdateSelection();
        PrevPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    private void UpdateSelection()
    {
        SelectedCount = Profiles.Count(p => p.IsSelected);
        _isAllSelected = PageItems.Count > 0 && PageItems.All(p => p.IsSelected);
        OnPropertyChanged(nameof(IsAllSelected));
        DeleteCommand.NotifyCanExecuteChanged();
        OpenSelectedCommand.NotifyCanExecuteChanged();
        CloseSelectedCommand.NotifyCanExecuteChanged();
    }

    private void Profile_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProfileItem.IsSelected)) UpdateSelection();
    }

    private bool HasSelection() => SelectedCount > 0;

    private static ProfileStorageItem ToStorage(ProfileDialogViewModel vm, int id, string createdAt) => new()
    {
        Id = id,
        Name = vm.ProfileName.Trim(),
        Group = vm.SelectedGroup,
        StartUrls = new List<string>(vm.StartUrls),
        ProxySource = vm.ProxySource,
        ProxyProtocol = vm.ProxyProtocol,
        ProxyAddress = vm.ProxyAddress,
        BrowserEngine = vm.BrowserEngine,
        Os = vm.SelectedOs,
        Browser = vm.SelectedBrowser,
        BrowserVersion = vm.BrowserVersion,
        Resolution = vm.SelectedResolution,
        Language = vm.SelectedLanguage,
        CreatedAt = createdAt,
    };

    [RelayCommand]
    private async Task CreateAsync()
    {
        var vm = await Dialogs.ShowProfileDialogAsync(null, _groupLabels());
        if (vm == null) return;

        var saved = ProfileStorageService.AddProfile(ToStorage(vm, 0, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
        var item = ToItem(saved, "Vừa tạo");
        item.PropertyChanged += Profile_PropertyChanged;
        Profiles.Add(item);
        Refresh();
        GroupsChanged?.Invoke();
        MainViewModel.Toast?.Success($"Đã tạo hồ sơ \"{saved.Name}\".");
    }

    [RelayCommand]
    private async Task ModifyAsync(ProfileItem? profile)
    {
        if (profile == null) return;

        var stored = ProfileStorageService.GetById(profile.Id);
        if (stored == null)
        {
            MainViewModel.Toast?.Error($"Không tìm thấy dữ liệu của hồ sơ \"{profile.Name}\".");
            return;
        }

        var vm = await Dialogs.ShowProfileDialogAsync(stored, _groupLabels());
        if (vm == null) return;

        var updated = ToStorage(vm, stored.Id, stored.CreatedAt);
        ProfileStorageService.UpdateProfile(updated);

        profile.Name = updated.Name;
        profile.GroupName = updated.Group;
        profile.Proxy = ProxyDisplay(updated);
        profile.Version = updated.BrowserVersion;
        Refresh();
        GroupsChanged?.Invoke();
        MainViewModel.Toast?.Success($"Đã cập nhật hồ sơ \"{updated.Name}\".");
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        var selected = Profiles.Where(p => p.IsSelected).ToList();
        if (selected.Count == 0) return;

        var message = selected.Count == 1
            ? $"Bạn có chắc chắn muốn xóa hồ sơ \"{selected[0].Name}\"? Hành động này không thể hoàn tác."
            : $"Bạn có chắc chắn muốn xóa {selected.Count} hồ sơ đã chọn? Hành động này không thể hoàn tác.";
        if (!await Dialogs.ConfirmAsync("Xác nhận xóa hồ sơ", message)) return;

        foreach (var profile in selected)
        {
            if (ChromeLauncherService.IsRunning(profile.Id))
            {
                ChromeLauncherService.Close(profile.Id);
                // Chờ Chrome thoát hẳn (tối đa ~6 giây) trước khi xóa thư mục dữ liệu.
                for (int i = 0; i < 30 && ChromeLauncherService.IsRunning(profile.Id); i++)
                    await Task.Delay(200);
            }

            ProfileStorageService.RemoveProfile(profile.Id);
            ChromeLauncherService.DeleteProfileDataDirectory(profile.Id);

            profile.PropertyChanged -= Profile_PropertyChanged;
            Profiles.Remove(profile);
        }

        Refresh();
        GroupsChanged?.Invoke();
    }

    [RelayCommand]
    private async Task ToggleOpenAsync(ProfileItem? profile)
    {
        if (profile == null) return;

        // Đang mở -> nút đã chuyển thành "Đóng". Trạng thái tự về Offline khi tiến trình Chrome thoát (sự kiện Exited).
        if (ChromeLauncherService.IsRunning(profile.Id))
        {
            ChromeLauncherService.Close(profile.Id);
            return;
        }

        await OpenSingleAsync(profile);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task OpenSelectedAsync()
    {
        foreach (var profile in Profiles.Where(p => p.IsSelected && !ChromeLauncherService.IsRunning(p.Id)).ToList())
            await OpenSingleAsync(profile);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void CloseSelected()
    {
        foreach (var profile in Profiles.Where(p => p.IsSelected))
            ChromeLauncherService.Close(profile.Id);
    }

    /// <summary>Kiểm tra proxy rồi mở Chrome cho một hồ sơ; proxy lỗi thì báo và không mở trình duyệt.</summary>
    private async Task OpenSingleAsync(ProfileItem profile)
    {
        var stored = ProfileStorageService.GetById(profile.Id);
        if (stored == null)
        {
            MainViewModel.Toast?.Error($"Không tìm thấy dữ liệu của hồ sơ \"{profile.Name}\".");
            return;
        }

        var proxyCheck = await ProxyTestService.TestAsync(stored.ProxySource, stored.ProxyProtocol, stored.ProxyAddress);
        if (!proxyCheck.Success)
        {
            MainViewModel.Toast?.Error($"[{profile.Name}] Proxy không hợp lệ - {proxyCheck.ErrorMessage ?? "kiểm tra kết nối thất bại."}");
            return;
        }
        MainViewModel.Toast?.Success($"[{profile.Name}] Proxy OK (IP: {proxyCheck.PublicIp})");

        try
        {
            var process = ChromeLauncherService.Launch(stored);

            profile.Status = ProfileStatus.Running;
            profile.IsOpen = true;
            profile.LastAccessed = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            process.Exited += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                profile.Status = ProfileStatus.Offline;
                profile.IsOpen = false;
            });
        }
        catch (Exception ex)
        {
            profile.Status = ProfileStatus.Offline;
            profile.IsOpen = false;
            MainViewModel.Toast?.Error($"[{profile.Name}] Không thể mở Chrome: {ex.Message}");
        }
    }

    [RelayCommand]
    private void ReverseSort() => IsSortDescending = !IsSortDescending;

    [RelayCommand]
    private void Reload()
    {
        var running = Profiles.Where(p => p.IsOpen).ToDictionary(p => p.Id);
        foreach (var profile in Profiles) profile.PropertyChanged -= Profile_PropertyChanged;
        Profiles.Clear();
        foreach (var stored in ProfileStorageService.Load().Profiles)
        {
            var item = ToItem(stored, stored.CreatedAt);
            if (running.TryGetValue(stored.Id, out var old))
            {
                item.IsOpen = true;
                item.Status = old.Status;
                item.LastAccessed = old.LastAccessed;
            }
            item.PropertyChanged += Profile_PropertyChanged;
            Profiles.Add(item);
        }
        Refresh();
        GroupsChanged?.Invoke();
    }

    [RelayCommand(CanExecute = nameof(CanPrev))]
    private void PrevPage() => CurrentPage--;

    [RelayCommand(CanExecute = nameof(CanNext))]
    private void NextPage() => CurrentPage++;

    private bool CanPrev() => CurrentPage > 1;
    private bool CanNext() => CurrentPage < TotalPages;
}
