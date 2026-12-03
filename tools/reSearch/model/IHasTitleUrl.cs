namespace ManageLogin.tools.reSearch.model
{
    /// <summary>Trạng thái phân tích có link của mục đang phân tích (để nút "Mở trang chi tiết" dùng chung).</summary>
    public interface IHasTitleUrl
    {
        Uri? TitleUrl { get; }
    }
}
