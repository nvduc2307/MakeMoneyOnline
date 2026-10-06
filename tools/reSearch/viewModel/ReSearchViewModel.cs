using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.reSearch.action;
using ManageLogin.tools.reSearch.model;

namespace ManageLogin.tools.reSearch.viewModel
{
    public partial class ReSearchViewModel : ObservableObject, ManageLogin.tools.common.ISearchEtsyHost
    {
        private readonly MerchTrendsCrawler _crawler = new();
        private List<TrendItem> _all = new();
        private List<TrendItem> _filtered = new();

        /// <summary>Các dòng của trang hiện tại.</summary>
        public ObservableCollection<TrendItem> Trends { get; } = new();

        /// <summary>Các nút số trang (Number = 0 là dấu "…").</summary>
        public ObservableCollection<PageButton> Pages { get; } = new();

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
        private bool _isLoading;

        [ObservableProperty] private string _statusText = "Chưa có dữ liệu";
        [ObservableProperty] private string? _errorText;
        [ObservableProperty] private TrendItem? _selectedTrend;

        // Phân trang
        [ObservableProperty] private int _pageIndex;    // bắt đầu từ 0
        [ObservableProperty] private int _pageSize = 20;
        [ObservableProperty] private int _totalCount;   // số trend sau khi lọc
        [ObservableProperty] private int _totalPages = 1;
        [ObservableProperty] private string _rangeText = "";

        // Bộ lọc. "" = tất cả.
        [ObservableProperty] private string _windowFilter = "";   // "" | FRESH | H24 | D3 | D7
        [ObservableProperty] private string _searchText = "";
        [ObservableProperty] private string _stateFilter = "";    // "" | new | rising | watch | stable | cooling
        [ObservableProperty] private string _typeFilter = "";     // "" | NEW_TREND | SEASONAL | EVERGREEN
        [ObservableProperty] private string _sortMode = "";       // "" | velocity | asins
        [ObservableProperty] private bool _gtOnly;

        partial void OnWindowFilterChanged(string value) => ApplyFilters();
        partial void OnSearchTextChanged(string value) => ApplyFilters();
        partial void OnStateFilterChanged(string value) => ApplyFilters();
        partial void OnTypeFilterChanged(string value) => ApplyFilters();
        partial void OnSortModeChanged(string value) => ApplyFilters();
        partial void OnGtOnlyChanged(bool value) => ApplyFilters();
        partial void OnPageSizeChanged(int value) { PageIndex = 0; RefreshPage(); }

        [RelayCommand(CanExecute = nameof(CanRefresh))]
        private async Task RefreshAsync()
        {
            IsLoading = true;
            ErrorText = null;
            StatusText = "Đang tải...";
            try
            {
                _all = await _crawler.FetchAllAsync();
                ApplyFilters();
                StatusText = $"{_all.Count} trend · cập nhật {DateTime.Now:HH:mm:ss}";
            }
            catch (Exception ex)
            {
                ErrorText = "Không tải được dữ liệu: " + ex.Message;
                StatusText = "Lỗi";
            }
            finally
            {
                IsLoading = false;
            }
        }

        private bool CanRefresh() => !IsLoading;

        // ===== Listing của trend đang chọn (cột giữa), phân trang =====
        // API listing dùng cursor (không có offset) nên tải dần vào _productCache rồi cắt trang từ đó.
        private CancellationTokenSource? _productsCts;
        private readonly List<ProductItem> _productCache = new();
        private string? _cacheCursor;
        private bool _cacheComplete;

        public ObservableCollection<ProductItem> Products { get; } = new();
        public ObservableCollection<PageButton> ProductPages { get; } = new();

        [ObservableProperty] private TrendItem? _currentTrend;

        [ObservableProperty] private bool _isLoadingProducts;
        [ObservableProperty] private string? _productsError;
        [ObservableProperty] private string _productsInfo = "";

        /// <summary>Mức cạnh tranh của trend đang xem (theo số ASIN), tô màu theo mức, hiện cạnh số products ở header cột 2.</summary>
        [ObservableProperty] private string _competitionText = "";
        [ObservableProperty] private System.Windows.Media.Brush _competitionBrush = System.Windows.Media.Brushes.Gray;
        [ObservableProperty] private System.Windows.Media.Brush _competitionBackground = System.Windows.Media.Brushes.Transparent;

