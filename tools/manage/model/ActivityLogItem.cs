namespace ManageLogin.tools.manage.model
{
    /// <summary>Loại hành động của một dòng nhật ký hoạt động.</summary>
    public enum ActivityAction
    {
        Created,
        Updated
    }

    /// <summary>Một dòng dữ liệu trong bảng "Nhật ký hoạt động".</summary>
    public class ActivityLogItem
    {
        public string Ip { get; set; } = string.Empty;
        public ActivityAction Action { get; set; }
        public string ActionLabel => Action == ActivityAction.Created ? "Tạo mới" : "Cập nhật";
        public string Event { get; set; } = string.Empty;
        public string PerformedBy { get; set; } = "--";
        public string Timestamp { get; set; } = string.Empty;
    }
}
