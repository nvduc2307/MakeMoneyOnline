using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.common;
using ManageLogin.tools.gTrends.action;
using ManageLogin.tools.gTrends.model;
using ManageLogin.tools.reSearch.action;
using ManageLogin.tools.reSearch.viewModel;

namespace ManageLogin.tools.gTrends.viewModel
{
    /// <summary>
    /// Trạng thái phân tích video YouTube ở hàng dưới của cột 2. Có cùng các thuộc tính với AnalysisState của ReSearch
    /// nên dùng chung được AnalysisPanel (giao diện giống hệt).
    /// </summary>
    public partial class VideoAnalysisState : ObservableObject, IHasTitleUrl
    {
        private static readonly Regex VideoIdInText =
            new(@"(?:v=|youtu\.be/|shorts/|embed/|live/)([\w-]{11})|^([\w-]{11})$", RegexOptions.Compiled);

        private readonly YoutubeClient _youtube;
        private CancellationTokenSource? _cts;
        private YoutubeVideo? _current;
        private YoutubeVideo? _pending;   // đang chờ người dùng nhập API key

        public VideoAnalysisState(YoutubeClient youtube, AiSettingsViewModel settings)
        {
            _youtube = youtube;
            Settings = settings;
            Settings.Saved += async (_, _) =>
            {
                if (_pending is { } video && Settings.HasKey)
                {
                    _pending = null;
                    await AnalyzeVideoAsync(video);
                }
            };
        }

        public AiSettingsViewModel Settings { get; }

        /// <summary>Từ khóa xu hướng đang chọn ở cột 1 (đưa vào prompt làm ngữ cảnh).</summary>
        public string Keyword { get; set; } = "";

        // Các chuỗi hiển thị của AnalysisPanel
        public string PlatformName => "YouTube";
        public bool ShowEtsySearch => false;
        public string PanelTitle => "Phân tích video";
        public string InputHint => "Dán link video YouTube để phân tích...";
        public string EmptyHint => "Bấm nút phân tích cạnh một video ở trên, hoặc dán link video YouTube vào ô trên rồi bấm Phân tích.";

        [ObservableProperty, NotifyPropertyChangedFor(nameof(HasLink))] private string? _title;
        [ObservableProperty, NotifyPropertyChangedFor(nameof(TitleUrlText), nameof(HasLink))] private Uri? _titleUrl;
        public string? TitleUrlText => TitleUrl?.AbsoluteUri;
        public bool HasLink => TitleUrl != null && InputText.Trim() == Title;

        [ObservableProperty] private string? _result;
        [ObservableProperty] private string? _error;
        [ObservableProperty] private bool _isLoading;
        [ObservableProperty] private bool _needsKey;

        [ObservableProperty, NotifyPropertyChangedFor(nameof(HasLink))] private string _inputText = "";

        public ObservableCollection<AnalysisLine> Lines { get; } = new();

        partial void OnResultChanged(string? value)
        {
            Lines.Clear();
            foreach (var line in AnalysisLine.Parse(value)) Lines.Add(line);
        }

        /// <summary>Phân tích nội dung trong ô: link/mã video YouTube, hoặc video đang phân tích nếu chưa sửa gì.</summary>
        [RelayCommand]
        private Task AnalyzeInput()
        {
            var text = InputText.Trim();
            if (text.Length == 0) return Task.CompletedTask;
            if (_current != null && text == Title) return AnalyzeVideoAsync(_current);

            var match = VideoIdInText.Match(text);
            var id = match.Success ? (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value) : "";
            if (id.Length == 0)
            {
                Error = "Hãy dán link hoặc mã video YouTube (ví dụ https://www.youtube.com/watch?v=...).";
                return Task.CompletedTask;
            }

            return AnalyzeVideoAsync(new YoutubeVideo { Id = id, Title = text, ThumbnailUrl = $"https://i.ytimg.com/vi/{id}/mqdefault.jpg" });
        }