        [ObservableProperty] private int _productPageIndex;
        [ObservableProperty] private int _productPageSize = 20;
        [ObservableProperty] private int _productTotal;
        [ObservableProperty] private int _productTotalPages = 1;
        [ObservableProperty] private string _productRangeText = "";

        // Đổi trang/lọc làm ListBox mất chọn (null) -> giữ nguyên listing đang xem.
        partial void OnSelectedTrendChanged(TrendItem? value)
        {
            if (value == null) return;
            CurrentTrend = value;
            SearchKeyword = value.Label.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? value.Label;
            EtsyKeyword = SearchKeyword;
            SearchEtsy();

            _productsCts?.Cancel();
            _productsCts = new CancellationTokenSource();
            _productCache.Clear();
            _cacheCursor = null;
            _cacheComplete = false;
            ProductPageIndex = 0;
            ProductTotal = value.TotalAsins;
            _ = ShowProductPageAsync();
        }

        partial void OnProductPageSizeChanged(int value)
        {
            if (CurrentTrend == null) return;
            ProductPageIndex = 0;
            _ = ShowProductPageAsync();
        }

        [RelayCommand(CanExecute = nameof(CanProductPrev))]
        private Task PrevProductPageAsync() { ProductPageIndex--; return ShowProductPageAsync(); }

        [RelayCommand(CanExecute = nameof(CanProductNext))]
        private Task NextProductPageAsync() { ProductPageIndex++; return ShowProductPageAsync(); }

        [RelayCommand]
        private Task GoToProductPageAsync(int number)
        {
            if (number < 1 || number > ProductTotalPages) return Task.CompletedTask;
            ProductPageIndex = number - 1;
            return ShowProductPageAsync();
        }

        private bool CanProductPrev() => ProductPageIndex > 0 && !IsLoadingProducts;
        private bool CanProductNext() => ProductPageIndex < ProductTotalPages - 1 && !IsLoadingProducts;

        partial void OnIsLoadingProductsChanged(bool value)
        {
            PrevProductPageCommand.NotifyCanExecuteChanged();
            NextProductPageCommand.NotifyCanExecuteChanged();
        }

        /// <summary>Đảm bảo cache đủ dữ liệu cho trang hiện tại, rồi hiển thị trang đó.</summary>
        private async Task ShowProductPageAsync()
        {
            var trend = CurrentTrend;
            var cts = _productsCts;
            if (trend == null || cts == null) return;

            var need = (ProductPageIndex + 1) * ProductPageSize;
            IsLoadingProducts = true;
            ProductsError = null;
            try
            {
                while (_productCache.Count < need && !_cacheComplete)
                {
                    var page = await _crawler.FetchProductsAsync(trend.Id, _cacheCursor, limit: 100, ct: cts.Token);
                    if (cts.IsCancellationRequested) return;
                    _productCache.AddRange(page.Products);
                    _cacheCursor = page.NextCursor;
                    if (_cacheCursor == null || page.Products.Count == 0) _cacheComplete = true;
                }

                // Khi đã tải hết thì tổng thật là số listing đã có, còn không thì tin total_asins của trend.
                ProductTotal = _cacheComplete ? _productCache.Count : Math.Max(trend.TotalAsins, _productCache.Count);
                ProductTotalPages = Math.Max(1, (int)Math.Ceiling(ProductTotal / (double)ProductPageSize));
                if (ProductPageIndex >= ProductTotalPages) ProductPageIndex = ProductTotalPages - 1;

                var skip = ProductPageIndex * ProductPageSize;
                var slice = _productCache.Skip(skip).Take(ProductPageSize).ToList();
                for (var i = 0; i < slice.Count; i++) slice[i].Index = skip + i + 1;

                Products.Clear();
                foreach (var p in slice) Products.Add(p);

                ProductRangeText = slice.Count == 0 ? "0 products" : $"{skip + 1}–{skip + slice.Count} / {ProductTotal}";
                ProductsInfo = $"{ProductTotal} products";
                var level = trend.TotalAsins > 0 ? AmazonDetail.CompetitionLevel(trend.TotalAsins) : "";
                CompetitionText = level.Length > 0 ? $" · Cạnh tranh: {level}" : "";
                CompetitionBrush = level.Length > 0 ? AmazonDetail.CompetitionBrush(level) : System.Windows.Media.Brushes.Gray;
                CompetitionBackground = level.Length > 0 ? AmazonDetail.CompetitionBackground(level) : System.Windows.Media.Brushes.Transparent;
                BuildProductPageButtons();
                _ = AutoLoadBrandsAsync(slice);   // tự lấy brand của các dòng đang hiện, lần lượt từng dòng
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!cts.IsCancellationRequested) ProductsError = "Không tải được products: " + ex.Message;
            }
            finally
            {
                if (!cts.IsCancellationRequested) IsLoadingProducts = false;
            }
        }

