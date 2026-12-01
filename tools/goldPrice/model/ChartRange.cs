namespace ManageLogin.tools.goldPrice.model
{
    public enum ChartRange { Day, Week, Month, Year, All }

    /// <summary>Một nút chọn khung xem trên chart. Chọn khung chỉ đổi phần đang xem; người dùng vẫn kéo/phóng to ra ngoài khung được.</summary>
    public sealed record ChartRangeOption(ChartRange Range, string Label);

    public static class ChartRanges
    {
        public static readonly IReadOnlyList<ChartRangeOption> All = new[]
        {
            new ChartRangeOption(ChartRange.Day, "Ngày"),
            new ChartRangeOption(ChartRange.Week, "Tuần"),
            new ChartRangeOption(ChartRange.Month, "Tháng"),
            new ChartRangeOption(ChartRange.Year, "Năm"),
            new ChartRangeOption(ChartRange.All, "Tất cả"),
        };

        /// <summary>Độ dài khung xem, tính lùi từ điểm cuối; null nghĩa là toàn bộ dữ liệu.</summary>
        public static TimeSpan? Duration(ChartRange range) => range switch
        {
            ChartRange.Day => TimeSpan.FromDays(1),
            ChartRange.Week => TimeSpan.FromDays(7),
            ChartRange.Month => TimeSpan.FromDays(30),
            ChartRange.Year => TimeSpan.FromDays(365),
            _ => null,
        };
    }
}
