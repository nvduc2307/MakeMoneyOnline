using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.reSearch.action;
using ManageLogin.tools.reSearch.viewModel;
using ManageLogin.tools.tikTok.action;
using ManageLogin.tools.tikTok.model;

namespace ManageLogin.tools.tikTok.viewModel
{
    /// <summary>Một lựa chọn khoảng thời gian của Creative Center (7, 30 hoặc 120 ngày).</summary>
    public sealed record PeriodOption(string Label, int Days);

    /// <summary>
    /// Trạng thái cửa sổ TikTok Keyword. Việc mở trình duyệt và đọc dữ liệu thuộc về TikTokView (vì cần WebView2),
    /// nên ViewModel phát sự kiện yêu cầu rồi nhận lại kết quả qua <see cref="ApplyRows"/> và <see cref="ShowError"/>.
    /// </summary>
    public partial class TikTokViewModel : ObservableObject
    {
        private CancellationTokenSource? _aiCts;

        public TikTokViewModel(AiSettingsViewModel aiSettings)
        {
            AiSettings = aiSettings;
            Proxy = TikTokSettingsStore.LoadProxy();

            Periods = new ObservableCollection<PeriodOption>
            {
                new("7 ngày", 7),
                new("30 ngày", 30),
                new("120 ngày", 120),
            };
            _selectedPeriod = Periods[0];

            Rows = new ObservableCollection<TikTokKeywordRow>();
            Industries = new ObservableCollection<IndustryStat>();
            Themes = new ObservableCollection<ThemeStat>();

            FetchCommand = new RelayCommand(() => FetchRequested?.Invoke(this, EventArgs.Empty), () => !IsLoading);
            OpenBrowserCommand = new RelayCommand(() => OpenBrowserRequested?.Invoke(this, EventArgs.Empty));
            ProxyCommand = new RelayCommand(() => ProxyRequested?.Invoke(this, EventArgs.Empty), () => !IsLoading);
            LogoutCommand = new RelayCommand(() => LogoutRequested?.Invoke(this, EventArgs.Empty), () => !IsLoading);
            AiSettingsCommand = new RelayCommand(() => AiSettingsRequested?.Invoke(this, EventArgs.Empty));
            AnalyzeAiCommand = new AsyncRelayCommand(AnalyzeWithAiAsync, () => !IsAiLoading && Rows.Count > 0);
        }

        public event EventHandler? FetchRequested;
        public event EventHandler? OpenBrowserRequested;
        public event EventHandler? ProxyRequested;
        public event EventHandler? LogoutRequested;
        public event EventHandler? AiSettingsRequested;

        public AiSettingsViewModel AiSettings { get; }

        public RelayCommand FetchCommand { get; }
        public RelayCommand OpenBrowserCommand { get; }
        public RelayCommand ProxyCommand { get; }
        public RelayCommand LogoutCommand { get; }
        public RelayCommand AiSettingsCommand { get; }
        public AsyncRelayCommand AnalyzeAiCommand { get; }

        public ObservableCollection<PeriodOption> Periods { get; }

        [ObservableProperty]
        private PeriodOption _selectedPeriod;

        /// <summary>Cấu hình proxy đang áp dụng (đọc từ file khi mở cửa sổ).</summary>
        public TikTokProxySettings Proxy { get; private set; }

        public string ProxyText => Proxy.Summary;

        public void SetProxy(TikTokProxySettings proxy)
        {
            Proxy = proxy;
            OnPropertyChanged(nameof(ProxyText));
        }

        public ObservableCollection<TikTokKeywordRow> Rows { get; }
        public ObservableCollection<IndustryStat> Industries { get; }
        public ObservableCollection<ThemeStat> Themes { get; }

        [ObservableProperty]
        private bool _isLoading;

        [ObservableProperty]
        private string _status = "Bấm \"Mở TikTok\" để đăng nhập (nếu cần), rồi bấm \"Đọc danh sách\".";