        private void BuildProductPageButtons()
        {
            ProductPages.Clear();
            foreach (var b in BuildPageWindow(ProductPageIndex + 1, ProductTotalPages)) ProductPages.Add(b);
            PrevProductPageCommand.NotifyCanExecuteChanged();
            NextProductPageCommand.NotifyCanExecuteChanged();
        }

        // ===== Analyze title bằng AI (Gemini hoặc Claude): kết quả hiện ở hàng 2 của cột tương ứng =====
        System.Windows.Input.ICommand ManageLogin.tools.common.ISearchEtsyHost.SearchEtsyByTitleCommand => SearchEtsyByTitleCommand;

        public AiSettingsViewModel AiSettings { get; } = new();
        public AnalysisState AmazonAnalysis { get; }
        public AnalysisState EtsyAnalysis { get; }

        public ReSearchViewModel()
        {
            AmazonAnalysis = new AnalysisState("Merch Amazon", AiSettings);
            EtsyAnalysis = new AnalysisState("Etsy", AiSettings);
            System.Windows.Data.CollectionViewSource.GetDefaultView(EtsyItems).Filter = o =>
                o is EtsyItem e && (EtsyDaysFilter == 0 || e.ListedDays is not int d || d <= EtsyDaysFilter);
            _ = RefreshEtsyPricesWhenRatesReadyAsync();
        }

        /// <summary>Tải tỷ giá rồi vẽ lại giá các dòng Etsy đã hiện (giá Etsy theo vị trí, ví dụ ₫, nên cần đổi sang USD).</summary>
        private async Task RefreshEtsyPricesWhenRatesReadyAsync()
        {
            await CurrencyConverter.EnsureRatesAsync();
            foreach (var item in EtsyItems) item.RefreshPrice();
        }

        [RelayCommand]
        private Task Analyze(object? product) => product switch
        {
            ProductItem p => AmazonAnalysis.AnalyzeAsync(p.Title, SearchKeyword, p.ProductUrl, p.ImageUrl),
            // Nút phân tích trên dòng trend (cột 1): phân tích tên trend, hiện kết quả ở khung phân tích của cột Merch Amazon.
            TrendItem t => AmazonAnalysis.AnalyzeAsync(t.Label, t.Label),
            EtsyItem e => EtsyAnalysis.AnalyzeAsync(e.Title, EtsyKeyword, e.Url, e.ImageUrl),
            _ => Task.CompletedTask
        };

        // ===== Cột 3: kết quả tìm kiếm Etsy cho từ khóa của trend đang chọn =====
        // Etsy chặn HttpClient (403/CAPTCHA) nên trang được tải trong WebView2 (ReSearchView) rồi đọc lại kết quả.
        public event EventHandler? EtsySearchRequested;

        public ObservableCollection<EtsyItem> EtsyItems { get; } = new();
        public ObservableCollection<PageButton> EtsyPages { get; } = new();

        [ObservableProperty] private string? _searchKeyword;

        /// <summary>Từ khóa trong ô tìm của cột Etsy: mặc định lấy từ trend đang chọn, người dùng có thể sửa hoặc nhập tay rồi Enter.</summary>
        [ObservableProperty] private string _etsyKeyword = "";
        [ObservableProperty] private int _etsyPage = 1;
        [ObservableProperty] private bool _isLoadingEtsy;
        [ObservableProperty] private string? _etsyError;
        [ObservableProperty] private bool _showEtsyBrowser;   // hiện trình duyệt để người dùng giải CAPTCHA
        [ObservableProperty] private string _etsyInfo = "";       // tổng products, hiện ở tiêu đề
        [ObservableProperty] private string _etsyPageInfo = "";   // trang hiện tại, hiện ở thanh phân trang

