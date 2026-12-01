namespace ManageLogin.tools.goldPrice.model
{
    /// <summary>
    /// Một điểm trên chart. Vàng trong nước: giá mua/bán VND/lượng.
    /// Vàng thế giới chỉ có một giá (USD/oz), để ở <see cref="Sell"/>, còn <see cref="Buy"/> là null.
    /// </summary>
    public readonly record struct GoldPricePoint(DateTimeOffset Time, double? Buy, double? Sell);
}
