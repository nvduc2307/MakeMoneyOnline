using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ManageLogin.tools.goldPrice.model;

namespace ManageLogin.tools.goldPrice.viewModel
{
    /// <summary>Một dòng trong bảng giá trong nước. Cập nhật tại chỗ mỗi lần làm mới để bảng không mất dòng đang chọn.</summary>
    public partial class GoldQuoteRow : ObservableObject
    {
        private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

        public GoldQuoteRow(GoldQuote quote, double? previousDaySell)
        {
            Product = quote.Product;
            Update(quote, previousDaySell);
        }

        public GoldProduct Product { get; }
        public string Name => Product.Name;
        public string Brand => Product.Brand;

        public GoldQuote Quote { get; private set; } = null!;

        [ObservableProperty]
        private string _buyText = string.Empty;

        [ObservableProperty]
        private string _sellText = string.Empty;

        /// <summary>Giá bán thay đổi so với mức cuối cùng trước hôm nay, dạng "+0,20" (triệu đồng); trống khi chưa có dữ liệu hôm trước.</summary>
        [ObservableProperty]
        private string _changeText = string.Empty;

        /// <summary>true tăng, false giảm, null không đổi hoặc chưa biết.</summary>
        [ObservableProperty]
        private bool? _isUp;

        public void Update(GoldQuote quote, double? previousDaySell)
        {
            Quote = quote;
            BuyText = FormatMillions(quote.Buy);
            SellText = FormatMillions(quote.Sell);

            var change = previousDaySell is > 0 ? quote.Sell - previousDaySell.Value : (double?)null;
            ChangeText = change switch
            {
                null => string.Empty,
                0 => "0",
                > 0 => "+" + FormatMillions(change.Value),
                _ => "−" + FormatMillions(-change.Value),
            };
            IsUp = change switch { > 0 => true, < 0 => false, _ => null };
        }

        /// <summary>137500000 → "137,50" (triệu đồng). Giá vàng trong nước chẵn tới chục nghìn nên 2 chữ số lẻ là đủ.</summary>
        public static string FormatMillions(double vnd) => (vnd / 1_000_000).ToString("N2", Vi);
    }
}
