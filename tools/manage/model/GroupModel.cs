using CommunityToolkit.Mvvm.ComponentModel;

namespace ManageLogin.tools.manage.model
{
    /// <summary>Một dòng dữ liệu trong bảng "Quản lý nhóm".</summary>
    public class GroupItem : ObservableObject
    {
        private bool _isSelected;
        private string _name = string.Empty;
        private int _profileCount;

        public int Id { get; set; }

        /// <summary>SetProperty (thay vì auto-property) để bảng tự cập nhật ngay sau khi đổi tên nhóm.</summary>
        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value);
        }

        /// <summary>Số profile hiện đang thuộc nhóm này, tính lại mỗi khi danh sách profile thay đổi.</summary>
        public int ProfileCount
        {
            get => _profileCount;
            set => SetProperty(ref _profileCount, value);
        }

        public string CreatedAt { get; set; } = string.Empty;

        /// <summary>Thời điểm tạo, hiển thị dạng tương đối (vd. "3 ngày trước").</summary>
        public string CreatedAtDisplay { get; set; } = string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }
    }
}
