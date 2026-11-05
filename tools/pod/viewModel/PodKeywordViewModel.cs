using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.pod.action;
using ManageLogin.tools.pod.model;
using ManageLogin.tools.reSearch.action;
using ManageLogin.tools.reSearch.viewModel;

namespace ManageLogin.tools.pod.viewModel
{
    /// <summary>Trạng thái cửa sổ POD Keyword: nhập từ khóa gốc, gọi AI, hiện danh sách và cho sao chép.</summary>
    public partial class PodKeywordViewModel : ObservableObject
    {
        private CancellationTokenSource? _cts;

        public PodKeywordViewModel(AiSettingsViewModel aiSettings)
        {
            AiSettings = aiSettings;
            Items = new ObservableCollection<PodKeywordItem>();

            GenerateCommand = new AsyncRelayCommand(GenerateAsync, () => !IsBusy);
            CopySafeCommand = new RelayCommand(CopySafe, () => Items.Any(i => i.Risk == PodKeywordRisk.Safe));
            AiSettingsCommand = new RelayCommand(() => AiSettingsRequested?.Invoke(this, EventArgs.Empty));
            CopyKeywordCommand = new RelayCommand<PodKeywordItem>(CopyKeyword);
        }

        public event EventHandler? AiSettingsRequested;

        public AiSettingsViewModel AiSettings { get; }

        public ObservableCollection<PodKeywordItem> Items { get; }

        public AsyncRelayCommand GenerateCommand { get; }
        public RelayCommand CopySafeCommand { get; }
        public RelayCommand AiSettingsCommand { get; }

        /// <summary>Sao chép đúng một từ khóa ở dòng được bấm.</summary>
        public RelayCommand<PodKeywordItem> CopyKeywordCommand { get; }

        [ObservableProperty]
        private string _seedText = string.Empty;

        [ObservableProperty]
        private bool _isBusy;

        [ObservableProperty]
        private string _status = "Nhập từ khóa gốc (tối đa 5, cách nhau bằng dấu phẩy) rồi bấm \"Tạo từ khóa liên quan\".";

        [ObservableProperty]
        private string? _error;

        /// <summary>Nguyên văn AI trả về, để kiểm tra khi danh sách đọc không ra.</summary>
        [ObservableProperty]
        private string _rawText = string.Empty;

        public bool HasNoItems => Items.Count == 0;

        /// <summary>Dòng tóm tắt phía trên bảng: số từ khóa theo từng mức rủi ro.</summary>
        public string Summary
        {
            get
            {
                if (Items.Count == 0) return "Chưa có từ khóa";
                var safe = Items.Count(i => i.Risk == PodKeywordRisk.Safe);
                var uncertain = Items.Count(i => i.Risk == PodKeywordRisk.Uncertain);
                var risky = Items.Count(i => i.Risk == PodKeywordRisk.Risky);
                return $"{Items.Count} từ khóa · {safe} an toàn · {uncertain} chưa chắc · {risky} rủi ro";
            }
        }

        partial void OnIsBusyChanged(bool value) => GenerateCommand.NotifyCanExecuteChanged();

        private async Task GenerateAsync()
        {
            var seeds = PodKeywordGenerator.ParseSeeds(SeedText);
            if (seeds.Count == 0)
            {
                Error = "Nhập ít nhất một từ khóa gốc.";
                return;
            }

            if (!AiSettings.HasKey)
            {
                Error = "Chưa có API key AI. Bấm \"Cài đặt AI\" để nhập key.";
                return;
            }

            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            IsBusy = true;
            Error = null;
            Status = "Đang nhờ AI gợi ý từ khóa...";

            try
            {
                var text = await AiClient.GenerateAsync(AiSettings.Provider, AiSettings.ApiKey, AiSettings.Model,
                    PodKeywordGenerator.BuildPrompt(seeds), null, cts.Token);
                if (cts.IsCancellationRequested) return;

                RawText = text;
                var parsed = PodKeywordGenerator.Parse(text);

                Items.Clear();
                foreach (var item in parsed) Items.Add(item);

                Status = parsed.Count == 0
                    ? "AI không trả về đúng định dạng. Xem tab \"Văn bản AI\" để kiểm tra."
                    : $"Đã có {parsed.Count} từ khóa cho: {string.Join(", ", seeds)}. Đây là gợi ý của AI, không phải số liệu lượt tìm kiếm thật.";

                NotifyListChanged();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!cts.IsCancellationRequested) Error = "Tạo từ khóa thất bại: " + ex.Message;
            }
            finally
            {
                if (!cts.IsCancellationRequested) IsBusy = false;
            }
        }

        private void CopyKeyword(PodKeywordItem? item)
        {
            if (item == null) return;
            try
            {
                System.Windows.Clipboard.SetText(item.Keyword);
                Status = $"Đã sao chép: {item.Keyword}";
            }
            catch (Exception ex)
            {
                Error = "Không sao chép được: " + ex.Message;
            }
        }

        private void CopySafe()
        {
            var lines = Items.Where(i => i.Risk == PodKeywordRisk.Safe).Select(i => i.Keyword).ToList();
            try
            {
                System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, lines));
                Status = $"Đã sao chép {lines.Count} từ khóa an toàn.";
            }
            catch (Exception ex)
            {
                Error = "Không sao chép được: " + ex.Message;
            }
        }

        private void NotifyListChanged()
        {
            OnPropertyChanged(nameof(HasNoItems));
            OnPropertyChanged(nameof(Summary));
            CopySafeCommand.NotifyCanExecuteChanged();
        }
    }
}
