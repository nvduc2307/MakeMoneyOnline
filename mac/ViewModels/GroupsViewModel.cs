using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.manage.action;
using ManageLogin.tools.manage.model;
using ManageLoginMac.Views;

namespace ManageLoginMac.ViewModels;

/// <summary>Màn "Quản lý nhóm": tạo / đổi tên / xóa nhóm, tìm kiếm, sắp xếp, phân trang (giống bản Windows).</summary>
public partial class GroupsViewModel : ObservableObject
{
    private ProfilesViewModel? _profiles;
    private bool _isAllSelected;

    [ObservableProperty] private string _searchKeyword = string.Empty;
    [ObservableProperty] private string _sortField = "ID";
    [ObservableProperty] private bool _isSortDescending;
    [ObservableProperty] private string _pageSize = "10 / trang";
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages = 1;
    [ObservableProperty] private int _selectedCount;

    public GroupsViewModel()
    {
        foreach (var stored in GroupStorageService.LoadAll())
            Groups.Add(ToItem(stored));
        foreach (var group in Groups)
            group.PropertyChanged += Group_PropertyChanged;
        Refresh();
    }

    public ObservableCollection<GroupItem> Groups { get; } = new();
    public ObservableCollection<GroupItem> PageItems { get; } = new();
    public string[] SortFields { get; } = { "ID", "Tên", "Ngày tạo" };
    public string[] PageSizes { get; } = { "10 / trang", "20 / trang", "50 / trang" };

