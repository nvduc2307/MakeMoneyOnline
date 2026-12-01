using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ManageLogin.tools.reSearch.model
{
    /// <summary>Một listing áo thuộc trend, lấy từ /api/trends/feed/{id}/products.</summary>
    public partial class ProductItem : ObservableObject
    {
        [JsonPropertyName("asin")] public string Asin { get; set; } = "";
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("image_url")] public string? ImageUrl { get; set; }
        [JsonPropertyName("product_url")] public string? ProductLink { get; set; }

        public int Index { get; set; }

        // Giá trị số lấy cùng lúc với thông tin ở trang sản phẩm Amazon (xem AmazonDetail.ApplyTo), dùng để sắp xếp.
        /// <summary>Số ngày kể từ Date First Available; null khi chưa biết.</summary>
        public int? ListedDays { get; set; }
        /// <summary>Best Sellers Rank (số nhỏ = bán chạy hơn); null khi chưa biết.</summary>
        public long? Bsr { get; set; }
        /// <summary>Số đánh giá (ratings) của sản phẩm; null khi chưa biết.</summary>
        public int? Ratings { get; set; }
        /// <summary>Ước tính số đơn 30 ngày; null khi chưa đủ dữ liệu.</summary>
        public double? Est30 { get => _est30; set { _est30 = value; OnPropertyChanged(nameof(IsHighSales)); } }
        private double? _est30;
        /// <summary>Bán được nhiều (mức Cao: từ 60 đơn/30 ngày) → Find Product tô nền xanh.</summary>
        public bool IsHighSales => LevelRank == 2;
        /// <summary>Mức độ theo ước tính bán 30 ngày: 0 Thấp, 1 Trung bình, 2 Cao; null khi chưa biết (ngưỡng như dòng ước tính).</summary>
        public int? LevelRank => Est30 == null ? null : Est30 < 10 ? 0 : Est30 < 60 ? 1 : 2;

        public const string BrandWaiting = "Đang chờ lấy brand...";

        /// <summary>Brand lấy từ trang Amazon (API MerchTrends không có brand); tải nền sau khi hiện danh sách.</summary>
        [ObservableProperty]
        [property: JsonIgnore] private string _brand = BrandWaiting;

        // Thông tin lấy cùng lúc với brand từ trang sản phẩm Amazon (xem AmazonDetail.ApplyTo).
        [ObservableProperty] private string _priceText = "";
        [ObservableProperty] private string _detailLine = "";
        /// <summary>Dòng hạng bán chạy (BSR), hiện nổi bật phía trên dòng nhu cầu.</summary>
        [ObservableProperty] private string _rankLine = "";
        [ObservableProperty] private string _estimateLine = "";
        [ObservableProperty] private Brush _estimateBrush = Brushes.Gray;

        /// <summary>Đã lấy được brand hoặc đang lấy (tránh gọi trùng).</summary>
        public bool BrandLoaded { get; set; }

        /// <summary>Đã có brand thật (không phải chữ chờ/lỗi); bật nút phân tích brand.</summary>
        [ObservableProperty] private bool _hasBrand;
        public bool BrandLoading { get; set; }

        /// <summary>Link Amazon của áo; thiếu thì dùng dạng ngắn /dp/ASIN.</summary>
        public Uri ProductUrl =>
            Uri.TryCreate(ProductLink, UriKind.Absolute, out var u) ? u : new Uri($"https://www.amazon.com/dp/{Asin}");

        /// <summary>Link gọn để copy: /dp/ASIN (link gốc kèm rất nhiều tham số theo dõi).</summary>
        public string LinkText => $"https://www.amazon.com/dp/{Asin}";

        /// <summary>Ảnh thu nhỏ, tải bất đồng bộ.</summary>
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

    public class ProductsResponse
    {
        [JsonPropertyName("products")] public List<ProductItem> Products { get; set; } = new();
        [JsonPropertyName("next_cursor")] public string? NextCursor { get; set; }
    }
}
