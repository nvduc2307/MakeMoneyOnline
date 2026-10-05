using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.gTrends.action;
using ManageLogin.tools.gTrends.model;
using ManageLogin.tools.reSearch.action;
using ManageLogin.tools.reSearch.viewModel;

namespace ManageLogin.tools.gTrends.viewModel
{
    /// <summary>
    /// Cột 2: hàng trên tìm trên YouTube theo từ khóa đang chọn ở cột 1, hàng dưới phân tích video được bấm
    /// (tóm tắt nội dung, đề xuất) bằng AI. Dùng chung cài đặt AI với ReSearch.
    /// </summary>
    public partial class YoutubePanelViewModel : ObservableObject
    {
        private readonly YoutubeClient _youtube = new();
        private CancellationTokenSource? _searchCts;
        private List<YoutubeVideo> _found = new();

        public YoutubePanelViewModel()
        {
            Analysis = new VideoAnalysisState(_youtube, Settings);
            _selectedChannelAge = ChannelAges[0];
        }

        public AiSettingsViewModel Settings { get; } = new();

        /// <summary>Hàng dưới: phân tích video (dùng chung giao diện AnalysisPanel với ReSearch).</summary>
        public VideoAnalysisState Analysis { get; }

        // ----- Hàng trên: tìm kiếm -----
        /// <summary>Kết quả tìm YouTube (cột 2, hàng trên), chia trang.</summary>
        public Pager<YoutubeVideo> Videos { get; } = new(5, 5, 10, 20);

        /// <summary>Lọc theo thời gian phát hành (ngày tạo) của kênh.</summary>
        public IReadOnlyList<TrendOption> ChannelAges { get; } = new TrendOption[]
        {
            new("all", "Mọi thời gian tạo kênh"), new("3m", "Kênh dưới 3 tháng"), new("6m", "Kênh dưới 6 tháng"),
            new("1y", "Kênh dưới 1 năm"), new("1y+", "Kênh trên 1 năm"),
        };

        [ObservableProperty] private TrendOption _selectedChannelAge;

        partial void OnSelectedChannelAgeChanged(TrendOption value) => ApplyVideoFilter();

        /// <summary>Kênh chưa đọc được ngày tạo thì không khớp bất kỳ mức lọc nào (trừ "mọi thời gian").</summary>
        private bool MatchesChannelAge(YoutubeVideo v)
        {
            if (SelectedChannelAge.Value == "all") return true;
            if (v.ChannelInfo?.Joined is not { } joined) return false;
            var today = DateTime.Today;
            return SelectedChannelAge.Value switch
            {
                "3m" => joined > today.AddMonths(-3),
                "6m" => joined > today.AddMonths(-6),
                "1y" => joined > today.AddYears(-1),
                "1y+" => joined <= today.AddYears(-1),
                _ => true,
            };
        }

        private void ApplyVideoFilter(bool keepPage = false)
        {
            var filtering = SelectedChannelAge.Value != "all";
            var shown = _found.Where(MatchesChannelAge).ToList();
            Videos.SetSource(shown, keepPage);
            if (_found.Count == 0) return;
            SearchStatus = !filtering ? $"{_found.Count} video"
                : shown.Count == 0 ? "Không có video nào khớp bộ lọc thời gian tạo kênh"
                : $"{shown.Count} / {_found.Count} video (lọc theo ngày tạo kênh)";
        }

        /// <summary>Từ khóa trong ô tìm kiếm: tự điền khi chọn xu hướng ở cột 1, hoặc người dùng tự gõ rồi Enter / bấm Tìm.</summary>
        [ObservableProperty] private string _keyword = "";

        /// <summary>Mã quốc gia dùng cho tìm kiếm (theo ô Địa điểm ở cột 1).</summary>
        public string Geo { get; set; } = "US";

