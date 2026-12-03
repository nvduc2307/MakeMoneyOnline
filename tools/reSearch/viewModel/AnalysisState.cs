using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.common;
using ManageLogin.tools.reSearch.model;
using ManageLogin.tools.reSearch.action;

namespace ManageLogin.tools.reSearch.viewModel
{
    /// <summary>Trạng thái phân tích title của một cột (mỗi cột có kết quả riêng ở hàng 2).</summary>
    public partial class AnalysisState : ObservableObject, IHasTitleUrl
    {
        private string _platform;
        private CancellationTokenSource? _cts;
        private (string Title, string? Keyword, string? ImageUrl)? _pending;   // đang chờ người dùng nhập API key

        public AiSettingsViewModel Settings { get; }

        public AnalysisState(string platform, AiSettingsViewModel settings)
        {
            _platform = platform;
            Settings = settings;
            Settings.Saved += async (_, _) =>
            {
                if (_pending is { } p && Settings.HasKey)
                {
                    _pending = null;
                    await AnalyzeAsync(p.Title, p.Keyword, TitleUrl, p.ImageUrl);
                }
            };
        }

        /// <summary>Tên nền tảng hiện ở header và đưa vào prompt; tool dùng chung một khung cho nhiều nền tảng thì đổi theo từng lần phân tích.</summary>
        public string PlatformName { get => _platform; set => SetProperty(ref _platform, value); }

        // Chuỗi hiển thị của AnalysisPanel (tool khác dùng chung panel sẽ tự đặt chuỗi riêng)
        public bool ShowEtsySearch => true;
        public string PanelTitle => "Phân tích title";
        public string InputHint => "Nhập title hoặc từ khóa để phân tích...";
        public string EmptyHint => "Bấm nút Analyze cạnh title một product, hoặc nhập title/từ khóa bất kỳ ở ô trên rồi bấm Phân tích.";

        [ObservableProperty, NotifyPropertyChangedFor(nameof(HasLink))] private string? _title;      // title đang phân tích
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(TitleUrlText), nameof(HasLink))]
        private Uri? _titleUrl;      // trang chi tiết của product đang phân tích

        /// <summary>Link để copy: link Amazon được rút gọn về dạng /dp/ASIN (link gốc kèm rất nhiều tham số theo dõi).</summary>
        public string? TitleUrlText
        {
            get
            {
                if (TitleUrl == null) return null;
                var m = System.Text.RegularExpressions.Regex.Match(TitleUrl.AbsolutePath, @"/dp/([A-Z0-9]{10})");
                return TitleUrl.Host.Contains("amazon.", StringComparison.OrdinalIgnoreCase) && m.Success
                    ? $"https://{TitleUrl.Host}/dp/{m.Groups[1].Value}"
                    : TitleUrl.AbsoluteUri;
            }
        }

        /// <summary>Link còn đúng với nội dung trong ô: có link và người dùng chưa sửa title khác đi (sửa hoặc tự gõ thì link không còn khớp).</summary>
        public bool HasLink => TitleUrl != null && InputText.Trim() == Title;

        [ObservableProperty] private string? _result;

        /// <summary>Kết quả đã tách dòng để hiển thị (tiêu đề mục in đậm, listing có nút copy).</summary>
        public System.Collections.ObjectModel.ObservableCollection<AnalysisLine> Lines { get; } = new();

        partial void OnResultChanged(string? value)
        {
            Lines.Clear();
            foreach (var line in AnalysisLine.Parse(value)) Lines.Add(line);
        }
        [ObservableProperty] private string? _error;
        [ObservableProperty] private bool _isLoading;
        [ObservableProperty] private bool _needsKey;      // chưa có API key: panel hiện nút mở Settings

        /// <summary>Nội dung trong ô nhập: title của product vừa bấm Analyze, hoặc chữ người dùng tự gõ.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasLink))]
        private string _inputText = "";

        private string? _lastKeyword;
        private string? _lastImageUrl;

        /// <summary>Phân tích nội dung trong ô nhập. Giữ nguyên nội dung của product thì dùng lại link/ảnh của nó; đã sửa hoặc tự gõ thì chỉ phân tích chữ.</summary>
        [RelayCommand]
        private Task AnalyzeInput()
        {
            var text = InputText.Trim();
            if (text.Length == 0) return Task.CompletedTask;
            var unchanged = text == Title;
            return AnalyzeAsync(text, unchanged ? _lastKeyword : null, unchanged ? TitleUrl : null, unchanged ? _lastImageUrl : null);
        }

        public async Task AnalyzeAsync(string title, string? keyword, Uri? url = null, string? imageUrl = null)
        {
            _cts?.Cancel();
            InputText = title;
            _lastKeyword = keyword;
            _lastImageUrl = imageUrl;
            Title = title;
            TitleUrl = url;
            Result = null;
            Error = null;

            if (!Settings.HasKey)
            {
                _pending = (title, keyword, imageUrl);
                NeedsKey = true;
                return;
            }

            NeedsKey = false;
            var cts = _cts = new CancellationTokenSource();
            IsLoading = true;
            try
            {
                // Tải ảnh của listing để AI xem cùng title; không tải được thì chỉ phân tích theo title.
                var image = await AiClient.DownloadImageAsync(imageUrl, cts.Token);
                var text = await AiClient.GenerateAsync(Settings.Provider, Settings.ApiKey, Settings.Model, BuildPrompt(title, keyword, image != null), image, cts.Token);
                if (!cts.IsCancellationRequested) Result = text;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!cts.IsCancellationRequested) Error = "Phân tích thất bại: " + ex.Message;
            }
            finally
            {
                if (!cts.IsCancellationRequested) IsLoading = false;
            }
        }

        private static string ImageNote(bool hasImage) => hasImage
            ? "Kèm theo là HÌNH ẢNH của chính listing này (mockup áo). Hãy quan sát kỹ hình và dùng nó cùng với title trong toàn bộ phân tích."
            : "Không có hình ảnh đi kèm; mục PHÂN TÍCH HÌNH ẢNH chỉ ghi một dòng \"Không có hình ảnh, chỉ phân tích theo title\".";

        private string BuildPrompt(string title, string? keyword, bool hasImage) =>
