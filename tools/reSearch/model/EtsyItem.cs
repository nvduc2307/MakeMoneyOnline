using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ManageLogin.tools.reSearch.model
{
    /// <summary>Một listing trong trang kết quả tìm kiếm Etsy.</summary>
    public partial class EtsyItem : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string? ImageUrl { get; set; }
        public string Shop { get; set; } = "";
        public string Price { get; set; } = "";
        public bool IsAd { get; set; }
        public int Index { get; set; }

        /// <summary>Link gọn của listing (bỏ tham số theo dõi).</summary>
        public Uri Url => new($"https://www.etsy.com/listing/{Id}");

        // Thông tin bán hàng lấy nền từ trang listing (xem EtsyDetailLoader), cập nhật dần sau khi danh sách hiện ra.
        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private string _detailLine = "Đang lấy thông tin bán hàng...";
        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private string _estimateLine = "";

        /// <summary>Giải thích cách ước tính số bán 30 ngày của riêng listing này (hiện ở tooltip).</summary>
        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private string _estimateTip = "Etsy không công khai doanh số từng listing; số bán 30 ngày chỉ là ước tính để so sánh tương đối.";
        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private Brush _estimateBrush = Brushes.Gray;

        /// <summary>Số ngày kể từ khi listing được đăng; null khi chưa lấy được (đang tải hoặc không đọc được).</summary>
        public int? ListedDays { get; set; }

        /// <summary>Ước tính số đơn 30 ngày (xem EtsyDetailLoader); null khi chưa đủ dữ liệu.</summary>
        public double? Est30 { get => _est30; set { _est30 = value; OnPropertyChanged(nameof(IsHighSales)); } }
        private double? _est30;
        /// <summary>Bán được nhiều (mức Cao: từ 30 đơn/30 ngày) → Find Product tô nền xanh.</summary>
        public bool IsHighSales => LevelRank == 2;

        /// <summary>Số review của listing (xem EtsyDetailLoader); null khi chưa biết.</summary>
        public int? Reviews { get; set; }

        /// <summary>Mức độ theo ước tính bán 30 ngày: 0 Thấp, 1 Trung bình, 2 Cao; null khi chưa biết (ngưỡng như dòng ước tính).</summary>
        public int? LevelRank => Est30 == null ? null : Est30 < 5 ? 0 : Est30 < 30 ? 1 : 2;

        /// <summary>Link gọn để copy.</summary>
        public string LinkText => Url.AbsoluteUri;

        public string ShopText => string.IsNullOrEmpty(Shop) ? "" : "Shop: " + Shop;
        public string PriceText => IsAd ? CurrencyConverter.ToUsd(Price) + " · Ad" : CurrencyConverter.ToUsd(Price);

        /// <summary>Tính lại giá hiển thị sau khi tỷ giá tải xong (danh sách có thể hiện trước khi có tỷ giá).</summary>
        public void RefreshPrice() => OnPropertyChanged(nameof(PriceText));

        public ImageSource? Image
        {
            get
            {
                if (!Uri.TryCreate(ImageUrl, UriKind.Absolute, out var uri)) return null;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = uri;
                bmp.DecodePixelWidth = 144;
                bmp.EndInit();
                return bmp;
            }
        }
    }
}
