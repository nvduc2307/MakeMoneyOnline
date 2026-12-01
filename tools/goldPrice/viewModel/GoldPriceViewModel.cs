using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.goldPrice.action;
using ManageLogin.tools.goldPrice.model;

namespace ManageLogin.tools.goldPrice.viewModel
{
    /// <summary>
    /// Trạng thái cửa sổ Giá vàng: thẻ giá thế giới, bảng giá trong nước theo thương hiệu, chart của loại vàng đang chọn
    /// theo kỳ Ngày/Tuần/Tháng/Năm. Tự làm mới mỗi 5 phút khi đang bật.
    /// </summary>
    public partial class GoldPriceViewModel : ObservableObject, IDisposable
    {
        private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
        private static readonly TimeSpan AutoRefreshInterval = TimeSpan.FromMinutes(5);

        private readonly GoldPriceService _service = new();
        private readonly DispatcherTimer _timer;
        private readonly Dictionary<string, GoldQuoteRow> _rowsById = new();
        private CancellationTokenSource? _refreshCts;
        private CancellationTokenSource? _chartCts;
        private int _chartVersion;
        private GoldPriceService.Snapshot? _snapshot;
        private ChartData _chart = ChartData.Empty;

        public GoldPriceViewModel()
        {
            QuotesView = CollectionViewSource.GetDefaultView(Quotes);
            QuotesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(GoldQuoteRow.Brand)));
            Quotes.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoQuotes));

            RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
            SelectWorldCommand = new RelayCommand(() => SelectedProduct = GoldProduct.World);

            _timer = new DispatcherTimer { Interval = AutoRefreshInterval };
            _timer.Tick += (_, _) => _ = RefreshAsync();
            _timer.IsEnabled = AutoRefresh;
        }

        public ObservableCollection<GoldQuoteRow> Quotes { get; } = new();

        /// <summary>Bảng giá trong nước, nhóm theo thương hiệu.</summary>
        public ICollectionView QuotesView { get; }

        public IReadOnlyList<ChartRangeOption> Ranges => ChartRanges.All;

        public AsyncRelayCommand RefreshCommand { get; }
        public RelayCommand SelectWorldCommand { get; }

        /// <summary>Dữ liệu chart hiện tại. View nghe PropertyChanged của thuộc tính này để vẽ lại.</summary>
        public ChartData Chart
        {
            get => _chart;
            private set { _chart = value; OnPropertyChanged(); }
        }

        public bool IsWorldSelected => SelectedProduct.IsWorld;

        [ObservableProperty]
        private ChartRangeOption _selectedRange = ChartRanges.All[0];

        /// <summary>Dòng đang chọn trong bảng giá trong nước (null khi đang xem giá thế giới).</summary>
        [ObservableProperty]
        private GoldQuoteRow? _selectedQuote;

        [ObservableProperty]
        private GoldProduct _selectedProduct = GoldProduct.World;

        [ObservableProperty]
        private bool _isBusy;

        [ObservableProperty]
        private bool _isChartBusy;

        [ObservableProperty]
        private bool _autoRefresh = true;

        [ObservableProperty]
        private string _status = "Đang tải giá...";

        [ObservableProperty]
        private string? _error;

        // ── Thẻ giá thế giới ──
        [ObservableProperty]
        private string _worldPriceText = "—";

        [ObservableProperty]
        private string _worldVndText = string.Empty;

        [ObservableProperty]
        private string _worldTimeText = string.Empty;

        // ── Đầu khung chart ──
        [ObservableProperty]
        private string _titleText = GoldProduct.World.Name;

        [ObservableProperty]
        private string _subtitleText = string.Empty;

        [ObservableProperty]
        private string _buyLabel = string.Empty;

        [ObservableProperty]
        private string _buyText = string.Empty;

        [ObservableProperty]
        private string _sellLabel = string.Empty;

        [ObservableProperty]
        private string _sellText = string.Empty;

        // ── Thống kê dưới chart ──
        [ObservableProperty]
        private string _highText = "—";

        [ObservableProperty]
        private string _lowText = "—";

        [ObservableProperty]
        private string _changeText = "—";

        [ObservableProperty]
        private bool? _isUp;

        [ObservableProperty]
        private string _sourceNote = string.Empty;

        /// <summary>Dòng nhắc giữa chart khi chưa đủ dữ liệu hoặc tải lỗi; rỗng thì ẩn.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasChartHint))]
        private string _chartHint = string.Empty;

        public bool HasChartHint => !string.IsNullOrEmpty(ChartHint);

        public bool HasNoQuotes => Quotes.Count == 0;

        /// <summary>Chữ hiện giữa bảng giá trong nước khi chưa có dòng nào.</summary>
        [ObservableProperty]
        private string _quotesHint = "Đang tải bảng giá trong nước...";

        partial void OnIsBusyChanged(bool value) => RefreshCommand.NotifyCanExecuteChanged();

        partial void OnAutoRefreshChanged(bool value) => _timer.IsEnabled = value;

        // Đổi khung xem không cần tải lại: view nghe SelectedRange để đặt lại phần đang xem trên dữ liệu đã có.

        partial void OnSelectedQuoteChanged(GoldQuoteRow? value)
        {
            if (value != null) SelectedProduct = value.Product;
        }

        partial void OnSelectedProductChanged(GoldProduct value)
        {
            if (value.IsWorld) SelectedQuote = null;
            OnPropertyChanged(nameof(IsWorldSelected));
            UpdateHeader();
            _ = LoadChartAsync();
        }

        public Task InitializeAsync() => RefreshAsync();

        private async Task RefreshAsync()
        {
            if (IsBusy) return;
            IsBusy = true;
            _refreshCts?.Cancel();
            var cts = _refreshCts = new CancellationTokenSource();
            try
            {
                var snapshot = await _service.RefreshAsync(cts.Token);
                _snapshot = snapshot;
                ApplySnapshot(snapshot);
                Status = $"Cập nhật lúc {snapshot.FetchedAt:HH:mm:ss dd/MM/yyyy}" + (AutoRefresh ? " · tự làm mới mỗi 5 phút" : string.Empty);
                Error = snapshot.Errors.Count == 0 ? null : "Không lấy được giá từ: " + string.Join(" · ", snapshot.Errors);
                QuotesHint = "Chưa lấy được giá trong nước. Bấm \"Làm mới\" để thử lại.";
                UpdateHeader();
                await LoadChartAsync();
            }
            catch (OperationCanceledException)
            {
                // cửa sổ đóng hoặc có lần làm mới mới hơn
            }
            catch (Exception ex)
            {
                Error = "Không tải được giá vàng: " + ex.Message;
            }
            finally
            {
                if (ReferenceEquals(_refreshCts, cts)) IsBusy = false;
            }
        }

        private void ApplySnapshot(GoldPriceService.Snapshot snapshot)
        {
            if (snapshot.Spot is { } spot)
            {
                WorldPriceText = spot.UsdPerOunce.ToString("N1", Vi) + " USD/oz";
                WorldVndText = snapshot.VndPerUsd is { } rate
                    ? $"≈ {GoldQuoteRow.FormatMillions(GoldUnits.UsdPerOunceToVndPerLuong(spot.UsdPerOunce, rate))} triệu đồng/lượng · tỷ giá {rate.ToString("N0", Vi)}"
                    : "Chưa có tỷ giá USD/VND để quy đổi";
                WorldTimeText = $"Giá spot lúc {spot.AsOf.ToLocalTime():HH:mm dd/MM}";
            }

            // Cập nhật dòng có sẵn, thêm dòng mới, giữ nguyên thứ tự nguồn trả về.
            var seen = new HashSet<string>();
            foreach (var quote in snapshot.Domestic)
            {
                seen.Add(quote.Product.Id);
                var previous = GoldPriceService.GetPreviousDaySell(quote.Product.Id);
                if (_rowsById.TryGetValue(quote.Product.Id, out var row))
                {
                    row.Update(quote, previous);
                }
                else
                {
                    row = new GoldQuoteRow(quote, previous);
                    _rowsById[quote.Product.Id] = row;
                    Quotes.Add(row);
                }
            }

            foreach (var gone in _rowsById.Keys.Where(id => !seen.Contains(id)).ToList())
            {
                Quotes.Remove(_rowsById[gone]);
                _rowsById.Remove(gone);
            }

            // Giữ thứ tự nhóm SJC → PNJ → BTMC như service trả về, kể cả khi một nguồn lần đầu lỗi rồi lần sau mới có dòng.
            // Dùng Move thay vì xóa/thêm lại để dòng đang chọn không bị bỏ chọn.
            var desired = snapshot.Domestic.Select(q => _rowsById[q.Product.Id]).Distinct().ToList();
            for (int i = 0; i < desired.Count; i++)
            {
                var current = Quotes.IndexOf(desired[i]);
                if (current != i) Quotes.Move(current, i);
            }
        }

        private void UpdateHeader()
        {
            var product = SelectedProduct;
            TitleText = product.Name;

            if (product.IsWorld)
            {
                SubtitleText = _snapshot?.Spot is { } spot ? $"Giá spot lúc {spot.AsOf.ToLocalTime():HH:mm dd/MM/yyyy}" : string.Empty;
                BuyLabel = "Giá (USD/oz)";
                BuyText = _snapshot?.Spot is { } s ? s.UsdPerOunce.ToString("N1", Vi) : "—";
                SellLabel = "Quy đổi (triệu đồng/lượng)";
                SellText = _snapshot?.Spot is { } s2 && _snapshot.VndPerUsd is { } rate
                    ? GoldQuoteRow.FormatMillions(GoldUnits.UsdPerOunceToVndPerLuong(s2.UsdPerOunce, rate))
                    : "—";
                return;
            }

            var quote = _rowsById.TryGetValue(product.Id, out var row) ? row.Quote : null;
            SubtitleText = quote != null ? $"{product.Brand} · cập nhật {quote.UpdatedAt.ToLocalTime():HH:mm dd/MM/yyyy}" : product.Brand;
            BuyLabel = "Mua vào (triệu đồng/lượng)";
            BuyText = quote != null ? GoldQuoteRow.FormatMillions(quote.Buy) : "—";
            SellLabel = "Bán ra (triệu đồng/lượng)";
            SellText = quote != null ? GoldQuoteRow.FormatMillions(quote.Sell) : "—";
        }

        private async Task LoadChartAsync()
        {
            var product = SelectedProduct;
            var version = ++_chartVersion;
            _chartCts?.Cancel();
            var cts = _chartCts = new CancellationTokenSource();
            IsChartBusy = true;
            try
            {
                var data = await _service.GetChartAsync(product, cts.Token);
                if (version != _chartVersion) return;
                ChartProduct = product;
                Chart = data;
                SourceNote = data.SourceNote;
                ChartHint = BuildHint(data, product);
            }
            catch (OperationCanceledException)
            {
                // người dùng đã chọn loại vàng khác
            }
            catch (Exception ex)
            {
                if (version != _chartVersion) return;
                ChartProduct = product;
                Chart = ChartData.Empty;
                UpdateVisibleStats(DateTimeOffset.MinValue, DateTimeOffset.MaxValue);
                ChartHint = "Không tải được dữ liệu chart: " + ex.Message;
            }
            finally
            {
                if (version == _chartVersion) IsChartBusy = false;
            }
        }

        /// <summary>Loại vàng của dữ liệu chart hiện tại (có thể khác SelectedProduct trong lúc đang tải loại mới).</summary>
        public GoldProduct ChartProduct { get; private set; } = GoldProduct.World;

        /// <summary>
        /// Tính cao nhất / thấp nhất / thay đổi trên phần chart đang xem. View gọi mỗi khi người dùng đổi khung, kéo hoặc phóng to.
        /// </summary>
        public void UpdateVisibleStats(DateTimeOffset from, DateTimeOffset to)
        {
            var points = Chart.Points;
            var values = new List<double>();

            // Giá trong nước giữ nguyên tới lần đổi sau: mức giá đang có hiệu lực ở mép trái cũng thuộc phần đang xem.
            if (Chart.IsStep)
            {
                var before = points.LastOrDefault(p => p.Time < from && p.Sell.HasValue);
                if (before.Sell.HasValue) values.Add(before.Sell.Value);
            }
            foreach (var p in points)
                if (p.Sell.HasValue && p.Time >= from && p.Time <= to) values.Add(p.Sell.Value);

            if (values.Count == 0)
            {
                HighText = LowText = ChangeText = "—";
                IsUp = null;
                return;
            }

            var product = ChartProduct;
            HighText = FormatValue(values.Max(), product);
            LowText = FormatValue(values.Min(), product);

            var change = values[^1] - values[0];
            var percent = values[0] != 0 ? change / values[0] * 100 : 0;
            var sign = change > 0 ? "+" : change < 0 ? "−" : string.Empty;
            ChangeText = $"{sign}{FormatValue(Math.Abs(change), product)} ({sign}{Math.Abs(percent).ToString("N2", Vi)}%)";
            IsUp = change > 0 ? true : change < 0 ? false : null;
        }

        private static string BuildHint(ChartData data, GoldProduct product)
        {
            if (!product.IsWorld && data.RecordedCount <= 1)
                return product.Brand == VnAppMobGoldSource.Brand
                    ? "Chưa tải được lịch sử giá SJC từ VNAppMob. Bấm \"Làm mới\" để thử lại."
                    : "Lịch sử giá trong nước do app tự lưu mỗi khi giá đổi (trong lúc cửa sổ Giá vàng đang mở), "
                      + "nên chart sẽ dày dần theo thời gian.";
            return data.Points.Count == 0 ? "Chưa có dữ liệu." : string.Empty;
        }

        /// <summary>Thế giới: USD/oz một chữ số lẻ. Trong nước: triệu đồng/lượng.</summary>
        private static string FormatValue(double value, GoldProduct product) =>
            product.IsWorld ? value.ToString("N1", Vi) + " USD" : GoldQuoteRow.FormatMillions(value) + " triệu";

        public void Dispose()
        {
            _timer.Stop();
            _refreshCts?.Cancel();
            _chartCts?.Cancel();
        }
    }
}