$@"Bạn là chuyên gia bán áo thun print-on-demand (Amazon Merch on Demand và Etsy), am hiểu luật bản quyền (copyright) và nhãn hiệu (trademark) của Mỹ.
Hãy phân tích title sản phẩm dưới đây.

Nền tảng: {_platform}
Từ khóa đang nghiên cứu: {keyword ?? "(không có)"}
Title: ""{title}""
{ImageNote(hasImage)}

Yêu cầu trình bày: viết tiếng Việt, văn bản thuần, TUYỆT ĐỐI không dùng markdown (không dấu * hay #). Mỗi mục có một dòng tiêu đề viết IN HOA, bên dưới là các gạch đầu dòng bắt đầu bằng ""- "". Ngắn gọn, thực dụng.

Nguyên tắc trung thực: bạn KHÔNG có truy cập internet. Chỉ nêu dẫn chứng và nguồn mà bạn thực sự biết (sự kiện, ngày lễ, phim, thương hiệu, chủ sở hữu); không bịa link, số liệu hay tên chủ sở hữu nhãn hiệu. Điều gì chưa chắc thì ghi rõ ""chưa chắc"" và nêu cách kiểm tra (ví dụ tra USPTO Trademark Search, Amazon search).

Các mục:
CHỦ ĐỀ VÀ NỘI DUNG HƯỚNG TỚI (chủ đề là gì, thông điệp, đối tượng mua, dịp mua)
PHÂN TÍCH HÌNH ẢNH (mô tả thiết kế in trên áo: chữ nào, hình gì, phong cách, màu áo và màu in; hình có khớp với title không, có gì trong hình mà title không nói hoặc ngược lại; điểm mạnh và yếu của thiết kế về độ dễ đọc, bố cục, tính thương mại; những chi tiết đáng học hỏi. Đây là listing của người khác, chỉ dùng để nghiên cứu, không khuyến khích sao chép thiết kế)
DẪN CHỨNG VÀ NGUỒN (vì sao chủ đề này có nhu cầu: sự kiện, ngày lễ, meme, phim, trào lưu; nguồn gốc của cụm từ; nguồn nào nên tra để xác minh)
KIỂM TRA BẢN QUYỀN VÀ NHÃN HIỆU (xét cả title lẫn những gì nhìn thấy trong hình: nhân vật, logo, họa tiết đặc trưng, chữ in trên áo, tên người; chỉ ra từng cụm từ, nhân vật, logo, slogan, tên người, tên sự kiện có thể thuộc bản quyền hoặc nhãn hiệu; ghi rõ cụm nào an toàn, cụm nào nghi ngờ, cụm nào chắc chắn vi phạm và lý do; lưu ý cả từ bị cấm trên Amazon Merch)
MỨC ĐỘ RỦI RO (chọn đúng một mức và viết y nguyên chữ IN HOA CÓ DẤU như sau: TỐT / BÌNH THƯỜNG / AN TOÀN / NGUY HIỂM, đặt ở dòng đầu tiên của mục, kèm 1-2 dòng giải thích. TỐT = nhu cầu rõ, không rủi ro pháp lý. BÌNH THƯỜNG = ít nhu cầu hoặc cạnh tranh cao nhưng không rủi ro. AN TOÀN = ít rủi ro nhưng cần lưu ý nhỏ. NGUY HIỂM = có nguy cơ bị gỡ listing, khóa tài khoản hoặc kiện)
HƯỚNG XỬ LÝ (nếu có vi phạm: bỏ cụm nào, thay bằng gì; kết luận rõ NÊN DÙNG / DÙNG SAU KHI SỬA / NÊN BỎ QUA từ khóa này và vì sao)
ĐỀ XUẤT LISTING ĐĂNG AMAZON MERCH (chỉ đề xuất nếu không phải NÊN BỎ QUA. Nội dung dưới tiêu đề mục này phải HOÀN TOÀN bằng tiếng Anh, không có chữ tiếng Việt nào, vì sẽ dán thẳng vào Merch để đăng. Tuân thủ giới hạn của Merch: Brand tối đa 50 ký tự; Title tối đa 60 ký tự; Bullet 1 và Bullet 2 mỗi cái TỐI ĐA 256 ký tự (tính cả dấu cách; hãy viết ngắn gọn, nhắm khoảng 200 ký tự để chắc chắn không vượt, tuyệt đối không quá 256); Description tối đa 2000 ký tự. Không nhồi từ khóa, không dùng từ bị cấm như ""best seller"", không nhắc thương hiệu hay tên người khác. KHÔNG ghi số ký tự hay chú thích trong ngoặc. Chỉ dùng đúng các dòng sau, mỗi dòng bắt đầu bằng nhãn tiếng Anh: ""Brand: "", ""Title: "", ""Bullet 1: "", ""Bullet 2: "", ""Description: "", ""Design idea: "")
GỢI Ý TITLE MỚI (2 phương án title tiếng Anh, mỗi phương án tối đa 60 ký tự)";
    }
}
