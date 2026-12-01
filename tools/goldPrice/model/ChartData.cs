namespace ManageLogin.tools.goldPrice.model
{
    /// <summary>Dữ liệu một lần vẽ chart.</summary>
    /// <param name="Points">Các điểm theo thứ tự thời gian.</param>
    /// <param name="IsStep">true với giá trong nước: giá giữ nguyên tới lần đổi sau nên vẽ dạng bậc thang.</param>
    /// <param name="SourceNote">Dòng ghi nguồn dưới chart.</param>
    /// <param name="RecordedCount">Số mức giá app đã tự lưu (chỉ có nghĩa với vàng trong nước).</param>
    /// <param name="LastIsCarriedForward">
    /// true khi điểm cuối không phải giá thật mà là giá gần nhất kéo tới hiện tại (thị trường thế giới đang nghỉ hoặc nguồn chưa có giá mới);
    /// chart vẽ đoạn này bằng nét đứt.
    /// </param>
    public sealed record ChartData(
        IReadOnlyList<GoldPricePoint> Points,
        bool IsStep,
        string SourceNote,
        int RecordedCount = 0,
        bool LastIsCarriedForward = false)
    {
        public static readonly ChartData Empty = new(Array.Empty<GoldPricePoint>(), false, string.Empty);
    }
}