        /// <summary>Etsy tìm "từ khóa + t-shirt" để bớt các sản phẩm không phải áo. Trang tải về là trang của Etsy (_etsyFetching), không phải trang đang hiển thị.</summary>
        public string EtsyUrl
        {
            get
            {
                var keyword = EtsyKeyword.Trim();
                // Title đầy đủ thường đã có "T-Shirt"; đừng thêm lần nữa.
                if (!keyword.Contains("shirt", StringComparison.OrdinalIgnoreCase)) keyword += " t-shirt";
                return $"https://www.etsy.com/search?q={Uri.EscapeDataString(keyword)}&page={_etsyFetching}";
            }
        }

        // ===== Phân trang Etsy ở phía app =====
        // Etsy tự quyết định số kết quả mỗi trang (khoảng 50-60) và không cho chọn, nên app giữ lại từng trang Etsy đã tải
        // rồi cắt theo "Per page" người dùng chọn. Muốn xem trang hiển thị nào thì chỉ tải đúng các trang Etsy chứa nó.
        private readonly Dictionary<int, List<EtsyItem>> _etsyServerPages = new();
        private int _etsyServerSize;        // số kết quả của một trang Etsy (lấy từ trang đầu tiên)
        private int _etsyFetching = 1;      // trang Etsy đang tải
        private string? _etsyTotalText;     // tổng số kết quả Etsy báo, ví dụ "786" hoặc "1,000+"
        [ObservableProperty] private int _etsyPageSize = 20;
        [ObservableProperty] private int _etsyTotalPages = 1;

        /// <summary>Mức cạnh tranh của từ khóa Etsy (theo tổng số kết quả), tô màu như cột 2.</summary>
        [ObservableProperty] private string _etsyCompetitionText = "";
        [ObservableProperty] private System.Windows.Media.Brush _etsyCompetitionBrush = System.Windows.Media.Brushes.Gray;
        [ObservableProperty] private System.Windows.Media.Brush _etsyCompetitionBackground = System.Windows.Media.Brushes.Transparent;

        /// <summary>Lọc listing Etsy theo ngày đăng: 0 = tất cả, 7/30/60/90 = chỉ giữ listing đăng trong số ngày đó.
        /// Ngày đăng được lấy nền từng listing nên listing chưa có ngày vẫn hiện cho tới khi biết.</summary>
        [ObservableProperty] private int _etsyDaysFilter = 90;
        [ObservableProperty] private string _etsyFilterText = "";

        partial void OnEtsyDaysFilterChanged(int value) => RefreshEtsyFilter();

        public void RefreshEtsyFilter()
        {
            var view = System.Windows.Data.CollectionViewSource.GetDefaultView(EtsyItems);
            view.Refresh();
            if (EtsyDaysFilter == 0) { EtsyFilterText = ""; return; }
            var shown = EtsyItems.Count(e => e.ListedDays is not int d || d <= EtsyDaysFilter);
            var pending = EtsyItems.Count(e => e.ListedDays == null);
            EtsyFilterText = $"Hiện {shown}/{EtsyItems.Count} (≤ {EtsyDaysFilter} ngày)" + (pending > 0 ? $" · {pending} chưa rõ ngày" : "");
        }

        partial void OnEtsyPageSizeChanged(int value)
        {
            if (string.IsNullOrWhiteSpace(EtsyKeyword)) return;
            EtsyPage = 1;
            ShowEtsyPage();
        }

        [RelayCommand(CanExecute = nameof(CanEtsyPrev))]
        private void PrevEtsyPage() { EtsyPage--; ShowEtsyPage(); }

        [RelayCommand(CanExecute = nameof(CanEtsyNext))]
        private void NextEtsyPage() { EtsyPage++; ShowEtsyPage(); }

        [RelayCommand]
        private void GoToEtsyPage(int number)
        {
            if (number < 1 || number == EtsyPage) return;
            EtsyPage = number;
            ShowEtsyPage();
        }

