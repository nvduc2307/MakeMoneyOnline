namespace ManageLogin.tools.goldPrice.model
{
    /// <summary>Giá hiện tại của một loại vàng trong nước, đã quy về VND/lượng.</summary>
    public sealed record GoldQuote(GoldProduct Product, double Buy, double Sell, DateTimeOffset UpdatedAt);
}
