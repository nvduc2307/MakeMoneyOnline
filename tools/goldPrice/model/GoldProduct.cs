namespace ManageLogin.tools.goldPrice.model
{
    public enum GoldMarket { World, Domestic }

    /// <summary>
    /// Một loại vàng xem được giá và chart. <see cref="Id"/> ổn định giữa các lần chạy vì dùng làm tên file lịch sử
    /// (ví dụ "pnj:SJC", "btmc:vang-mieng-sjc-vang-sjc", "world:xau").
    /// </summary>
    public sealed record GoldProduct(string Id, string Name, string Brand, GoldMarket Market)
    {
        public static readonly GoldProduct World = new("world:xau", "Vàng thế giới (XAU/USD)", "Thế giới", GoldMarket.World);

        public bool IsWorld => Market == GoldMarket.World;
    }
}