        /// <summary>Tải lại: bỏ các trang Etsy đã nhớ rồi tải lại trang đang xem.</summary>
        [RelayCommand]
        private void ReloadEtsy()
        {
            _etsyServerPages.Clear();
            _etsyServerSize = 0;
            ShowEtsyPage();
        }

        /// <summary>Nút cạnh title product (cột Amazon): điền title vào ô tìm Etsy rồi tìm luôn.</summary>
        [RelayCommand]
        private void SearchEtsyByTitle(string? title)
        {
            if (string.IsNullOrWhiteSpace(title)) return;
            EtsyKeyword = title.Trim();
            SearchEtsy();
        }

        /// <summary>Tìm Etsy theo từ khóa trong ô nhập, bắt đầu lại từ trang 1.</summary>
        [RelayCommand]
        private void SearchEtsy()
        {
            if (string.IsNullOrWhiteSpace(EtsyKeyword)) return;
            EtsyPage = 1;
            EtsyItems.Clear();
            EtsyPages.Clear();
            EtsyInfo = "";
            EtsyPageInfo = "";
            _etsyServerPages.Clear();
            _etsyServerSize = 0;
            _etsyTotalText = null;
            ShowEtsyPage();
        }

        private bool CanEtsyPrev() => EtsyPage > 1 && !IsLoadingEtsy;
        private bool CanEtsyNext() => EtsyItems.Count > 0 && EtsyPage < EtsyTotalPages && !IsLoadingEtsy;

        partial void OnIsLoadingEtsyChanged(bool value)
        {
            PrevEtsyPageCommand.NotifyCanExecuteChanged();
            NextEtsyPageCommand.NotifyCanExecuteChanged();
        }