        [RelayCommand]
        private Task SearchKeyword()
        {
            var text = Keyword.Trim();
            return text.Length == 0 ? Task.CompletedTask : SearchAsync(text, Geo);
        }
        [ObservableProperty] private string _searchStatus = "Chọn một xu hướng ở cột bên trái để tìm trên YouTube";
        [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSearchError))] private string? _searchError;
        [ObservableProperty] private bool _isSearching;
        [ObservableProperty] private YoutubeVideo? _selectedVideo;

        public bool HasSearchError => !string.IsNullOrEmpty(SearchError);

        public async Task SearchAsync(string keyword, string geo)
        {
            _searchCts?.Cancel();
            var cts = _searchCts = new CancellationTokenSource();

            Keyword = keyword;
            SearchError = null;
            IsSearching = true;
            SearchStatus = "Đang tìm trên YouTube...";
            _found = new();
            Videos.SetSource(Array.Empty<YoutubeVideo>());
            try
            {
                var found = await _youtube.SearchAsync(keyword, geo, cts.Token);
                if (cts.IsCancellationRequested) return;
                _found = found;
                if (found.Count == 0) { Videos.SetSource(found); SearchStatus = "Không có kết quả"; }
                else ApplyVideoFilter();
                _ = LoadChannelsAsync(found, cts.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (cts.IsCancellationRequested) return;
                SearchError = "Không tìm được trên YouTube: " + ex.Message;
                SearchStatus = "Lỗi";
            }
            finally
            {
                if (!cts.IsCancellationRequested) IsSearching = false;
            }
        }

        // ----- Thông tin kênh và đánh giá độ an toàn -----
        [ObservableProperty] private bool _isEvaluatingChannels;

        /// <summary>Đọc thông tin từng kênh (ngày tham gia, số người đăng ký...) rồi đánh giá nhanh theo số liệu.</summary>
        private async Task LoadChannelsAsync(List<YoutubeVideo> videos, CancellationToken ct)
        {
            using var gate = new SemaphoreSlim(4);
            var tasks = videos.GroupBy(v => v.ChannelId).Select(async group =>
            {
                try
                {
                    if (group.Key.Length == 0) throw new InvalidOperationException("không có mã kênh");
                    await gate.WaitAsync(ct);
                    try
                    {
                        var info = await _youtube.GetChannelInfoAsync(group.Key, ct);
                        foreach (var v in group)
                        {
                            v.SetChannelInfo(info);
                            if (v.SafetyFromAi) continue;
                            var (level, reason) = ChannelSafety.Evaluate(info, v.IsVerified);
                            v.SetSafety(level, reason, fromAi: false);
                        }
                        // Có ngày tạo kênh rồi thì lọc lại (giữ nguyên trang đang xem).
                        if (!ct.IsCancellationRequested && SelectedChannelAge.Value != "all") ApplyVideoFilter(keepPage: true);
                    }
                    finally { gate.Release(); }
                }
                catch (OperationCanceledException) { }
                catch (Exception)
                {
                    foreach (var v in group)
                    {
                        v.ChannelInfoText = "Không đọc được thông tin kênh";
                        v.SetSafety(ChannelSafetyLevel.Unknown, "Không đọc được thông tin kênh nên chưa đánh giá được.", fromAi: false);
                    }
                }
            });
            await Task.WhenAll(tasks);
        }

        /// <summary>Nhờ AI đánh giá độ an toàn của các kênh trong trang kết quả đang hiển thị (một lần gọi cho cả trang).</summary>
        [RelayCommand]
        private async Task EvaluateChannels()
        {
            if (IsEvaluatingChannels) return;
            var videos = Videos.Items.Where(v => v.ChannelInfo != null).GroupBy(v => v.ChannelId).Select(g => g.ToList()).ToList();
            if (videos.Count == 0)
            {
                SearchStatus = "Chưa có thông tin kênh để đánh giá";
                return;
            }
            if (!Settings.HasKey)
            {
                SearchStatus = "Chưa có API key AI: bấm nút ⚙ ở khung phân tích để nhập";
                return;
            }

            IsEvaluatingChannels = true;
            var previous = SearchStatus;
            SearchStatus = "AI đang đánh giá các kênh...";
            try
            {
                var prompt = BuildChannelPrompt(videos);
                var text = await AiClient.GenerateAsync(Settings.Provider, Settings.ApiKey, Settings.Model, prompt);
                var applied = 0;
                foreach (Match m in Regex.Matches(text, @"^\s*(\d+)\s*\|\s*([^|]+?)\s*\|\s*(.+?)\s*$", RegexOptions.Multiline))
                {
                    var index = int.Parse(m.Groups[1].Value) - 1;
                    if (index < 0 || index >= videos.Count) continue;
                    var level = ParseLevel(m.Groups[2].Value);
                    foreach (var v in videos[index]) v.SetSafety(level, "AI: " + m.Groups[3].Value.Trim(), fromAi: true);
                    applied++;
                }
                SearchStatus = applied == 0 ? "AI không trả về đánh giá đọc được" : $"AI đã đánh giá {applied} kênh";
            }
            catch (Exception ex)
            {
                SearchStatus = previous;
                SearchError = "Đánh giá kênh thất bại: " + ex.Message;
            }
            finally
            {
                IsEvaluatingChannels = false;
            }
        }

        private static ChannelSafetyLevel ParseLevel(string text)
        {
            var t = text.ToUpperInvariant();
            if (t.Contains("NGUY")) return ChannelSafetyLevel.Danger;
            if (t.Contains("AN TO") || t.Contains("TỐT")) return ChannelSafetyLevel.Safe;
            return ChannelSafetyLevel.Normal;
        }

        private string BuildChannelPrompt(List<List<YoutubeVideo>> channels)
        {
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < channels.Count; i++)
            {
                var v = channels[i][0];
                var c = v.ChannelInfo!;
                sb.AppendLine($"{i + 1}. Kênh: {v.Channel}; đã xác minh: {(v.IsVerified ? "có" : "không")}; tham gia: {(c.JoinedText.Length > 0 ? c.JoinedText + " (" + c.AgeText + ")" : "không rõ")}; " +
                              $"người đăng ký: {(c.SubscribersText.Length > 0 ? c.SubscribersText : "không rõ")}; số video: {c.VideoCount}; tổng lượt xem: {c.TotalViews:N0}; quốc gia: {(c.Country.Length > 0 ? c.Country : "không rõ")}; " +
                              $"video đang xem: \"{v.Title}\"");
            }

            return $@"Bạn đánh giá độ an toàn của các kênh YouTube để quyết định có nên tham khảo video của kênh đó làm nguồn nghiên cứu xu hướng hay không.
Từ khóa xu hướng đang tìm: {Keyword}

Tiêu chí: kênh chính thống, uy tín, ổn định lâu năm thì an toàn. Cảnh giác với: kênh mới tạo, ít người đăng ký nhưng đăng rất nhiều video (content farm, spam), tiêu đề giật gân hoặc tin giả, kênh đăng lại video của người khác (re-up), kênh có dấu hiệu lừa đảo hoặc nội dung nhạy cảm. Kênh của hãng truyền thông lớn hay thương hiệu thì uy tín nhưng thường kiểm soát bản quyền rất chặt (ghi trong lý do nếu có).
Chỉ dựa trên dữ liệu bên dưới và hiểu biết chung chắc chắn của bạn; bạn KHÔNG có truy cập internet. Điều gì không chắc thì chọn BÌNH THƯỜNG, không bịa thông tin về kênh.

Danh sách kênh:
{sb}
Trả lời mỗi kênh đúng một dòng theo định dạng: số thứ tự|MỨC|lý do ngắn bằng tiếng Việt (tối đa 20 từ)
MỨC chỉ được là một trong: AN TOÀN, BÌNH THƯỜNG, NGUY HIỂM. Không thêm bất kỳ chữ nào khác ngoài các dòng đó.";
        }

        /// <summary>Nút phân tích cạnh một video ở hàng trên.</summary>
        [RelayCommand]
        private Task Analyze(YoutubeVideo? video)
        {
            if (video == null) return Task.CompletedTask;
            SelectedVideo = video;
            return Analysis.AnalyzeVideoAsync(video, Keyword);
        }

        public void Shutdown()
        {
            _searchCts?.Cancel();
            Analysis.Shutdown();
        }
    }
}
