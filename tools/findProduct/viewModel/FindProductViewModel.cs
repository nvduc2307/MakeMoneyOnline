using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.reSearch.action;
using ManageLogin.tools.reSearch.model;
using ManageLogin.tools.reSearch.viewModel;

namespace ManageLogin.tools.findProduct.viewModel
{
    /// <summary>
    /// Find Product: tìm sản phẩm áo thun theo từ khóa trên Amazon (cột 1) và Etsy (cột 2), phân tích bằng AI ở cột 3.
    /// Hiển thị và cách lấy thông tin bán hàng giống các cột Amazon/Etsy của ReSearch (dùng chung model, bộ lấy brand/ngày đăng, khung phân tích).
    /// </summary>
    public partial class FindProductViewModel : ObservableObject, ManageLogin.tools.common.ISearchEtsyHost
    {
        public FindProductViewModel()
        {
            Analysis = new AnalysisState("Find Product", AiSettings);
            System.Windows.Data.CollectionViewSource.GetDefaultView(EtsyItems).Filter = o =>
                o is EtsyItem e && (EtsyDaysFilter == 0 || e.ListedDays is not int d || d <= EtsyDaysFilter) && PassesEtsy(e);
            System.Windows.Data.CollectionViewSource.GetDefaultView(Products).Filter = o => o is ProductItem p && PassesAmazon(p);
            AmazonFilters.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(AmazonFilterButtonText)); RefreshAmazonConditions(); };
            EtsyFilters.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(EtsyFilterButtonText)); RefreshEtsyConditions(); };
            _ = RefreshEtsyPricesWhenRatesReadyAsync();
            AiSettings.Saved += (_, _) =>
            {
                _ipAiUnavailable = false;   // vừa nhập key / đổi nhà cung cấp: thử lại AI
                if (AmazonHideIp) _ = CheckAmazonIpAsync(immediate: true);
                if (EtsyHideIp) _ = CheckEtsyIpAsync(immediate: true);
            };

            // Mặc định: cả hai cột chỉ lấy sản phẩm, chưa dùng AI kiểm tra bản quyền / nhãn hiệu (người dùng tự tích ô "ẩn" khi cần).
            _amazonHideIp = false;
            _etsyHideIp = false;
            // Cả hai cột mặc định lọc tiêu đề chứa "T-Shirt". Cột Etsy có thêm: bán 30 ngày ≥ 30 đơn, đăng trong vòng 100 ngày.
            AmazonFilters.Add(new FilterCondition(AmazonFilterFields, RefreshAmazonConditions) { Field = FilterFields.Title, Operator = "chứa", Value = "T-Shirt" });
            _showAmazonFilters = true;
            AddDefaultFilters(EtsyFilters, EtsyFilterFields, RefreshEtsyConditions);
            _showEtsyFilters = true;
        }

        private static void AddDefaultFilters(ObservableCollection<FilterCondition> filters, IReadOnlyList<string> fields, Action changed)
        {
            filters.Add(new FilterCondition(fields, changed) { Field = FilterFields.Title, Operator = "chứa", Value = "T-Shirt" });
            filters.Add(new FilterCondition(fields, changed) { Field = FilterFields.Sales, Operator = "≥", Value = "30" });
            filters.Add(new FilterCondition(fields, changed) { Field = FilterFields.Days, Operator = "≤", Value = "100" });
        }

        System.Windows.Input.ICommand ManageLogin.tools.common.ISearchEtsyHost.SearchEtsyByTitleCommand => SearchEtsyByTitleCommand;

        // ===== Phân tích AI (cột 3): một khung dùng chung cho sản phẩm của cả Amazon lẫn Etsy =====
        public AiSettingsViewModel AiSettings { get; } = new();
        public AnalysisState Analysis { get; }

        private Task AnalyzeWith(string platform, string title, string? keyword, Uri? url = null, string? imageUrl = null)
        {
            Analysis.PlatformName = platform;
            return Analysis.AnalyzeAsync(title, keyword, url, imageUrl);
        }

        [RelayCommand]
        private Task Analyze(object? product) => product switch
        {
            ProductItem p => AnalyzeWith("Merch Amazon", p.Title, string.IsNullOrEmpty(AmazonQuery) ? null : AmazonQuery, p.ProductUrl, p.ImageUrl),
            EtsyItem e => AnalyzeWith("Etsy", e.Title, string.IsNullOrWhiteSpace(EtsyKeyword) ? null : EtsyKeyword, e.Url, e.ImageUrl),
            _ => Task.CompletedTask
        };

        /// <summary>Tải tỷ giá rồi vẽ lại giá các dòng Etsy đã hiện (giá Etsy theo vị trí, ví dụ ₫, nên cần đổi sang USD).</summary>
        private async Task RefreshEtsyPricesWhenRatesReadyAsync()
        {
            await CurrencyConverter.EnsureRatesAsync();
            foreach (var item in EtsyItems) item.RefreshPrice();
        }

        // ===== Cột 1: sản phẩm áo thun trên Amazon (kết quả tìm kiếm) =====
        // Amazon chặn HttpClient nên trang tìm kiếm được tải trong WebView2 (FindProductView) rồi đọc lại kết quả.
        // Mỗi lần chỉ tải thêm trang Amazon khi trang đang xem cần tới, rồi nhớ lại để cắt theo "Per page".
        private const int MaxAmazonPages = 7;   // Amazon chỉ cho xem khoảng 7 trang kết quả

        private readonly MerchTrendsCrawler _crawler = new();   // chỉ dùng làm đường lấy brand dự phòng
        private readonly List<ProductItem> _productCache = new();
        private CancellationTokenSource? _productsCts;
        private int _amazonNextPage = 1;
        private int _amazonServerSize;
        private int _amazonClaimedTotal;
        private bool _amazonComplete;

        public event EventHandler<int>? AmazonSearchRequested;

        public ObservableCollection<ProductItem> Products { get; } = new();
        public ObservableCollection<PageButton> ProductPages { get; } = new();

        /// <summary>Từ khóa trong ô tìm của cột Amazon (người dùng nhập rồi Enter / bấm Tìm).</summary>
        [ObservableProperty] private string _amazonKeyword = "";

        /// <summary>Từ khóa đã tìm; null khi chưa tìm lần nào (hiện chữ hướng dẫn).</summary>
        [ObservableProperty] private string? _amazonQuery;

        [ObservableProperty] private bool _isLoadingProducts;
        [ObservableProperty] private string? _productsError;
        [ObservableProperty] private string _productsInfo = "";
        /// <summary>Vị trí giao hàng Amazon đang dùng (đọc từ trang Amazon), hiện ở header cột Amazon, ví dụ " · Giao đến: Los Angeles 90001".</summary>
        [ObservableProperty] private string _amazonLocationText = "";

        /// <summary>Vùng/tiền tệ Etsy đang dùng (đọc từ chân trang Etsy), hiện dưới header cột Etsy, ví dụ "Thị trường Etsy: United States · $ (USD)".</summary>
        [ObservableProperty] private string _etsyRegionText = "";

        [ObservableProperty] private bool _showAmazonSearchBrowser;   // hiện trình duyệt để người dùng giải CAPTCHA của trang tìm kiếm

        /// <summary>Mức cạnh tranh của từ khóa (theo tổng số kết quả Amazon báo), tô màu như ReSearch.</summary>
        [ObservableProperty] private string _competitionText = "";
        [ObservableProperty] private System.Windows.Media.Brush _competitionBrush = System.Windows.Media.Brushes.Gray;
        [ObservableProperty] private System.Windows.Media.Brush _competitionBackground = System.Windows.Media.Brushes.Transparent;

        [ObservableProperty] private int _productPageIndex;
        [ObservableProperty] private int _productPageSize = 20;
        [ObservableProperty] private int _productTotal;
        [ObservableProperty] private int _productTotalPages = 1;
        [ObservableProperty] private string _productRangeText = "";

        /// <summary>Trang tìm kiếm Amazon: "từ khóa + t-shirt" trong nhóm Clothing, Shoes &amp; Jewelry để bớt sản phẩm không phải áo.</summary>
        public string AmazonUrl(int page)
        {
            var keyword = AmazonKeyword.Trim();
            // Để trống từ khóa: tự lấy áo thun mới đăng nhất (sắp xếp theo ngày), để thấy ngay các design mới mà không cần tìm.
            var newest = keyword.Length == 0 ? "&s=date-desc-rank" : "";
            if (!keyword.Contains("shirt", StringComparison.OrdinalIgnoreCase)) keyword = (keyword + " t-shirt").Trim();
            return $"https://www.amazon.com/s?k={Uri.EscapeDataString(keyword)}&i=fashion{newest}&page={page}";
        }

        [RelayCommand]
        private void SearchAmazon()
        {
            _productsCts?.Cancel();
            _productsCts = new CancellationTokenSource();
            _brandCts?.Cancel();
            _productCache.Clear();
            Products.Clear();
            ProductPages.Clear();
            _amazonNextPage = 1;
            _amazonServerSize = 0;
            _amazonClaimedTotal = 0;
            _amazonComplete = false;
            ProductPageIndex = 0;
            ProductTotal = 0;
            ProductsInfo = "";
            ProductRangeText = "";
            CompetitionText = "";
            CompetitionBackground = System.Windows.Media.Brushes.Transparent;
            SearchKeyword = AmazonKeyword.Trim().Length > 0 ? AmazonKeyword.Trim() : null;   // ngữ cảnh "từ khóa đang nghiên cứu" của khung phân tích
            AmazonQuery = AmazonKeyword.Trim();
            _ = ShowProductPageAsync();
        }

        /// <summary>Tải lại: bỏ các trang đã nhớ rồi tìm lại từ trang 1.</summary>
        [RelayCommand]
        private void ReloadAmazon() => SearchAmazon();

        partial void OnProductPageSizeChanged(int value)
        {
            if (AmazonQuery == null) return;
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

        /// <summary>Đảm bảo cache đủ dữ liệu cho trang hiện tại (tải thêm trang Amazon nếu thiếu), rồi hiển thị trang đó.</summary>
        private Task ShowProductPageAsync()
        {
            if (AmazonQuery == null) return Task.CompletedTask;

            var need = (ProductPageIndex + 1) * ProductPageSize;
            if (_productCache.Count < need && !_amazonComplete)
            {
                IsLoadingProducts = true;
                ProductsError = null;
                AmazonSearchRequested?.Invoke(this, _amazonNextPage);   // kết quả về qua SetAmazonResults
                return Task.CompletedTask;
            }

            IsLoadingProducts = false;
            ProductTotal = _amazonComplete
                ? _productCache.Count
                : Math.Min(Math.Max(_amazonClaimedTotal, _productCache.Count), Math.Max(_amazonServerSize, 1) * MaxAmazonPages);
            ProductTotalPages = Math.Max(1, (int)Math.Ceiling(ProductTotal / (double)ProductPageSize));
            if (ProductPageIndex >= ProductTotalPages) ProductPageIndex = ProductTotalPages - 1;

            var skip = ProductPageIndex * ProductPageSize;
            var slice = _productCache.Skip(skip).Take(ProductPageSize).ToList();
            for (var i = 0; i < slice.Count; i++) slice[i].Index = skip + i + 1;

            Products.Clear();
            foreach (var p in slice) Products.Add(p);
            RefreshAmazonConditions();
            if (AmazonHideIp) _ = CheckAmazonIpAsync(immediate: true);

            var totalText = _amazonClaimedTotal > 0 ? _amazonClaimedTotal.ToString("N0") : ProductTotal.ToString();
            ProductRangeText = slice.Count == 0 ? "0 products" : $"{skip + 1}–{skip + slice.Count} / {totalText}";
            ProductsInfo = $"{totalText} products";
            var level = _amazonClaimedTotal > 0 ? AmazonDetail.CompetitionLevel(_amazonClaimedTotal) : "";
            CompetitionText = level.Length > 0 ? $" · Cạnh tranh: {level}" : "";
            CompetitionBrush = level.Length > 0 ? AmazonDetail.CompetitionBrush(level) : System.Windows.Media.Brushes.Gray;
            CompetitionBackground = level.Length > 0 ? AmazonDetail.CompetitionBackground(level) : System.Windows.Media.Brushes.Transparent;

            ProductPages.Clear();
            foreach (var b in BuildPageWindow(ProductPageIndex + 1, ProductTotalPages)) ProductPages.Add(b);
            PrevProductPageCommand.NotifyCanExecuteChanged();
            NextProductPageCommand.NotifyCanExecuteChanged();

            _ = AutoLoadBrandsAsync(slice);   // tự lấy brand, giá, ngày đăng, BSR của các dòng đang hiện, lần lượt từng dòng
            return Task.CompletedTask;
        }

        /// <summary>View gọi sau khi đọc xong một trang kết quả Amazon. items = null nghĩa là không đọc được (thường do CAPTCHA).</summary>
        public void SetAmazonResults(List<ProductItem>? items, string? total)
        {
            if (items == null || items.Count == 0)
            {
                if (_amazonNextPage > 1 && _productCache.Count > 0)
                {
                    // Hết kết quả (trang sau trang cuối không có sản phẩm): coi như đã tải đủ.
                    _amazonComplete = true;
                    _ = ShowProductPageAsync();
                    return;
                }
                IsLoadingProducts = false;
                ShowAmazonSearchBrowser = true;
                ProductsError = "Không đọc được kết quả Amazon. Nếu trang yêu cầu xác minh, hãy giải CAPTCHA bên dưới; bấm \"Tải lại\" sau khi xong.";
                return;
            }

            ShowAmazonSearchBrowser = false;
            ProductsError = null;
            if (_amazonServerSize == 0) _amazonServerSize = items.Count;
            var digits = new string((total ?? "").Where(char.IsDigit).ToArray());
            if (int.TryParse(digits, out var claimed) && claimed > 0) _amazonClaimedTotal = claimed;

            var known = _productCache.Select(p => p.Asin).ToHashSet();
            var fresh = items.Where(i => known.Add(i.Asin)).ToList();
            _productCache.AddRange(fresh);
            _amazonNextPage++;
            if (fresh.Count == 0 || _amazonNextPage > MaxAmazonPages) _amazonComplete = true;
            _ = ShowProductPageAsync();
        }

        // ===== Lọc nhiều điều kiện (các điều kiện kết hợp theo "và") trên các sản phẩm đang hiển thị =====
        public ObservableCollection<FilterCondition> AmazonFilters { get; } = new();
        public ObservableCollection<FilterCondition> EtsyFilters { get; } = new();

        private static readonly string[] AmazonFilterFields = { FilterFields.Days, FilterFields.Sales, FilterFields.Price, FilterFields.Rank, FilterFields.Reviews, FilterFields.Level, FilterFields.Brand, FilterFields.Title };
        private static readonly string[] EtsyFilterFields = { FilterFields.Days, FilterFields.Sales, FilterFields.Price, FilterFields.Reviews, FilterFields.Level, FilterFields.Shop, FilterFields.Title };

        // ===== Ô tích "Ẩn bản quyền / TM": AI kiểm tra từng sản phẩm của trang đang xem =====
        // Mỗi trang gửi AI (cùng nhà cung cấp/key với khung phân tích) title kèm brand hoặc shop của các sản phẩm chưa kiểm tra, AI trả về
        // AN TOÀN / NGHI NGỜ / VI PHẠM cho từng sản phẩm. Kết quả được nhớ theo sản phẩm; sản phẩm NGHI NGỜ và VI PHẠM bị ẩn.
        // AI không có internet nên chỉ dựa vào hiểu biết chung. Chưa có API key hoặc AI lỗi thì tạm dùng danh sách từ khóa dựng sẵn (IpTerms).
        private sealed record IpVerdict(bool Flagged, string Level, string Reason, bool HadBrand);
        private sealed record IpTarget(string Key, string Title, string? Extra, bool HasBrand);
        private sealed class IpRun { public bool Running; public bool Dirty; public CancellationTokenSource? Delay; }

        private const int IpBatchSize = 30;
        private readonly Dictionary<string, IpVerdict> _ipVerdicts = new();
        private readonly IpRun _amazonIpRun = new();
        private readonly IpRun _etsyIpRun = new();
        private int _ipChecking;
        private bool _ipAiUnavailable;

        [ObservableProperty] private bool _amazonHideIp;
        [ObservableProperty] private bool _etsyHideIp;
        [ObservableProperty] private string _amazonIpText = "Ẩn bản quyền / TM (AI)";
        [ObservableProperty] private string _etsyIpText = "Ẩn bản quyền / TM (AI)";

        partial void OnAmazonHideIpChanged(bool value)
        {
            if (value) { _ipAiUnavailable = false; _ = CheckAmazonIpAsync(immediate: true); }
            RefreshAmazonConditions();
        }

        partial void OnEtsyHideIpChanged(bool value)
        {
            if (value) { _ipAiUnavailable = false; _ = CheckEtsyIpAsync(immediate: true); }
            RefreshEtsyConditions();
        }

        private bool IsFlagged(string key, string title, string? brand)
        {
            if (_ipVerdicts.TryGetValue(key, out var verdict)) return verdict.Flagged;
            return _ipAiUnavailable && (IpTerms.IsMatch(title) || (brand != null && IpTerms.IsMatch(brand)));   // dự phòng khi không dùng được AI
        }

        private bool IsFlagged(ProductItem p) => IsFlagged("A:" + p.Asin, p.Title, p.HasBrand ? p.Brand : null);
        private bool IsFlagged(EtsyItem e) => IsFlagged("E:" + e.Id, e.Title, null);

        private string IpText(bool on, int hidden) =>
            !on ? "Ẩn bản quyền / TM (AI)"
            : _ipAiUnavailable ? $"Ẩn bản quyền / TM (từ khóa) · ẩn {hidden}"
            : _ipChecking > 0 ? $"Ẩn bản quyền / TM · AI đang kiểm tra… (ẩn {hidden})"
            : $"Ẩn bản quyền / TM (AI) · ẩn {hidden}";

        private bool NeedsIpCheck(string key, bool hasBrand) =>
            !_ipVerdicts.TryGetValue(key, out var verdict) || (!verdict.HadBrand && hasBrand);   // kiểm tra lại khi vừa có brand

        private Task CheckAmazonIpAsync(bool immediate) => CheckIpAsync(_amazonIpRun, () => AmazonHideIp,
            () => Products.Where(p => NeedsIpCheck("A:" + p.Asin, p.HasBrand))
                          .Select(p => new IpTarget("A:" + p.Asin, p.Title, p.HasBrand ? "Brand: " + p.Brand : null, p.HasBrand)).ToList(),
            RefreshAmazonConditions, immediate);

        private Task CheckEtsyIpAsync(bool immediate) => CheckIpAsync(_etsyIpRun, () => EtsyHideIp,
            () => EtsyItems.Where(e => NeedsIpCheck("E:" + e.Id, true))
                           .Select(e => new IpTarget("E:" + e.Id, e.Title, string.IsNullOrWhiteSpace(e.Shop) ? null : "Shop: " + e.Shop, true)).ToList(),
            RefreshEtsyConditions, immediate);

        /// <summary>Kiểm tra bản quyền các sản phẩm chưa kiểm tra của một cột. immediate = false: chờ vài giây cho dữ liệu chi tiết (brand) về hết đợt rồi mới gọi AI.</summary>
        private async Task CheckIpAsync(IpRun run, Func<bool> isOn, Func<List<IpTarget>> getTargets, Action refresh, bool immediate)
        {
            if (!isOn()) return;
            run.Delay?.Cancel();
            if (!immediate)
            {
                var delay = run.Delay = new CancellationTokenSource();
                try { await Task.Delay(4000, delay.Token); }
                catch (OperationCanceledException) { return; }
            }
            if (run.Running) { run.Dirty = true; return; }

            run.Running = true;
            try
            {
                do
                {
                    run.Dirty = false;
                    if (!isOn() || _ipAiUnavailable) break;
                    var targets = getTargets();
                    if (targets.Count == 0) break;

                    _ipChecking++;
                    refresh();
                    try { await EvaluateIpAsync(targets); }
                    finally { _ipChecking--; }
                    refresh();
                } while (run.Dirty);
            }
            finally { run.Running = false; }
        }

        private async Task EvaluateIpAsync(List<IpTarget> targets)
        {
            if (!AiSettings.HasKey)
            {
                _ipAiUnavailable = true;
                SetIpMessage("Chưa có API key AI để kiểm tra bản quyền: bấm nút ⚙ ở khung phân tích để nhập. Tạm dùng danh sách từ khóa dựng sẵn.");
                return;
            }

            try
            {
                var applied = 0;
                for (var offset = 0; offset < targets.Count; offset += IpBatchSize)
                {
                    var batch = targets.Skip(offset).Take(IpBatchSize).ToList();
                    var text = await AiClient.GenerateAsync(AiSettings.Provider, AiSettings.ApiKey, AiSettings.Model, BuildIpPrompt(batch));
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                                 text, @"^\s*(\d+)\s*\|\s*([^|]+?)\s*\|\s*(.+?)\s*$", System.Text.RegularExpressions.RegexOptions.Multiline))
                    {
                        var index = int.Parse(m.Groups[1].Value) - 1;
                        if (index < 0 || index >= batch.Count) continue;
                        var level = m.Groups[2].Value.Trim().ToUpperInvariant();
                        var flagged = level.Contains("VI PH") || level.Contains("NGHI");
                        _ipVerdicts[batch[index].Key] = new IpVerdict(flagged, level, m.Groups[3].Value.Trim(), batch[index].HasBrand);
                        applied++;
                    }
                }
                if (applied == 0) throw new InvalidOperationException("AI không trả về kết quả đọc được");
            }
            catch (Exception ex)
            {
                _ipAiUnavailable = true;
                SetIpMessage("Kiểm tra bản quyền bằng AI thất bại: " + ex.Message + ". Tạm dùng danh sách từ khóa dựng sẵn.");
            }
        }

        private void SetIpMessage(string message)
        {
            if (AmazonHideIp) ProductsError = message;
            if (EtsyHideIp) EtsyError = message;
        }

        private static string BuildIpPrompt(List<IpTarget> targets)
        {
            var list = new System.Text.StringBuilder();
            for (var i = 0; i < targets.Count; i++)
            {
                var title = targets[i].Title.Length > 220 ? targets[i].Title[..220] : targets[i].Title;
                list.AppendLine($"{i + 1}. {title}" + (targets[i].Extra != null ? $" | {targets[i].Extra}" : ""));
            }

            return $@"Bạn là chuyên gia về bản quyền (copyright) và nhãn hiệu (trademark) của Mỹ cho áo thun print-on-demand (Amazon Merch on Demand, Etsy).
Hãy kiểm tra từng sản phẩm bên dưới (title, kèm brand hoặc shop nếu có) xem có chứa yếu tố có thể vi phạm bản quyền hoặc nhãn hiệu của người khác không: tên thương hiệu hoặc nhãn hiệu; nhân vật, phim, series, game, anime, truyện; ca sĩ, ban nhạc, người nổi tiếng, vận động viên; đội và giải thể thao; slogan hoặc cụm từ đã đăng ký nhãn hiệu; ký hiệu ®, ™, ©; cụm như ""officially licensed"".
Không coi là vi phạm: từ thông thường, chủ đề chung chung (mèo, chó, mẹ, bóng chày, giáng sinh...), phong cách chung, và tên hãng áo trơn (Comfort Colors, Gildan, Bella Canvas...) khi chỉ nói về chất liệu áo mà không có yếu tố nào khác.
Chỉ dựa trên hiểu biết chắc chắn của bạn; bạn KHÔNG có truy cập internet. Không chắc thì chọn NGHI NGỜ; không bịa tên chủ sở hữu hay nhãn hiệu.

Danh sách sản phẩm:
{list}
Trả lời mỗi sản phẩm đúng một dòng theo định dạng: số thứ tự|MỨC|yếu tố vi phạm hoặc lý do ngắn bằng tiếng Việt (tối đa 15 từ)
MỨC chỉ được là một trong: AN TOÀN, NGHI NGỜ, VI PHẠM. Không thêm bất kỳ chữ nào khác ngoài các dòng đó.";
        }

        [ObservableProperty] private bool _showAmazonFilters;
        [ObservableProperty] private bool _showEtsyFilters;
        [ObservableProperty] private string _amazonFilterInfo = "";
        [ObservableProperty] private string _etsyFilterInfo = "";

        public string AmazonFilterButtonText => AmazonFilters.Count == 0 ? "Lọc" : $"Lọc ({AmazonFilters.Count})";
        public string EtsyFilterButtonText => EtsyFilters.Count == 0 ? "Lọc" : $"Lọc ({EtsyFilters.Count})";

        [RelayCommand]
        private void ToggleAmazonFilters()
        {
            if (!ShowAmazonFilters && AmazonFilters.Count == 0) AmazonFilters.Add(new FilterCondition(AmazonFilterFields, RefreshAmazonConditions));
            ShowAmazonFilters = !ShowAmazonFilters;
        }

        [RelayCommand]
        private void ToggleEtsyFilters()
        {
            if (!ShowEtsyFilters && EtsyFilters.Count == 0) EtsyFilters.Add(new FilterCondition(EtsyFilterFields, RefreshEtsyConditions));
            ShowEtsyFilters = !ShowEtsyFilters;
        }

        [RelayCommand] private void AddAmazonFilter() => AmazonFilters.Add(new FilterCondition(AmazonFilterFields, RefreshAmazonConditions));
        [RelayCommand] private void AddEtsyFilter() => EtsyFilters.Add(new FilterCondition(EtsyFilterFields, RefreshEtsyConditions));
        [RelayCommand] private void ClearAmazonFilters() => AmazonFilters.Clear();
        [RelayCommand] private void ClearEtsyFilters() => EtsyFilters.Clear();

        /// <summary>Nút xóa ở cuối mỗi dòng điều kiện (dùng chung cho cả hai cột).</summary>
        [RelayCommand]
        private void RemoveFilter(FilterCondition? condition)
        {
            if (condition == null) return;
            if (!AmazonFilters.Remove(condition)) EtsyFilters.Remove(condition);
        }

        // ----- Lọc trên các sản phẩm đang hiển thị ở trang hiện tại -----
        // Chi tiết (ngày đăng, BSR, bán 30 ngày...) chỉ có sau khi từng sản phẩm của trang được lấy (lần lượt, nền), nên danh sách tự lọc lại
        // mỗi khi có thêm dữ liệu. Sản phẩm đang chờ tải chi tiết thì tạm hiện; tải xong mà không có dữ liệu cho điều kiện thì bị ẩn.
        // Không tải thêm trang hay chi tiết nào ngoài trang đang xem, nên lọc không tốn thêm thời gian.
        private bool AmazonFilterActive => AmazonFilters.Count > 0;
        private bool EtsyFilterActive => EtsyFilters.Count > 0;

        /// <summary>Mức cạnh tranh của từ khóa Amazon (0 Thấp, 1 Trung bình, 2 Cao) theo tổng số kết quả; null khi chưa biết.</summary>
        private int? AmazonLevelIndex => _amazonClaimedTotal > 0
            ? Array.IndexOf(FilterFields.LevelValues, AmazonDetail.CompetitionLevel(_amazonClaimedTotal)) : null;

        /// <summary>Mức cạnh tranh của từ khóa Etsy; null khi Etsy không báo tổng số (ví dụ khi sắp xếp mới nhất).</summary>
        private int? EtsyLevelIndex
        {
            get
            {
                var total = ParseEtsyTotal(_etsyTotalText, out _);
                return total > 0 ? Array.IndexOf(FilterFields.LevelValues, AmazonDetail.EtsyCompetitionLevel(total)) : null;
            }
        }

        /// <summary>Gọi khi đổi điều kiện hoặc khi có thêm dữ liệu chi tiết của một sản phẩm.</summary>
        public void RefreshAmazonConditions()
        {
            System.Windows.Data.CollectionViewSource.GetDefaultView(Products).Refresh();
            AmazonIpText = IpText(AmazonHideIp, AmazonHideIp ? Products.Count(IsFlagged) : 0);
            AmazonFilterInfo = AmazonFilters.Count == 0 && !AmazonHideIp ? "" : $"Hiện {Products.Count(PassesAmazon)}/{Products.Count} sản phẩm ở trang này";
        }

        public void RefreshEtsyConditions()
        {
            System.Windows.Data.CollectionViewSource.GetDefaultView(EtsyItems).Refresh();
            EtsyIpText = IpText(EtsyHideIp, EtsyHideIp ? EtsyItems.Count(IsFlagged) : 0);
            EtsyFilterInfo = EtsyFilters.Count == 0 && !EtsyHideIp ? "" : $"Hiện {EtsyItems.Count(PassesEtsy)}/{EtsyItems.Count} sản phẩm ở trang này";
        }

        // Amazon: chi tiết (ngày đăng, BSR, bán 30 ngày...) chưa tải xong thì DetailLine còn trống; tải lỗi thì brand ghi "Không lấy được".
        private static bool IsPending(ProductItem p) => p.DetailLine.Length == 0 && !p.Brand.StartsWith("Không lấy được", StringComparison.Ordinal);

        // Etsy: chi tiết chưa tải xong thì DetailLine còn là "Đang lấy thông tin bán hàng...".
        private static bool IsPending(EtsyItem e) => e.DetailLine.StartsWith("Đang", StringComparison.Ordinal);

        private bool PassesAmazon(ProductItem p)
        {
            if (AmazonHideIp && IsFlagged(p)) return false;
            var pending = IsPending(p);
            return AmazonFilters.All(c => c.Field switch
            {
                FilterFields.Days => c.MatchesNumber(p.ListedDays, pending),
                FilterFields.Sales => c.MatchesNumber(p.Est30, pending),
                FilterFields.Price => c.MatchesNumber(ParsePrice(p.PriceText), pending),
                FilterFields.Rank => c.MatchesNumber(p.Bsr, pending),
                FilterFields.Reviews => c.MatchesNumber(p.Ratings, pending),
                FilterFields.Level => c.MatchesLevel(AmazonLevelIndex),
                FilterFields.Brand => c.MatchesText(p.HasBrand ? p.Brand : null, pending),
                _ => c.MatchesText(p.Title, pending),
            });
        }

        private bool PassesEtsy(EtsyItem e)
        {
            if (EtsyHideIp && IsFlagged(e)) return false;
            var pending = IsPending(e);
            return EtsyFilters.All(c => c.Field switch
            {
                FilterFields.Days => c.MatchesNumber(e.ListedDays, pending),
                FilterFields.Sales => c.MatchesNumber(e.Est30, pending),
                FilterFields.Price => c.MatchesNumber(ParsePrice(e.PriceText), pending),
                FilterFields.Reviews => c.MatchesNumber(e.Reviews, pending),
                FilterFields.Level => c.MatchesLevel(EtsyLevelIndex),
                FilterFields.Shop => c.MatchesText(e.Shop, pending),
                _ => c.MatchesText(e.Title, pending),
            });
        }

        /// <summary>Lấy số đầu tiên trong chuỗi giá ("$14.34", "~$26.22 · Ad"); null nếu chưa có giá.</summary>
        private static double? ParsePrice(string? text)
        {
            var m = System.Text.RegularExpressions.Regex.Match(text ?? "", @"\d[\d,]*(?:\.\d+)?");
            return m.Success && double.TryParse(m.Value.Replace(",", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
        }

        // ===== Brand / giá / ngày đăng của sản phẩm Amazon (giống ReSearch) =====
                /// <summary>Lấy brand của một listing khi người dùng bấm vào dòng (thử lại thủ công khi tự động không lấy được).</summary>
        [RelayCommand]
        private Task LoadBrandAsync(ProductItem? p) => LoadBrandCoreAsync(p, CancellationToken.None);

        private CancellationTokenSource? _brandCts;

        /// <summary>Nút cạnh dòng Brand: phân tích tên brand (rủi ro bản quyền/nhãn hiệu...) ở khung phân tích của cột Merch Amazon.</summary>
        [RelayCommand]
        private Task AnalyzeBrand(ProductItem? p) =>
            p is { HasBrand: true } ? AnalyzeWith("Merch Amazon", p.Brand, SearchKeyword) : Task.CompletedTask;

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
                p.RankLine = "";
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
                    RefreshAmazonConditions();
                    if (AmazonHideIp) _ = CheckAmazonIpAsync(immediate: false);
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

        // ===== Cột 2: sản phẩm áo thun trên Etsy (giống ReSearch) =====
                public event EventHandler? EtsySearchRequested;

        public ObservableCollection<EtsyItem> EtsyItems { get; } = new();
        public ObservableCollection<PageButton> EtsyPages { get; } = new();

        [ObservableProperty] private string? _searchKeyword;

        /// <summary>Từ khóa đã tìm trên Etsy; null khi chưa tìm lần nào (hiện chữ hướng dẫn).</summary>
        [ObservableProperty] private string? _etsyQuery;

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
                // Để trống từ khóa: tự lấy áo thun mới đăng nhất (sắp xếp theo ngày đăng).
                var newest = keyword.Length == 0 ? "&order=date_desc" : "";
                if (!keyword.Contains("shirt", StringComparison.OrdinalIgnoreCase)) keyword = (keyword + " t-shirt").Trim();
                return $"https://www.etsy.com/search?q={Uri.EscapeDataString(keyword)}{newest}&ship_to=US&page={_etsyFetching}";   // ship_to=US: chỉ listing giao được đến Mỹ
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
        [ObservableProperty] private int _etsyDaysFilter = 0;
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
            if (EtsyQuery == null) return;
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
            EtsyPage = 1;
            EtsyQuery = EtsyKeyword.Trim();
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
            // Số trang tối thiểu theo số listing đã tải (một trang Etsy thường có ~65 listing = nhiều trang của app). Khi Etsy không báo tổng số
            // (ví dụ sắp xếp mới nhất) hoặc báo "1,000+", còn thêm một trang nữa để bấm tới thì app tải tiếp trang Etsy kế.
            var loadedCount = _etsyServerPages.Values.Sum(page => page.Count);   // tổng listing đã tải (mọi trang Etsy)
            var loadedPages = (int)Math.Ceiling(loadedCount / (double)EtsyPageSize);
            var mayHaveMore = totalNumber == 0 || isLowerBound;
            EtsyTotalPages = Math.Min(maxPages, Math.Max(
                totalNumber > 0 ? (int)Math.Ceiling(totalNumber / (double)EtsyPageSize) : 1,
                Math.Max(loadedPages + (mayHaveMore ? 1 : 0), EtsyPage + (more ? 1 : 0))));

            EtsyInfo = $"{_etsyTotalText ?? (loadedCount + "+")} products";   // sắp xếp mới nhất thì Etsy không báo tổng: ghi số đã thấy kèm dấu +
            var etsyLevel = totalNumber > 0 ? AmazonDetail.EtsyCompetitionLevel(totalNumber) : "";
            EtsyCompetitionText = etsyLevel.Length > 0 ? $" · Cạnh tranh: {etsyLevel}" : "";
            EtsyCompetitionBrush = etsyLevel.Length > 0 ? AmazonDetail.CompetitionBrush(etsyLevel) : System.Windows.Media.Brushes.Gray;
            EtsyCompetitionBackground = etsyLevel.Length > 0 ? AmazonDetail.CompetitionBackground(etsyLevel) : System.Windows.Media.Brushes.Transparent;
            // Cùng định dạng với cột 2: "1–20 / 786".
            EtsyPageInfo = slice.Count == 0 ? "0 products" : $"{slice[0].Index}–{slice[^1].Index} / {_etsyTotalText ?? (loadedCount + "+")}";
            EtsyPages.Clear();
            foreach (var b in BuildPageWindow(EtsyPage, EtsyTotalPages)) EtsyPages.Add(b);
            PrevEtsyPageCommand.NotifyCanExecuteChanged();
            NextEtsyPageCommand.NotifyCanExecuteChanged();
            RefreshEtsyConditions();
            if (EtsyHideIp) _ = CheckEtsyIpAsync(immediate: true);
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

    }
}