    public bool IsAllSelected
    {
        get => _isAllSelected;
        set
        {
            foreach (var group in PageItems) group.IsSelected = value;
            _isAllSelected = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Gắn danh sách profile để tính "Số Profile" của từng nhóm và chuyển profile về nhóm mặc định khi xóa nhóm.</summary>
    public void AttachProfiles(ProfilesViewModel profiles)
    {
        _profiles = profiles;
        profiles.Profiles.CollectionChanged += (_, _) => RecomputeProfileCounts();
        profiles.GroupsChanged += RecomputeProfileCounts;
        RecomputeProfileCounts();
    }

    /// <summary>Nhãn "id: Tên nhóm" của mọi nhóm, để đổ vào ô chọn nhóm của hộp thoại Hồ sơ.</summary>
    public List<string> GroupLabels() => Groups.Select(g => $"{g.Id}: {g.Name}").ToList();

    partial void OnSearchKeywordChanged(string value) { CurrentPage = 1; Refresh(); }
    partial void OnSortFieldChanged(string value) => Refresh();
    partial void OnIsSortDescendingChanged(bool value) => Refresh();
    partial void OnPageSizeChanged(string value) { CurrentPage = 1; Refresh(); }
    partial void OnCurrentPageChanged(int value) => Refresh();

    private int PageSizeNumber => int.TryParse(PageSize.Split('/')[0].Trim(), out var n) ? n : 10;

    private bool Matches(GroupItem g) =>
        string.IsNullOrWhiteSpace(SearchKeyword) ||
        g.Name.Contains(SearchKeyword, StringComparison.OrdinalIgnoreCase) ||
        g.Id.ToString().Contains(SearchKeyword, StringComparison.OrdinalIgnoreCase);

    private void Refresh()
    {
        IEnumerable<GroupItem> q = Groups.Where(Matches);
        q = SortField switch
        {
            "Tên" => q.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase),
            "Ngày tạo" => q.OrderBy(g => g.CreatedAt, StringComparer.Ordinal),
            _ => q.OrderBy(g => g.Id),
        };
        if (IsSortDescending) q = q.Reverse();
        var list = q.ToList();

        TotalCount = list.Count;
        TotalPages = Math.Max(1, (int)Math.Ceiling(list.Count / (double)PageSizeNumber));
        if (CurrentPage > TotalPages) { CurrentPage = TotalPages; return; }
        if (CurrentPage < 1) { CurrentPage = 1; return; }

        PageItems.Clear();
        foreach (var g in list.Skip((CurrentPage - 1) * PageSizeNumber).Take(PageSizeNumber))
            PageItems.Add(g);
        UpdateSelection();
        PrevPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    private void UpdateSelection()
    {
        SelectedCount = Groups.Count(g => g.IsSelected);
        _isAllSelected = PageItems.Count > 0 && PageItems.All(g => g.IsSelected);
        OnPropertyChanged(nameof(IsAllSelected));
        DeleteCommand.NotifyCanExecuteChanged();
    }

    private void Group_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GroupItem.IsSelected)) UpdateSelection();
    }

    private void RecomputeProfileCounts()
    {
        if (_profiles == null) return;
        foreach (var group in Groups)
            group.ProfileCount = _profiles.Profiles.Count(p => GroupStorageService.ExtractGroupId(p.GroupName) == group.Id);
    }

    private static GroupItem ToItem(GroupStorageItem stored) => new()
    {
        Id = stored.Id,
        Name = stored.Name,
        CreatedAt = stored.CreatedAt,
        CreatedAtDisplay = FormatRelativeTime(stored.CreatedAt),
    };

    [RelayCommand]
    private async Task CreateAsync()
    {
        var vm = await Dialogs.ShowGroupDialogAsync(null);
        if (vm == null) return;

        var saved = GroupStorageService.AddGroup(vm.GroupName);
        var item = ToItem(saved);
        item.PropertyChanged += Group_PropertyChanged;
        Groups.Add(item);
        RecomputeProfileCounts();
        Refresh();
        MainViewModel.Toast?.Success($"Đã tạo nhóm \"{saved.Name}\".");
    }

    [RelayCommand]
    private async Task ModifyAsync(GroupItem? group)
    {
        if (group == null) return;

        var vm = await Dialogs.ShowGroupDialogAsync(group.Name);
        if (vm == null) return;

        var newName = vm.GroupName.Trim();
        GroupStorageService.RenameGroup(group.Id, newName);
        group.Name = newName;

        if (_profiles != null)
        {
            var newLabel = $"{group.Id}: {newName}";
            foreach (var profile in _profiles.Profiles.Where(p => GroupStorageService.ExtractGroupId(p.GroupName) == group.Id))
                profile.GroupName = newLabel;
        }

        MainViewModel.Toast?.Success($"Đã cập nhật nhóm \"{newName}\".");
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        var selected = Groups.Where(g => g.IsSelected).ToList();
        if (selected.Count == 0) return;

        if (selected.Any(g => g.Id == GroupStorageService.DefaultGroupId))
        {
            MainViewModel.Toast?.Error("Không thể xóa nhóm mặc định.");
            selected = selected.Where(g => g.Id != GroupStorageService.DefaultGroupId).ToList();
            if (selected.Count == 0) return;
        }

        var message = selected.Count == 1
            ? $"Bạn có chắc chắn muốn xóa nhóm \"{selected[0].Name}\"? Các profile trong nhóm sẽ được chuyển về nhóm mặc định."
            : $"Bạn có chắc chắn muốn xóa {selected.Count} nhóm đã chọn? Các profile trong các nhóm này sẽ được chuyển về nhóm mặc định.";
        if (!await Dialogs.ConfirmAsync("Xác nhận xóa nhóm", message)) return;

        GroupStorageService.RemoveGroups(selected.Select(g => g.Id));

        var defaultGroup = Groups.First(g => g.Id == GroupStorageService.DefaultGroupId);
        var defaultLabel = $"{defaultGroup.Id}: {defaultGroup.Name}";
        var removedIds = new HashSet<int>(selected.Select(g => g.Id));
        if (_profiles != null)
        {
            foreach (var profile in _profiles.Profiles.Where(p => removedIds.Contains(GroupStorageService.ExtractGroupId(p.GroupName) ?? -1)))
                profile.GroupName = defaultLabel;
        }

        foreach (var group in selected)
        {
            group.PropertyChanged -= Group_PropertyChanged;
            Groups.Remove(group);
        }

        RecomputeProfileCounts();
        Refresh();
    }

    private bool HasSelection() => SelectedCount > 0;

    [RelayCommand]
    private void ReverseSort() => IsSortDescending = !IsSortDescending;

    [RelayCommand]
    private void Reload()
    {
        foreach (var group in Groups) group.PropertyChanged -= Group_PropertyChanged;
        Groups.Clear();
        foreach (var stored in GroupStorageService.LoadAll())
        {
            var item = ToItem(stored);
            item.PropertyChanged += Group_PropertyChanged;
            Groups.Add(item);
        }
        RecomputeProfileCounts();
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanPrev))]
    private void PrevPage() => CurrentPage--;

    [RelayCommand(CanExecute = nameof(CanNext))]
    private void NextPage() => CurrentPage++;

    private bool CanPrev() => CurrentPage > 1;
    private bool CanNext() => CurrentPage < TotalPages;

    /// <summary>Định dạng thời điểm tạo (yyyy-MM-dd HH:mm:ss) thành chuỗi tương đối kiểu "3 ngày trước".</summary>
    public static string FormatRelativeTime(string createdAt)
    {
        if (!DateTime.TryParse(createdAt, out var time))
            return createdAt;

        var span = DateTime.Now - time;
        if (span.TotalMinutes < 1) return "Vừa xong";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} phút trước";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours} giờ trước";
        if (span.TotalDays < 30) return $"{(int)span.TotalDays} ngày trước";
        if (span.TotalDays < 365) return $"{(int)(span.TotalDays / 30)} tháng trước";
        return $"{(int)(span.TotalDays / 365)} năm trước";
    }
}