        private void RequestEtsy()
        {
            IsLoadingEtsy = true;
            EtsyError = null;
            EtsySearchRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Hiển thị trang EtsyPage: tải các trang Etsy còn thiếu (lần lượt), đủ rồi thì cắt và hiện.</summary>
        private void ShowEtsyPage()
        {
            // Chưa biết một trang Etsy có bao nhiêu kết quả thì phải tải trang đầu tiên trước.
            if (_etsyServerSize == 0 && !_etsyServerPages.ContainsKey(1))
            {
                _etsyFetching = 1;
                RequestEtsy();
                return;
            }

            var start = (EtsyPage - 1) * EtsyPageSize;
            var firstServer = start / _etsyServerSize + 1;
            var lastServer = (start + EtsyPageSize - 1) / _etsyServerSize + 1;
            for (var p = firstServer; p <= lastServer; p++)
            {
                if (_etsyServerPages.ContainsKey(p)) continue;
                _etsyFetching = p;
                RequestEtsy();
                return;
            }

            var all = new List<EtsyItem>();
            for (var p = firstServer; p <= lastServer; p++) all.AddRange(_etsyServerPages[p]);
            var slice = all.Skip(start - (firstServer - 1) * _etsyServerSize).Take(EtsyPageSize).ToList();

            IsLoadingEtsy = false;
            if (slice.Count == 0 && EtsyPage > 1)
            {
                // Trang này không có kết quả (vượt quá số kết quả thật của Etsy): lùi về trang cuối có dữ liệu.
                EtsyTotalPages = EtsyPage - 1;
                EtsyPage = EtsyTotalPages;
                ShowEtsyPage();
                return;
            }

            EtsyItems.Clear();
            for (var i = 0; i < slice.Count; i++)
            {
                slice[i].Index = start + i + 1;
                EtsyItems.Add(slice[i]);
            }

            var totalNumber = ParseEtsyTotal(_etsyTotalText, out var isLowerBound);
            var maxPages = Math.Max(1, 250 * _etsyServerSize / EtsyPageSize);   // Etsy chỉ cho xem tối đa khoảng 250 trang
            var more = isLowerBound || slice.Count == EtsyPageSize;             // còn khả năng có trang sau
            EtsyTotalPages = Math.Min(maxPages, Math.Max(
                totalNumber > 0 ? (int)Math.Ceiling(totalNumber / (double)EtsyPageSize) : 1,
                EtsyPage + (more ? 1 : 0)));

            EtsyInfo = $"{_etsyTotalText ?? all.Count.ToString()} products";
            var etsyLevel = totalNumber > 0 ? AmazonDetail.EtsyCompetitionLevel(totalNumber) : "";
            EtsyCompetitionText = etsyLevel.Length > 0 ? $" · Cạnh tranh: {etsyLevel}" : "";
            EtsyCompetitionBrush = etsyLevel.Length > 0 ? AmazonDetail.CompetitionBrush(etsyLevel) : System.Windows.Media.Brushes.Gray;
            EtsyCompetitionBackground = etsyLevel.Length > 0 ? AmazonDetail.CompetitionBackground(etsyLevel) : System.Windows.Media.Brushes.Transparent;
            // Cùng định dạng với cột 2: "1–20 / 786".
            EtsyPageInfo = slice.Count == 0 ? "0 products" : $"{slice[0].Index}–{slice[^1].Index} / {_etsyTotalText ?? slice.Count.ToString()}";
            EtsyPages.Clear();
            foreach (var b in BuildPageWindow(EtsyPage, EtsyTotalPages)) EtsyPages.Add(b);
            PrevEtsyPageCommand.NotifyCanExecuteChanged();
            NextEtsyPageCommand.NotifyCanExecuteChanged();
            RefreshEtsyFilter();
            EtsyResultsReady?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Đọc tổng số kết quả Etsy ("786", "1,000+"); dấu + nghĩa là số thật còn lớn hơn.</summary>
        private static int ParseEtsyTotal(string? text, out bool isLowerBound)
        {
            isLowerBound = text != null && text.TrimEnd().EndsWith("+");
            var digits = new string((text ?? "").Where(char.IsDigit).ToArray());
            return int.TryParse(digits, out var n) ? n : 0;
        }

        /// <summary>View gọi sau khi đọc xong một trang Etsy. items = null nghĩa là không đọc được (thường do CAPTCHA).</summary>
        public void SetEtsyResults(List<EtsyItem>? items, string? total)
        {
            if (items == null || items.Count == 0)
            {
                IsLoadingEtsy = false;
                ShowEtsyBrowser = true;
                EtsyError = "Không đọc được kết quả Etsy. Nếu trang yêu cầu xác minh, hãy giải CAPTCHA bên dưới; kết quả sẽ tự hiện.";
                return;
            }

            ShowEtsyBrowser = false;
            EtsyError = null;
            if (_etsyServerSize == 0) _etsyServerSize = items.Count;
            if (!string.IsNullOrEmpty(total)) _etsyTotalText = total;
            _etsyServerPages[_etsyFetching] = items;
            ShowEtsyPage();
        }

        /// <summary>Phát ra khi danh sách Etsy đã hiện xong; view dùng để bắt đầu lấy thông tin bán hàng của từng listing.</summary>
        public event EventHandler? EtsyResultsReady;

        /// <summary>Lấy brand của một listing khi người dùng bấm vào dòng (thử lại thủ công khi tự động không lấy được).</summary>
        [RelayCommand]
        private Task LoadBrandAsync(ProductItem? p) => LoadBrandCoreAsync(p, CancellationToken.None);

        private CancellationTokenSource? _brandCts;

        /// <summary>Nút cạnh dòng Brand: phân tích tên brand (rủi ro bản quyền/nhãn hiệu...) ở khung phân tích của cột Merch Amazon.</summary>
        [RelayCommand]
        private Task AnalyzeBrand(ProductItem? p) =>
            p is { HasBrand: true } ? AmazonAnalysis.AnalyzeAsync(p.Brand, SearchKeyword) : Task.CompletedTask;

        /// <summary>View mở trang chủ Amazon trong khung trình duyệt để người dùng đặt địa chỉ giao hàng.</summary>
        public event EventHandler? AmazonHomeRequested;

        /// <summary>Phát ra khi người dùng đặt xong vị trí: view xóa bộ nhớ đệm giá/brand cũ.</summary>
        public event EventHandler? AmazonLocationChanged;

        /// <summary>
        /// Amazon ẩn giá của áo Merch khi địa chỉ giao hàng của phiên là nước không giao được (mặc định theo IP, ví dụ Việt Nam).
        /// Nút này mở khung Amazon để bạn tự bấm "Deliver to" và chọn một zip Mỹ; lựa chọn được trình duyệt nhúng nhớ lại.
        /// </summary>
        [RelayCommand]
        private void SetupAmazonLocation()
        {
            _brandCts?.Cancel();   // dừng tự lấy brand trong lúc bạn thao tác
            ShowAmazonBrowser = true;
            ProductsError = "Bấm \"Deliver to\" ở góc trên trang Amazon, nhập một zip Mỹ (ví dụ 10001) rồi Apply. Xong bấm nút \"Xong\" ở góc trên để lấy lại giá.";
            AmazonHomeRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Đã đặt xong vị trí: ẩn khung, bỏ dữ liệu cũ và lấy lại thông tin các dòng đang hiện.</summary>
        [RelayCommand]
        private void FinishAmazonLocation()
        {
            ShowAmazonBrowser = false;
            ProductsError = null;
            AmazonLocationChanged?.Invoke(this, EventArgs.Empty);
            foreach (var p in _productCache)
            {
                p.BrandLoaded = false;
                p.HasBrand = false;
                p.Brand = ProductItem.BrandWaiting;
                p.PriceText = "";
                p.DetailLine = "";
                p.EstimateLine = "";
            }
            _ = AutoLoadBrandsAsync(Products.ToList());
        }

        /// <summary>Hiện khung trình duyệt Amazon để người dùng tự bấm xác nhận khi Amazon đòi.</summary>
        [ObservableProperty] private bool _showAmazonBrowser;

        /// <summary>Cách lấy brand theo ASIN do view cung cấp (trình duyệt nhúng).</summary>
        public Func<string, CancellationToken, Task<AmazonDetail?>>? DetailProvider { get; set; }

        /// <summary>
        /// Tự lấy brand của các dòng đang hiện, lần lượt từng dòng (crawler đã giãn cách các request tới Amazon).
        /// Đổi trang hoặc đổi trend thì dừng lượt cũ; thất bại 3 dòng liên tiếp thì dừng để khỏi làm Amazon chặn thêm.
        /// </summary>
        private bool _isClosed;

        /// <summary>Gọi khi cửa sổ đóng: dừng mọi tác vụ nền (tải listing, tự lấy brand) để chúng không chạm vào trình duyệt nhúng đã bị đóng.</summary>
        public void Shutdown()
        {
            _isClosed = true;
            _productsCts?.Cancel();
            _brandCts?.Cancel();
        }

        private async Task AutoLoadBrandsAsync(List<ProductItem> items)
        {
            if (_isClosed) return;
            _brandCts?.Cancel();
            var cts = _brandCts = new CancellationTokenSource();
            var failures = 0;
            foreach (var p in items)
            {
                if (cts.IsCancellationRequested) return;
                if (p.BrandLoaded) continue;
                var ok = await LoadBrandCoreAsync(p, cts.Token);
                if (cts.IsCancellationRequested) return;
                failures = ok ? 0 : failures + 1;
                if (failures >= 3) return;
            }
        }

        private async Task<bool> LoadBrandCoreAsync(ProductItem? p, CancellationToken ct)
        {
            if (p == null) return false;
            if (p.BrandLoaded) return true;
            if (p.BrandLoading) return true;
            p.BrandLoading = true;
            p.Brand = "Đang tải...";
            try
            {
                // Trình duyệt nhúng (view cung cấp) vì HttpClient bị Amazon chặn; không có thì dùng crawler như cũ.
                string? brand;
                if (DetailProvider != null)
                {
                    var detail = await DetailProvider(p.Asin, ct);
                    brand = detail is { Brand.Length: > 0 } ? detail.Brand : null;
                    await CurrencyConverter.EnsureRatesAsync();   // cần tỷ giá để đổi giá sang USD
                    detail?.ApplyTo(p);   // giá, ngày đăng, BSR, đánh giá, ước tính bán 30 ngày
                }
                else brand = await _crawler.FetchBrandAsync(p.Asin, ct);

                if (brand != null)
                {
                    p.Brand = brand;
                    p.BrandLoaded = true;
                    p.HasBrand = true;
                    return true;
                }
                p.Brand = "Không lấy được (Amazon chặn?) - bấm để thử lại";
                return false;
            }
            catch (OperationCanceledException)
            {
                p.Brand = ProductItem.BrandWaiting;   // bị dừng giữa chừng (đổi trang): chờ lượt sau
                return false;
            }
            catch (Exception ex)
            {
                // Lỗi khác (ví dụ trình duyệt nhúng đã đóng): không để lan ra làm sập tác vụ nền.
                p.Brand = _isClosed ? ProductItem.BrandWaiting : "Không lấy được (" + ex.Message + ") - bấm để thử lại";
                return false;
            }
            finally
            {
                p.BrandLoading = false;
            }
        }


        /// <summary>Luôn hiện trang đầu, trang cuối và một trang lân cận hai bên trang hiện tại; khoảng hở là "…".</summary>
        private static IEnumerable<PageButton> BuildPageWindow(int cur, int last)
        {
            var show = new SortedSet<int> { 1, last, cur - 1, cur, cur + 1 };
            var prev = 0;
            foreach (var n in show.Where(n => n >= 1 && n <= last))
            {
                if (prev != 0 && n - prev > 1) yield return new PageButton(0, false);
                yield return new PageButton(n, n == cur);
                prev = n;
            }
        }

        [RelayCommand(CanExecute = nameof(CanGoPrev))]
        private void PrevPage() { PageIndex--; RefreshPage(); }

        [RelayCommand(CanExecute = nameof(CanGoNext))]
        private void NextPage() { PageIndex++; RefreshPage(); }

        [RelayCommand]
        private void GoToPage(int number)
        {
            if (number < 1 || number > TotalPages) return;
            PageIndex = number - 1;
            RefreshPage();
        }

        private bool CanGoPrev() => PageIndex > 0;
        private bool CanGoNext() => PageIndex < TotalPages - 1;

        private void ApplyFilters()
        {
            IEnumerable<TrendItem> q = _all;

            if (WindowFilter.Length > 0) q = q.Where(t => t.Tier == WindowFilter);
            if (StateFilter.Length > 0) q = q.Where(t => string.Equals(t.State, StateFilter, StringComparison.OrdinalIgnoreCase));
            if (TypeFilter.Length > 0) q = q.Where(t => t.Classification == TypeFilter);
            if (GtOnly) q = q.Where(t => t.GtValidated);

            var text = SearchText.Trim();
            if (text.Length > 0)
                q = q.Where(t => t.Label.Contains(text, StringComparison.OrdinalIgnoreCase)
                                 || t.Keywords.Any(k => k.Contains(text, StringComparison.OrdinalIgnoreCase)));

            q = SortMode switch
            {
                "velocity" => q.OrderByDescending(t => t.Velocity),
                "asins" => q.OrderByDescending(t => t.TotalAsins),
                _ => q
            };

            _filtered = q.ToList();
            PageIndex = 0;
            RefreshPage();
        }

        /// <summary>Cắt trang hiện tại từ danh sách đã lọc và dựng lại thanh phân trang.</summary>
        private void RefreshPage()
        {
            TotalCount = _filtered.Count;
            TotalPages = Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
            if (PageIndex >= TotalPages) PageIndex = TotalPages - 1;

            var skip = PageIndex * PageSize;
            var page = _filtered.Skip(skip).Take(PageSize).ToList();
            for (var i = 0; i < page.Count; i++) page[i].Rank = skip + i + 1;

            Trends.Clear();
            foreach (var t in page) Trends.Add(t);

            RangeText = TotalCount == 0 ? "0 kết quả" : $"{skip + 1}–{skip + page.Count} / {TotalCount}";
            BuildPageButtons();
            PrevPageCommand.NotifyCanExecuteChanged();
            NextPageCommand.NotifyCanExecuteChanged();
        }

        private void BuildPageButtons()
        {
            Pages.Clear();
            foreach (var b in BuildPageWindow(PageIndex + 1, TotalPages)) Pages.Add(b);
        }
    }

    public record PageButton(int Number, bool IsCurrent)
    {
        public string Label => Number == 0 ? "…" : Number.ToString();
        public bool IsClickable => Number != 0;
        public string CurrentTag => IsCurrent ? "Current" : "";
    }
}
