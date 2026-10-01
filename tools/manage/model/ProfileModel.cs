using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ManageLogin.tools.manage.model
{
    /// <summary>Trạng thái hoạt động của một profile trình duyệt.</summary>
    public enum ProfileStatus
    {
        Offline,
        Online,
        Running
    }

    /// <summary>Một dòng dữ liệu trong bảng "Quản lý Profile".</summary>
    public class ProfileItem : ObservableObject
    {
        private bool _isSelected;
        private bool _isOpen;
        private ProfileStatus _status = ProfileStatus.Offline;
        private string _lastAccessed = string.Empty;
        private string _name = string.Empty;
        private string _groupName = string.Empty;
        private string _proxy = string.Empty;
        private string _version = string.Empty;

        public int Id { get; set; }
        public ObservableCollection<string> Tags { get; set; } = new();

        /// <summary>SetProperty (thay vì auto-property) để bảng tự cập nhật ngay sau khi sửa hồ sơ (xem ModifyProfileCommand).</summary>
        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value);
        }

        public string GroupName
        {
            get => _groupName;
            set => SetProperty(ref _groupName, value);
        }

        public string Proxy
        {
            get => _proxy;
            set => SetProperty(ref _proxy, value);
        }

        public string Version
        {
            get => _version;
            set => SetProperty(ref _version, value);
        }

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public bool IsOpen
        {
            get => _isOpen;
            set => SetProperty(ref _isOpen, value);
        }

        /// <summary>Trạng thái hiện tại (Offline/Online/Running); đổi giá trị này để chấm tròn trên bảng tự cập nhật màu.</summary>
        public ProfileStatus Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }

        /// <summary>Thời điểm truy cập gần nhất, cập nhật lại mỗi khi mở Chrome cho profile này.</summary>
        public string LastAccessed
        {
            get => _lastAccessed;
            set => SetProperty(ref _lastAccessed, value);
        }
    }

    /// <summary>Một mục trong thanh điều hướng bên trái.</summary>
    public class NavItem : ObservableObject
    {
        private bool _isSelected;

        public string Icon { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public bool HasSubmenu { get; set; }
        public bool ShowStatusDot { get; set; }

        /// <summary>Khoá xác định UserControl nào sẽ hiển thị cho mục menu này (xem ManageView.xaml).</summary>
        public string ContentKey { get; set; } = "placeholder";

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }
    }
}