        public async Task AnalyzeVideoAsync(YoutubeVideo video, string? keyword = null)
        {
            _cts?.Cancel();
            if (keyword != null) Keyword = keyword;
            _current = video;
            InputText = video.Title;
            Title = video.Title;
            TitleUrl = video.Url;
            Result = null;
            Error = null;

            if (!Settings.HasKey)
            {
                _pending = video;
                NeedsKey = true;
                return;
            }

            NeedsKey = false;
            var cts = _cts = new CancellationTokenSource();
            IsLoading = true;
            try
            {
                var details = await _youtube.GetDetailsAsync(video.Id, cts.Token);
                if (details.Title.Length > 0 && video.Title == InputText && video.Title != details.Title)
                {
                    // Video nhập bằng link: lấy tiêu đề thật để hiển thị.
                    InputText = Title = details.Title;
                }
                var image = await AiClient.DownloadImageAsync(video.ThumbnailUrl, cts.Token);
                var text = await AiClient.GenerateAsync(Settings.Provider, Settings.ApiKey, Settings.Model,
                    BuildPrompt(video, details, image != null), image, cts.Token);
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

        public void Shutdown() => _cts?.Cancel();

        private string BuildPrompt(YoutubeVideo video, YoutubeVideoDetails d, bool hasImage)
        {
            var description = d.Description.Length > 3000 ? d.Description[..3000] + "..." : d.Description;
            var views = video.Views.Length > 0 ? $"Lượt xem: {video.Views}; đăng: {video.Published}\n" : "";
            return $@"Bạn là chuyên gia bán áo thun print-on-demand, am hiểu luật bản quyền (copyright) và nhãn hiệu (trademark) của Mỹ.
Hãy phân tích một video YouTube xuất hiện khi tìm theo xu hướng Google Trends, để tóm tắt nội dung video và đề xuất hướng khai thác.

Từ khóa xu hướng: {(Keyword.Length > 0 ? Keyword : "(không có)")}
Tiêu đề video: ""{d.Title}""
Kênh: {d.Author}
Thời lượng: {d.Duration}
{views}Từ khóa (tag) của video: {(d.Keywords.Count > 0 ? string.Join(", ", d.Keywords.Take(25)) : "(không có)")}
Mô tả video:
{(description.Length > 0 ? description : "(không có mô tả)")}
{(hasImage ? "Kèm theo là ảnh thumbnail của video." : "Không có ảnh thumbnail.")}

Yêu cầu trình bày: viết tiếng Việt, văn bản thuần, TUYỆT ĐỐI không dùng markdown (không dấu * hay #). Mỗi mục có một dòng tiêu đề viết IN HOA, bên dưới là các gạch đầu dòng bắt đầu bằng ""- "". Ngắn gọn, thực dụng.

Nguyên tắc trung thực: bạn KHÔNG xem được video, không có phụ đề và không có truy cập internet; chỉ có tiêu đề, mô tả, tag và thumbnail ở trên. Chỉ tóm tắt những gì suy ra được từ các dữ liệu đó, điều gì chưa chắc thì ghi rõ ""chưa chắc"" và nêu cách kiểm tra (ví dụ tra USPTO Trademark Search, Amazon search). Không bịa chi tiết, số liệu, lời thoại, link hay tên chủ sở hữu nhãn hiệu.

Các mục:
TÓM TẮT VIDEO (video nói về điều gì, diễn biến chính, nhân vật hoặc sự kiện liên quan)
VÌ SAO ĐANG THỊNH HÀNH (liên hệ giữa video và từ khóa xu hướng; sự kiện, ngày lễ, meme, trào lưu đứng sau; nguồn nên tra để xác minh)
ĐỐI TƯỢNG VÀ CẢM XÚC (ai quan tâm, cảm xúc chủ đạo, thông điệp, dịp mua)
KIỂM TRA BẢN QUYỀN VÀ NHÃN HIỆU (chỉ ra từng cụm từ, nhân vật, logo, slogan, tên người, tên sự kiện trong tiêu đề, mô tả, thumbnail có thể thuộc bản quyền hoặc nhãn hiệu; ghi rõ cụm nào an toàn, cụm nào nghi ngờ, cụm nào chắc chắn vi phạm và lý do; lưu ý cả từ bị cấm trên Amazon)
MỨC ĐỘ RỦI RO (chọn đúng một mức và viết y nguyên chữ IN HOA CÓ DẤU như sau: TỐT / BÌNH THƯỜNG / AN TOÀN / NGUY HIỂM, đặt ở dòng đầu tiên của mục, kèm 1-2 dòng giải thích. TỐT = nhu cầu rõ, không rủi ro pháp lý. BÌNH THƯỜNG = ít nhu cầu hoặc cạnh tranh cao nhưng không rủi ro. AN TOÀN = ít rủi ro nhưng cần lưu ý nhỏ. NGUY HIỂM = có nguy cơ bị gỡ listing, khóa tài khoản hoặc kiện)
HƯỚNG XỬ LÝ (nếu có vi phạm: bỏ cụm nào, thay bằng gì; kết luận rõ NÊN DÙNG / DÙNG SAU KHI SỬA / NÊN BỎ QUA chủ đề này để bán áo và vì sao)
ĐỀ XUẤT LISTING (chỉ đề xuất nếu không phải NÊN BỎ QUA. Nội dung dưới tiêu đề mục này phải HOÀN TOÀN bằng tiếng Anh, không có chữ tiếng Việt nào, vì sẽ dán thẳng để đăng listing. Tuân thủ giới hạn ký tự: Brand tối đa 50 ký tự; Title tối đa 60 ký tự; Bullet 1 và Bullet 2 mỗi cái TỐI ĐA 256 ký tự (tính cả dấu cách; hãy viết ngắn gọn, nhắm khoảng 200 ký tự để chắc chắn không vượt, tuyệt đối không quá 256); Description tối đa 2000 ký tự. Không nhồi từ khóa, không dùng từ bị cấm như ""best seller"", không nhắc thương hiệu hay tên người khác. KHÔNG ghi số ký tự hay chú thích trong ngoặc. Chỉ dùng đúng các dòng sau, mỗi dòng bắt đầu bằng nhãn tiếng Anh: ""Brand: "", ""Title: "", ""Bullet 1: "", ""Bullet 2: "", ""Description: "", ""Design idea: "")";
        }
    }
}
