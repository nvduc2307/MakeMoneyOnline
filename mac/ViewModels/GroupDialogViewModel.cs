using CommunityToolkit.Mvvm.ComponentModel;

namespace ManageLoginMac.ViewModels;

/// <summary>ViewModel cho hộp thoại "Tạo nhóm mới"/"Đổi tên nhóm".</summary>
public partial class GroupDialogViewModel : ObservableObject
{
    [ObservableProperty] private string _groupName = string.Empty;
    [ObservableProperty] private string _validationMessage = string.Empty;
    [ObservableProperty] private bool _isEditMode;

    public string DialogTitle => IsEditMode ? "Đổi tên nhóm" : "Tạo nhóm mới";
    public string PrimaryButtonText => IsEditMode ? "Lưu" : "Tạo nhóm";
    public bool HasValidationMessage => !string.IsNullOrEmpty(ValidationMessage);

    partial void OnIsEditModeChanged(bool value)
    {
        OnPropertyChanged(nameof(DialogTitle));
        OnPropertyChanged(nameof(PrimaryButtonText));
    }

    partial void OnGroupNameChanged(string value) => ValidationMessage = string.Empty;

    partial void OnValidationMessageChanged(string value) => OnPropertyChanged(nameof(HasValidationMessage));

    public bool Validate()
    {
        var trimmed = GroupName?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            ValidationMessage = "Vui lòng nhập tên nhóm.";
        else if (trimmed.Length > 100)
            ValidationMessage = "Tên nhóm không được vượt quá 100 ký tự.";
        else
            ValidationMessage = string.Empty;

        return ValidationMessage.Length == 0;
    }
}
