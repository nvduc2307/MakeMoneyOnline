using CommunityToolkit.Mvvm.ComponentModel;

namespace ManageLogin.tools.manage.model
{
    /// <summary>Một tab đang mở ở khu vực nội dung bên phải, ứng với một mục menu đã được chọn.</summary>
    public class ManageTabItem : ObservableObject
    {
        private bool _isActive;

        public ManageTabItem(NavItem navItem)
        {
            NavItem = navItem;
        }

        public NavItem NavItem { get; }
        public string Icon => NavItem.Icon;
        public string Label => NavItem.Label;
        public string ContentKey => NavItem.ContentKey;

        public bool IsActive
        {
            get => _isActive;
            set => SetProperty(ref _isActive, value);
        }
    }
}