        /// <summary>Dòng tóm tắt phía trên bảng: số hashtag, tổng lượt xem, mức tập trung.</summary>
        [ObservableProperty]
        private string _summary = "Chưa có dữ liệu";

        /// <summary>Bảng chưa có hashtag nào: hiện dòng gợi ý trong bảng.</summary>
        public bool HasNoRows => Rows.Count == 0;

        [ObservableProperty]
        private string? _error;

        [ObservableProperty]
        private bool _isAiLoading;

        [ObservableProperty]
        private string _aiResult = string.Empty;

        [ObservableProperty]
        private string? _aiError;

        partial void OnIsLoadingChanged(bool value)
        {
            FetchCommand.NotifyCanExecuteChanged();
            ProxyCommand.NotifyCanExecuteChanged();
            LogoutCommand.NotifyCanExecuteChanged();
        }

        partial void OnIsAiLoadingChanged(bool value) => AnalyzeAiCommand.NotifyCanExecuteChanged();

        /// <summary>Nhận danh sách vừa đọc: tính tỷ trọng, ngành, chủ đề và tóm tắt.</summary>
        public void ApplyRows(IReadOnlyList<TikTokKeywordRow> rows)
        {
            Error = null;
            AiResult = string.Empty;
            AiError = null;

            TikTokKeywordAnalyzer.ApplyViewShares(rows);

            Rows.Clear();
            foreach (var row in rows) Rows.Add(row);

            Industries.Clear();
            foreach (var stat in TikTokKeywordAnalyzer.IndustryStats(rows)) Industries.Add(stat);

            Themes.Clear();
            foreach (var theme in TikTokKeywordAnalyzer.ThemeStats(rows)) Themes.Add(theme);

            OnPropertyChanged(nameof(HasNoRows));

            if (rows.Count == 0)
            {
                Summary = "Chưa có dữ liệu";
                Status = "Không đọc được hashtag nào. Kiểm tra đăng nhập TikTok trong khung trình duyệt rồi đọc lại.";
            }
            else
            {
                var totalViews = rows.Sum(r => r.Views);
                var topCount = Math.Min(5, rows.Count);
                var topShare = rows.OrderBy(r => r.Rank).Take(topCount).Sum(r => r.ViewShare);
                Summary = $"{rows.Count} hashtag · tổng {totalViews:N0} lượt xem · {topCount} hashtag đầu chiếm {topShare:P0} lượt xem";
                Status = $"Đã đọc {rows.Count} hashtag ({SelectedPeriod.Label}, Hoa Kỳ) lúc {DateTime.Now:HH:mm:ss}.";
                if (rows.Count <= 3)
                    Status += " Chỉ thấy vài dòng: Creative Center cần tài khoản TikTok for Business, tài khoản TikTok cá nhân không đủ để xem đủ danh sách.";
            }

            AnalyzeAiCommand.NotifyCanExecuteChanged();
        }

        public void ShowError(string message)
        {
            Error = message;
            Status = "Chưa đọc được dữ liệu.";
        }

        private async Task AnalyzeWithAiAsync()
        {
            if (!AiSettings.HasKey)
            {
                AiError = "Chưa có API key AI. Bấm \"Cài đặt AI\" để nhập key.";
                return;
            }

            _aiCts?.Cancel();
            var cts = _aiCts = new CancellationTokenSource();
            IsAiLoading = true;
            AiError = null;
            AiResult = string.Empty;

            try
            {
                var prompt = TikTokKeywordAnalyzer.BuildMerchPrompt(Rows.ToList(), SelectedPeriod.Label, Themes.ToList(), Industries.ToList());
                var text = await AiClient.GenerateAsync(AiSettings.Provider, AiSettings.ApiKey, AiSettings.Model, prompt, null, cts.Token);
                if (!cts.IsCancellationRequested) AiResult = text;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!cts.IsCancellationRequested) AiError = "Phân tích AI thất bại: " + ex.Message;
            }
            finally
            {
                if (!cts.IsCancellationRequested) IsAiLoading = false;
            }
        }
    }
}
