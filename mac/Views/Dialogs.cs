using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using ManageLogin.tools.manage.model;
using ManageLoginMac.ViewModels;

namespace ManageLoginMac.Views;

/// <summary>Mở các hộp thoại modal gắn với cửa sổ chính và trả kết quả cho ViewModel.</summary>
public static class Dialogs
{
    private static Window Owner => App.MainWindow
        ?? throw new InvalidOperationException("Cửa sổ chính chưa được khởi tạo.");

    /// <summary>Hộp thoại tạo/sửa hồ sơ; trả về ViewModel đã nhập nếu bấm nút chính, null nếu hủy.</summary>
    public static async Task<ProfileDialogViewModel?> ShowProfileDialogAsync(ProfileStorageItem? edit, IEnumerable<string> groups)
    {
        var vm = new ProfileDialogViewModel(groups);
        if (edit != null) vm.LoadFromProfile(edit);

        var dialog = new ProfileDialog { DataContext = vm };
        return await dialog.ShowDialog<bool>(Owner) ? vm : null;
    }

    /// <summary>Hộp thoại tạo nhóm (existingName = null) hoặc đổi tên nhóm.</summary>
    public static async Task<GroupDialogViewModel?> ShowGroupDialogAsync(string? existingName)
    {
        var vm = new GroupDialogViewModel();
        if (existingName != null)
        {
            vm.GroupName = existingName;
            vm.IsEditMode = true;
        }

        var dialog = new GroupDialog { DataContext = vm };
        return await dialog.ShowDialog<bool>(Owner) ? vm : null;
    }

    public static async Task<bool> ConfirmAsync(string title, string message)
    {
        var dialog = new ConfirmDialog(title, message);
        return await dialog.ShowDialog<bool>(Owner);
    }
}

/// <summary>Chuyển trạng thái profile thành màu chấm tròn (xám = tắt, xanh = đang chạy).</summary>
public static class Converters
{
    public static readonly IValueConverter StatusBrush = new FuncValueConverter<ProfileStatus, IBrush>(status => status switch
    {
        ProfileStatus.Running => Brushes.LimeGreen,
        ProfileStatus.Online => Brushes.DodgerBlue,
        _ => Brushes.LightGray,
    });
}
