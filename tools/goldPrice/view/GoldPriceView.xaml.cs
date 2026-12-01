using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ManageLogin.tools.goldPrice.model;
using ManageLogin.tools.goldPrice.viewModel;
using SP = ScottPlot;

namespace ManageLogin.tools.goldPrice.view
{
    /// <summary>
    /// Cửa sổ Giá vàng. ViewModel giữ dữ liệu; code-behind vẽ chart bằng ScottPlot (control này không bind dữ liệu được),
    /// và tự xử lý chuột: lăn để phóng to/thu nhỏ theo trục thời gian, kéo để xem các ngày trước, nhấp đúp để về khung đã chọn,
    /// rê chuột để đọc giá. Trục giá luôn co giãn theo phần đang xem.
    /// </summary>
    public partial class GoldPriceView : Window
    {
        private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
        private static readonly SP.Color SellColor = SP.Color.FromHex("#2563EB");
        private static readonly SP.Color BuyColor = SP.Color.FromHex("#D97706");
        private static readonly SP.Color GridColor = SP.Color.FromHex("#E5E7EB");
        private static readonly SP.Color AxisTextColor = SP.Color.FromHex("#6B7280");
        private static readonly Brush HintBrush = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));
        private static readonly Brush HoverBrush = new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51));

        private const string MouseHint = "Lăn chuột để phóng to · kéo để xem ngày trước · nhấp đúp để đặt lại";

        private readonly GoldPriceViewModel _vm = new();

        // Dữ liệu đang vẽ: trục X là ngày dạng OADate (đơn vị = 1 ngày).
        private IReadOnlyList<GoldPricePoint> _points = Array.Empty<GoldPricePoint>();
        private double[] _xs = Array.Empty<double>();
        private bool _isWorld;
        private bool _isStep;
        private bool _lastIsCarried;
        private string? _drawnProductId;
        private double _dataLeft, _dataRight;
        private double _lastRealX;   // điểm giá thật cuối cùng (khác _dataRight khi giá thế giới được kéo tới hiện tại)

        // Phần đang xem.
        private double _viewLeft, _viewRight;
        private string _dateTickFormat = "dd/MM";
        private string _priceTickFormat = "N1";

        private bool _isDragging;
        private double _dragAnchorX;
        private SP.Plottables.Crosshair? _crosshair;

        public GoldPriceView()
        {
            InitializeComponent();
            DataContext = _vm;
            SetupChart();
            HideHover();

            _vm.PropertyChanged += Vm_PropertyChanged;
            Chart.PreviewMouseWheel += Chart_MouseWheel;
            Chart.PreviewMouseLeftButtonDown += Chart_MouseLeftButtonDown;
            Chart.PreviewMouseLeftButtonUp += Chart_MouseLeftButtonUp;
            Chart.MouseMove += Chart_MouseMove;
            Chart.MouseLeave += (_, _) => { if (!_isDragging) HideHover(); };
            Chart.LostMouseCapture += (_, _) => EndDrag();
            Loaded += async (_, _) => await _vm.InitializeAsync();
            Closed += (_, _) => _vm.Dispose();
        }

        private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(GoldPriceViewModel.Chart)) Redraw();
            else if (e.PropertyName == nameof(GoldPriceViewModel.SelectedRange)) ApplyRangeWindow();
        }

        private void SetupChart()
        {
            var plot = Chart.Plot;
            plot.Font.Set("Segoe UI");
            plot.FigureBackground.Color = SP.Colors.White;
            plot.DataBackground.Color = SP.Colors.White;
            plot.Grid.MajorLineColor = GridColor;

            // Nhãn trục thời gian theo kiểu Việt Nam. Định dạng theo bước chia vạch ScottPlot đang dùng (giờ/ngày/tháng/năm)
            // để không ra các nhãn trùng nhau như "13/11 13/11" khi vạch cách nhau vài giờ.
            if (plot.Axes.DateTimeTicksBottom().TickGenerator is SP.TickGenerators.DateTimeAutomatic dateTicks)
                dateTicks.LabelFormatter = t =>
                {
                    var format = dateTicks.TimeUnit?.GetType().Name switch
                    {
                        "Millisecond" or "Second" or "Minute" or "Hour" => "HH:mm\ndd/MM",
                        "Day" => "dd/MM",
                        "Month" => "MM/yyyy",
                        "Year" => "yyyy",
                        _ => _dateTickFormat,
                    };
                    return t.ToString(format, CultureInfo.InvariantCulture);
                };
            plot.Axes.Left.TickGenerator = new SP.TickGenerators.NumericAutomatic
            {
                // Thế giới: USD/oz. Trong nước: triệu đồng/lượng.
                LabelFormatter = v => (_isWorld ? v : v / 1_000_000).ToString(_priceTickFormat, Vi),
            };

            foreach (var axis in new SP.IAxis[] { plot.Axes.Bottom, plot.Axes.Left })
            {
                axis.TickLabelStyle.ForeColor = AxisTextColor;
                axis.FrameLineStyle.Color = GridColor;
                axis.MajorTickStyle.Color = GridColor;
                axis.MinorTickStyle.Color = GridColor;
            }
            plot.Axes.Right.FrameLineStyle.Color = GridColor;
            plot.Axes.Top.FrameLineStyle.Color = GridColor;

            // Tắt xử lý chuột sẵn có của ScottPlot (kéo/phóng cả hai trục, nhấp đúp hiện benchmark); view tự xử lý theo trục thời gian.
            Chart.UserInputProcessor.Disable();
            Chart.Refresh();
        }

        // ───────────────────────── Vẽ ─────────────────────────

        private void Redraw()
        {
            var data = _vm.Chart;
            var product = _vm.ChartProduct;

            // Làm mới cùng loại vàng thì giữ phần đang xem; đang xem tới cuối thì trượt theo dữ liệu mới.
            var keepView = product.Id == _drawnProductId && _xs.Length > 0;
            var oldSpan = _viewRight - _viewLeft;
            var wasAtEnd = _viewRight >= _dataRight - oldSpan * 0.02;
            var oldLeft = _viewLeft;
            var oldRight = _viewRight;

            _isWorld = product.IsWorld;
            _isStep = data.IsStep;
            _lastIsCarried = data.LastIsCarriedForward && data.Points.Count >= 2;
            _points = data.Points;
            _xs = _points.Select(p => p.Time.LocalDateTime.ToOADate()).ToArray();
            _drawnProductId = product.Id;
            if (_xs.Length > 0)
            {
                _dataLeft = _xs[0];
                _dataRight = _xs[^1];
                _lastRealX = _lastIsCarried ? _xs[^2] : _xs[^1];
            }

            var plot = Chart.Plot;
            plot.Clear();
            HideHover();

            // Điểm kéo tới hiện tại không phải giá thật: vẽ riêng bằng nét đứt, không nối liền vào đường giá.
            var real = _lastIsCarried ? _points.Take(_points.Count - 1).ToList() : _points.ToList();
            AddSeries(real, p => p.Sell, _isWorld ? "XAU/USD" : "Bán ra", SellColor);
            if (!_isWorld) AddSeries(real, p => p.Buy, "Mua vào", BuyColor);
            if (_lastIsCarried)
            {
                var from = _points[^2];
                var carried = plot.Add.Scatter(new[] { _xs[^2], _xs[^1] }, new[] { from.Sell ?? 0, from.Sell ?? 0 }, SellColor.WithAlpha(0.7));
                carried.LegendText = "Chưa có giá mới (giữ giá cuối)";
                carried.LineWidth = 2;
                carried.LinePattern = SP.LinePattern.Dashed;
                carried.MarkerSize = 0;
            }

            plot.YLabel(_isWorld ? "USD/oz" : "Triệu đồng/lượng");
            plot.Axes.Left.Label.ForeColor = AxisTextColor;
            plot.Axes.Left.Label.FontSize = 12;
            if (_xs.Length > 0 && (!_isWorld || _lastIsCarried)) plot.ShowLegend(SP.Alignment.UpperLeft);
            else plot.HideLegend();

            _crosshair = plot.Add.Crosshair(0, 0);
            _crosshair.IsVisible = false;
            _crosshair.LineColor = SP.Color.FromHex("#9CA3AF");
            _crosshair.LinePattern = SP.LinePattern.Dashed;

            if (_xs.Length == 0)
            {
                _vm.UpdateVisibleStats(DateTimeOffset.MinValue, DateTimeOffset.MaxValue);
                Chart.Refresh();
                return;
            }

            if (keepView) SetView(wasAtEnd ? _dataRight - oldSpan : oldLeft, wasAtEnd ? _dataRight : oldRight);
            else ApplyRangeWindow();
        }

        private void AddSeries(IEnumerable<GoldPricePoint> source, Func<GoldPricePoint, double?> value, string label, SP.Color color)
        {
            var points = source.Where(p => value(p).HasValue).ToList();
            if (points.Count == 0) return;
            var xs = points.Select(p => p.Time.LocalDateTime.ToOADate()).ToArray();
            var ys = points.Select(p => value(p)!.Value).ToArray();
            var scatter = Chart.Plot.Add.Scatter(xs, ys, color);
            scatter.LegendText = label;
            scatter.LineWidth = 2;
            scatter.MarkerSize = points.Count <= 2 ? 6 : 0;   // ít điểm thì hiện chấm để còn thấy được
            scatter.ConnectStyle = _isStep ? SP.ConnectStyle.StepHorizontal : SP.ConnectStyle.Straight;
        }

        /// <summary>
        /// Đặt phần đang xem theo nút Ngày/Tuần/Tháng/Năm/Tất cả. Khung luôn kết thúc ở hiện tại; độ dài tính lùi từ giá thật cuối cùng,
        /// để khi thị trường thế giới nghỉ cuối tuần, khung "Ngày" vẫn có phiên giao dịch gần nhất kèm đoạn nét đứt tới hôm nay.
        /// </summary>
        private void ApplyRangeWindow()
        {
            if (_xs.Length == 0) return;
            var duration = ChartRanges.Duration(_vm.SelectedRange.Range);
            SetView(duration is { } d ? _lastRealX - d.TotalDays : _dataLeft, _dataRight);
        }

        /// <summary>
        /// Đặt phần đang xem trên trục thời gian: giới hạn trong phạm vi dữ liệu, không hẹp hơn mức tối thiểu,
        /// rồi co giãn trục giá theo các điểm trong phần đang xem và cập nhật thống kê.
        /// </summary>
        private void SetView(double left, double right)
        {
            var fullSpan = _dataRight - _dataLeft;
            var minSpan = Math.Min(_isWorld ? 1.0 / 24 : 0.25, Math.Max(fullSpan, 1.0 / 24));   // 1 giờ (thế giới) / 6 giờ (trong nước)
            var maxSpan = Math.Max(fullSpan, minSpan);
            var span = Math.Clamp(right - left, minSpan, maxSpan);
            if (Math.Abs(span - (right - left)) > 1e-9)
            {
                var mid = (left + right) / 2;
                left = mid - span / 2;
                right = mid + span / 2;
            }
            if (left < _dataLeft) { left = _dataLeft; right = left + span; }
            if (right > _dataRight) { right = _dataRight; left = right - span; }
            if (left < _dataLeft) left = _dataLeft;   // dữ liệu ngắn hơn khung tối thiểu

            _viewLeft = left;
            _viewRight = right;

            var (yMin, yMax) = VisibleYRange(left, right);
            var xPad = (right - left) * 0.01;
            Chart.Plot.Axes.SetLimits(left - xPad, right + xPad, yMin, yMax);

            var days = right - left;
            _dateTickFormat = days <= 2 ? "HH:mm\ndd/MM" : days <= 70 ? "dd/MM" : "MM/yyyy";
            var priceRange = (yMax - yMin) / (_isWorld ? 1 : 1_000_000);
            _priceTickFormat = priceRange < (_isWorld ? 20 : 2) ? "N2" : _isWorld ? "N0" : "N1";

            _vm.UpdateVisibleStats(new DateTimeOffset(DateTime.FromOADate(left)), new DateTimeOffset(DateTime.FromOADate(right)));
            Chart.Refresh();
        }

        /// <summary>Khoảng giá của các điểm trong phần đang xem (cả mua và bán), chừa lề trên cho chú thích.</summary>
        private (double Min, double Max) VisibleYRange(double left, double right)
        {
            double min = double.MaxValue, max = double.MinValue;
            // Tính cả điểm ngay trước mép trái: với giá trong nước đó là mức giá đang có hiệu lực, với thế giới là đoạn nối vào khung.
            for (int i = Math.Max(0, LowerBound(left) - 1); i < _xs.Length && _xs[i] <= right; i++)
            {
                var p = _points[i];
                foreach (var v in new[] { p.Buy, p.Sell })
                {
                    if (!v.HasValue) continue;
                    min = Math.Min(min, v.Value);
                    max = Math.Max(max, v.Value);
                }
            }
            if (min > max) return (0, 1);

            var range = max - min;
            if (range <= 0) range = Math.Max(Math.Abs(max) * 0.01, 1);
            return (min - range * 0.12, max + range * (_isWorld ? 0.12 : 0.3));
        }

        /// <summary>Chỉ số điểm đầu tiên có X ≥ x.</summary>
        private int LowerBound(double x)
        {
            var index = Array.BinarySearch(_xs, x);
            return index >= 0 ? index : ~index;
        }

        // ───────────────────────── Chuột ─────────────────────────

        private SP.Coordinates MouseCoordinates(MouseEventArgs e)
        {
            var position = e.GetPosition(Chart);
            var scale = Chart.DisplayScale;
            return Chart.Plot.GetCoordinates(new SP.Pixel(position.X * scale, position.Y * scale));
        }

        private void Chart_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_xs.Length == 0) return;
            var x = Math.Clamp(MouseCoordinates(e).X, _viewLeft, _viewRight);
            var factor = e.Delta > 0 ? 0.8 : 1.25;
            SetView(x - (x - _viewLeft) * factor, x + (_viewRight - x) * factor);
            e.Handled = true;
        }

        private void Chart_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_xs.Length == 0) return;
            if (e.ClickCount == 2)
            {
                ApplyRangeWindow();
                e.Handled = true;
                return;
            }

            _isDragging = true;
            _dragAnchorX = MouseCoordinates(e).X;
            HideHover();
            Chart.Cursor = Cursors.SizeWE;
            Chart.CaptureMouse();
            e.Handled = true;
        }

        private void Chart_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            Chart.ReleaseMouseCapture();   // gọi EndDrag qua LostMouseCapture
            e.Handled = true;
        }

        private void EndDrag()
        {
            _isDragging = false;
            Chart.Cursor = null;
        }

        private void Chart_MouseMove(object sender, MouseEventArgs e)
        {
            if (_xs.Length == 0 || _crosshair == null) return;

            if (_isDragging)
            {
                // Giữ điểm dữ liệu dưới con trỏ lúc bắt đầu kéo luôn nằm dưới con trỏ.
                var shift = _dragAnchorX - MouseCoordinates(e).X;
                SetView(_viewLeft + shift, _viewRight + shift);
                return;
            }

            // Điểm gần nhất theo trục thời gian.
            var mouse = MouseCoordinates(e);
            var index = LowerBound(mouse.X);
            if (index >= _xs.Length) index = _xs.Length - 1;
            else if (index > 0 && mouse.X - _xs[index - 1] < _xs[index] - mouse.X) index--;

            var point = _points[index];
            _crosshair.IsVisible = true;
            _crosshair.Position = new SP.Coordinates(_xs[index], point.Sell ?? point.Buy ?? mouse.Y);
            HoverText.Foreground = HoverBrush;
            HoverText.Text = _isWorld
                ? $"{point.Time.LocalDateTime:dd/MM/yyyy HH:mm} · {point.Sell?.ToString("N1", Vi)} USD/oz"
                  + (_lastIsCarried && index == _xs.Length - 1 ? $" (giá cuối lúc {DateTime.FromOADate(_lastRealX):HH:mm dd/MM}, chưa có giá mới)" : string.Empty)
                : $"{point.Time.LocalDateTime:dd/MM/yyyy HH:mm} · Mua {FormatVnd(point.Buy)} · Bán {FormatVnd(point.Sell)} triệu";
            Chart.Refresh();
        }

        private void HideHover()
        {
            HoverText.Foreground = HintBrush;
            HoverText.Text = MouseHint;
            if (_crosshair is { IsVisible: true })
            {
                _crosshair.IsVisible = false;
                Chart.Refresh();
            }
        }

        private static string FormatVnd(double? vnd) => vnd.HasValue ? GoldQuoteRow.FormatMillions(vnd.Value) : "—";
    }
}
