using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.gTrends.action;
using ManageLogin.tools.gTrends.model;

namespace ManageLogin.tools.gTrends.viewModel
{
    public partial class GoogleTrendsViewModel : ObservableObject
    {
        private readonly GoogleTrendsScraper _scraper;
        private CancellationTokenSource? _cts;
        private List<GoogleTrendRow> _all = new();

        public GoogleTrendsViewModel(GoogleTrendsScraper scraper)
        {
            _scraper = scraper;
            _selectedCountry = Countries[0];
            _selectedPeriod = Periods[3];
            Youtube.Geo = _selectedCountry.Value;
            _selectedCategory = Categories.First(c => c.Value == "4"); // Giải trí
            _selectedStatus = Statuses[0];
            _selectedSort = Sorts[0];
        }

        /// <summary>Danh sách xu hướng (cột 1), chia trang.</summary>
        public Pager<GoogleTrendRow> Trends { get; } = new(20, 10, 20, 50, 100);

        /// <summary>Cột 2: tìm YouTube theo xu hướng đang chọn và phân tích video.</summary>
        public YoutubePanelViewModel Youtube { get; } = new();

        /// <summary>Xu hướng đang chọn ở cột 1; chọn là tìm từ khóa đó trên YouTube.</summary>
        [ObservableProperty] private GoogleTrendRow? _selectedTrend;

        partial void OnSelectedTrendChanged(GoogleTrendRow? value)
        {
            if (value != null) _ = Youtube.SearchAsync(value.Title, SelectedCountry.Value);
        }

        public IReadOnlyList<TrendOption> Countries { get; } = new TrendOption[]
        {
            new("JP", "Nhật Bản"), new("US", "Hoa Kỳ"), new("VN", "Việt Nam"), new("GB", "Vương quốc Anh"),
            new("DE", "Đức"), new("FR", "Pháp"), new("CA", "Canada"), new("AU", "Úc"),
            new("KR", "Hàn Quốc"), new("TH", "Thái Lan"), new("ID", "Indonesia"), new("BR", "Brazil"),
        };

        public IReadOnlyList<TrendOption> Periods { get; } = new TrendOption[]
        {
            new("4", "4 giờ qua"), new("24", "24 giờ qua"), new("48", "48 giờ qua"), new("168", "7 ngày qua"),
        };

        /// <summary>Danh mục của Google Trends (Value = id dùng trong tham số category của URL).</summary>
        public IReadOnlyList<TrendOption> Categories { get; } = new TrendOption[]
        {
            new("0", "Tất cả danh mục"), new("14", "Chính trị"), new("18", "Công nghệ"), new("19", "Du lịch và vận tải"),
            new("5", "Đồ ăn và đồ uống"), new("4", "Giải trí"), new("11", "Khác"), new("20", "Khí hậu"),
            new("15", "Khoa học"), new("3", "Kinh doanh và tài chính"), new("2", "Làm đẹp và thời trang"),
            new("10", "Luật và chính phủ"), new("16", "Mua sắm"), new("1", "Ô tô và phương tiện vận tải"),
            new("8", "Sở thích và thú vui"), new("7", "Sức khoẻ"), new("17", "Thể thao"),
            new("13", "Thú cưng và động vật"), new("6", "Trò chơi"), new("9", "Việc làm và giáo dục"),
        };

        public IReadOnlyList<TrendOption> Statuses { get; } = new TrendOption[]
        {
            new("all", "Tất cả xu hướng"), new("active", "Chỉ đang hoạt động"),
        };

        public IReadOnlyList<TrendOption> Sorts { get; } = new TrendOption[]
        {
            new("relevance", "Theo mức độ liên quan"), new("volume", "Theo lượng tìm kiếm"),
            new("recent", "Theo số ngày gần đây"), new("title", "Theo tiêu đề"),
        };

        [ObservableProperty] private TrendOption _selectedCategory;
        [ObservableProperty] private TrendOption _selectedStatus;
        [ObservableProperty] private TrendOption _selectedSort;
        [ObservableProperty] private string _searchText = "";
        [ObservableProperty] private TrendOption _selectedCountry;
        [ObservableProperty] private TrendOption _selectedPeriod;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasError))]
        private string? _errorText;

        [ObservableProperty] private string _statusText = "Chưa có dữ liệu";

        [ObservableProperty]
        private bool _isLoading;

        public bool HasError => !string.IsNullOrEmpty(ErrorText);

        partial void OnSearchTextChanged(string value) => ApplyFilter();
        partial void OnSelectedCategoryChanged(TrendOption value) => RefreshCommand.Execute(null);
        partial void OnSelectedStatusChanged(TrendOption value) => ApplyFilter();
        partial void OnSelectedSortChanged(TrendOption value) => ApplyFilter();
        partial void OnSelectedCountryChanged(TrendOption value)
        {
            Youtube.Geo = value.Value;
            RefreshCommand.Execute(null);
        }
        partial void OnSelectedPeriodChanged(TrendOption value) => RefreshCommand.Execute(null);

        [RelayCommand(AllowConcurrentExecutions = true)]
        private async Task RefreshAsync()
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;

            IsLoading = true;
            ErrorText = null;
            StatusText = "Đang tải từ Google Trends...";
            try
            {
                var progress = new Progress<int>(n => StatusText = $"Đang tải... {n} xu hướng");
                var rows = await _scraper.FetchAsync(SelectedCountry.Value, int.Parse(SelectedPeriod.Value), SelectedCategory.Value, progress, ct);
                _all = rows;
                ApplyFilter();
                StatusText = $"{rows.Count} xu hướng · {SelectedCountry.Label} · {SelectedPeriod.Label} · {SelectedCategory.Label} · cập nhật {DateTime.Now:HH:mm:ss}";
            }
            catch (OperationCanceledException)
            {
                // đã có lần tải mới hơn
            }
            catch (Exception ex)
            {
                ErrorText = "Không tải được Google Trends: " + ex.Message;
                StatusText = "Lỗi";
            }
            finally
            {
                if (!ct.IsCancellationRequested) IsLoading = false;
            }
        }

        private void ApplyFilter()
        {
            var keyword = SearchText.Trim();
            IEnumerable<GoogleTrendRow> rows = _all.Where(row =>
                (SelectedStatus.Value != "active" || row.IsActive)
                && (keyword.Length == 0
                    || row.Title.Contains(keyword, StringComparison.CurrentCultureIgnoreCase)
                    || row.Breakdown.Any(b => b.Contains(keyword, StringComparison.CurrentCultureIgnoreCase))));

            rows = SelectedSort.Value switch
            {
                "volume" => rows.OrderByDescending(r => r.VolumeValue),
                "recent" => rows.OrderBy(r => r.StartedHoursAgo),
                "title" => rows.OrderBy(r => r.Title, StringComparer.CurrentCulture),
                _ => rows,
            };

            var list = rows.ToList();
            for (var i = 0; i < list.Count; i++) list[i].Rank = i + 1;
            Trends.SetSource(list);
        }

        public void Shutdown()
        {
            _cts?.Cancel();
            Youtube.Shutdown();
        }
    }
}
