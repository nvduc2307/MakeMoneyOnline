using CommunityToolkit.Mvvm.ComponentModel;

namespace ManageLogin.tools.manage.viewModel
{
    /// <summary>ViewModel cho hộp thoại "Tạo nhóm mới"/"Đổi tên nhóm" (xem view/CreateGroupDialog.xaml).</summary>
    public class GroupDialogViewModel : ObservableObject
    {
        private string _groupName = string.Empty;
        private bool _isNameInvalid;
        private string _validationMessage = string.Empty;
        private bool _isEditMode;

        public string GroupName
        {
            get => _groupName;
            set
            {
                if (SetProperty(ref _groupName, value))
                    IsNameInvalid = false;
            }
        }

        public bool IsNameInvalid
        {
            get => _isNameInvalid;
            private set => SetProperty(ref _isNameInvalid, value);
        }

        public string ValidationMessage
        {
            get => _validationMessage;
            private set
            {
                if (SetProperty(ref _validationMessage, value))
                    OnPropertyChanged(nameof(HasValidationMessage));
            }
        }

        public bool HasValidationMessage => !string.IsNullOrEmpty(ValidationMessage);

        public bool IsEditMode
        {
            get => _isEditMode;
            set
            {
                if (SetProperty(ref _isEditMode, value))
                {
                    OnPropertyChanged(nameof(DialogTitle));
                    OnPropertyChanged(nameof(PrimaryButtonText));
                }
            }
        }

        public string DialogTitle => IsEditMode ? "Đổi tên nhóm" : "Tạo nhóm mới";

        public string PrimaryButtonText => IsEditMode ? "Lưu" : "Tạo nhóm";

        /// <summary>Kiểm tra tên nhóm khi bấm nút chính. Trả về true nếu hợp lệ.</summary>
        public bool Validate()
        {
            var trimmed = GroupName?.Trim() ?? string.Empty;

            IsNameInvalid = string.IsNullOrWhiteSpace(trimmed);
            ValidationMessage = IsNameInvalid ? "Vui lòng nhập tên nhóm." : string.Empty;

            if (!IsNameInvalid && trimmed.Length > 100)
            {
                IsNameInvalid = true;
                ValidationMessage = "Tên nhóm không được vượt quá 100 ký tự.";
            }

            return !IsNameInvalid;
        }
    }
}
