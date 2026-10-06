namespace ManageLogin.tools.common
{
    /// <summary>Cửa sổ có thể mở hộp thoại cài đặt AI; AnalysisPanel gọi qua giao diện này để dùng được ở nhiều tool.</summary>
    public interface IAiSettingsHost
    {
        void OpenSettings();
    }

    /// <summary>Cửa sổ có ô tìm Etsy: AnalysisPanel dùng để tìm một title gợi ý trên Etsy.</summary>
    public interface ISearchEtsyHost
    {
        System.Windows.Input.ICommand SearchEtsyByTitleCommand { get; }
    }

    /// <summary>Trạng thái phân tích có link của mục đang phân tích (để nút "Mở trang chi tiết" dùng chung).</summary>
    public interface IHasTitleUrl
    {
        Uri? TitleUrl { get; }
    }
}
