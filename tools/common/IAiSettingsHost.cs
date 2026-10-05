namespace ManageLogin.tools.common
{
    /// <summary>Cửa sổ có thể mở hộp thoại cài đặt AI; AnalysisPanel gọi qua giao diện này để dùng được ở nhiều tool.</summary>
    public interface IAiSettingsHost
    {
        void OpenSettings();
    }

    /// <summary>Trạng thái phân tích có link của mục đang phân tích (để nút "Mở trang chi tiết" dùng chung).</summary>
    public interface IHasTitleUrl
    {
        Uri? TitleUrl { get; }
    }
}
