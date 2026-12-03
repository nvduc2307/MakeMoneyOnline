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

}
