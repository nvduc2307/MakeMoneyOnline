using System.Net.Http;
using ManageLogin.tools.goldPrice.model;
using ManageLogin.tools.reSearch.model;

namespace ManageLogin.tools.goldPrice.action
{
    /// <summary>
    /// Gom giá từ các nguồn. Mỗi nguồn lỗi độc lập: nguồn nào lỗi thì giữ giá lấy được lần trước và báo lỗi riêng nguồn đó.
    /// </summary>
    public sealed class GoldPriceService
    {
        private IReadOnlyList<GoldQuote> _sjc = Array.Empty<GoldQuote>();
        private bool _sjcHistoryLoaded;
        private IReadOnlyList<GoldQuote> _pnj = Array.Empty<GoldQuote>();
        private IReadOnlyList<GoldQuote> _btmc = Array.Empty<GoldQuote>();
        private WorldGoldSource.Spot? _spot;

        /// <param name="Spot">Giá thế giới, null nếu chưa lấy được lần nào.</param>
        /// <param name="VndPerUsd">Tỷ giá dùng để quy đổi giá thế giới, null nếu chưa có.</param>
        /// <param name="Domestic">Giá trong nước của mọi nguồn, đã quy về VND/lượng.</param>
        /// <param name="Errors">Lỗi của từng nguồn trong lần làm mới này.</param>
        public sealed record Snapshot(
            WorldGoldSource.Spot? Spot,
            double? VndPerUsd,
            IReadOnlyList<GoldQuote> Domestic,
            IReadOnlyList<string> Errors,
            DateTimeOffset FetchedAt);

        public async Task<Snapshot> RefreshAsync(CancellationToken ct)
        {
            var spotTask = WorldGoldSource.GetSpotAsync(ct);
            // Lần đầu trong phiên: tải cả lịch sử SJC để lấp chart; các lần sau chỉ cần bản ghi mới nhất.
            var sjcTask = VnAppMobGoldSource.GetAsync(includeHistory: !_sjcHistoryLoaded, ct);
            var pnjTask = PnjGoldSource.GetQuotesAsync(ct);
            var btmcTask = BtmcGoldSource.GetAsync(ct);
            var ratesTask = CurrencyConverter.EnsureRatesAsync();
            var errors = new List<string>();

            try { _spot = await spotTask; }
            catch (Exception ex) when (!ct.IsCancellationRequested) { errors.Add("Giá thế giới (xaus.com): " + Describe(ex)); }

            try
            {
                var sjc = await sjcTask;
                _sjc = sjc.Quotes;
                foreach (var q in _sjc)
                    AddIfError(errors, GoldHistoryStore.Record(q, sjc.History.TryGetValue(q.Product.Id, out var history) ? history : null));
                if (sjc.History.Count > 0) _sjcHistoryLoaded = true;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { errors.Add("SJC (VNAppMob): " + Describe(ex)); }

            try
            {
                _pnj = await pnjTask;
                foreach (var q in _pnj) AddIfError(errors, GoldHistoryStore.Record(q));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { errors.Add("PNJ: " + Describe(ex)); }

            try
            {
                var btmc = await btmcTask;
                _btmc = btmc.Quotes;
                foreach (var q in _btmc)
                    AddIfError(errors, GoldHistoryStore.Record(q, btmc.Recent.TryGetValue(q.Product.Id, out var recent) ? recent : null));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { errors.Add("Bảo Tín Minh Châu: " + Describe(ex)); }

            await ratesTask;   // tự nuốt lỗi bên trong; chưa có tỷ giá thì dùng tỷ giá xaus.com trả kèm
            ct.ThrowIfCancellationRequested();

            var vndPerUsd = CurrencyConverter.GetRate("VND") ?? _spot?.VndPerUsd;
            return new Snapshot(_spot, vndPerUsd, _sjc.Concat(_pnj).Concat(_btmc).ToList(), errors.Distinct().ToList(), DateTimeOffset.Now);
        }

        /// <summary>Toàn bộ lịch sử của một loại vàng. Chart tự chọn khung đang xem nên không cần tải lại khi đổi khung.</summary>
        public async Task<ChartData> GetChartAsync(GoldProduct product, CancellationToken ct)
        {
            if (product.IsWorld)
                return CarryWorldPriceToNow(await WorldGoldSource.GetHistoryAsync(ct));

            // Mỗi điểm là một mức giá có hiệu lực tới lần đổi sau, nên kéo mức giá cuối tới hiện tại.
            var all = GoldHistoryStore.Load(product.Id);
            var points = all.ToList();
            var now = DateTimeOffset.Now;
            if (points.Count > 0 && points[^1].Time < now) points.Add(points[^1] with { Time = now });

            var since = all.Count > 0 ? $", từ {all[0].Time:dd/MM/yyyy}" : string.Empty;
            var note = product.Brand == VnAppMobGoldSource.Brand
                ? $"Nguồn: SJC, dữ liệu qua VNAppMob · mỗi ngày một mức giá lúc khoảng 9h, thiếu các ngày nghỉ lễ{since} · triệu đồng/lượng"
                : $"Nguồn: {product.Brand} · lịch sử do app tự lưu mỗi khi giá đổi{since} · triệu đồng/lượng";
            return new ChartData(points, true, note, all.Count);
        }

        /// <summary>
        /// Thị trường thế giới nghỉ cuối tuần (và nguồn có thể trễ), nên dữ liệu thật dừng trước hiện tại. Kéo giá cuối cùng tới hiện tại
        /// để chart chạy tới hôm nay; điểm kéo thêm được đánh dấu để vẽ nét đứt và ghi rõ trong dòng nguồn.
        /// </summary>
        private static ChartData CarryWorldPriceToNow(IReadOnlyList<GoldPricePoint> history)
        {
            var now = DateTimeOffset.Now;
            if (history.Count == 0 || now - history[^1].Time < TimeSpan.FromMinutes(15))
                return new ChartData(history, false, WorldGoldSource.HistoryNote);

            var last = history[^1];
            var local = now.LocalDateTime;
            var weekend = local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || (local.DayOfWeek == DayOfWeek.Monday && local.Hour < 7);
            var reason = weekend ? "thị trường thế giới nghỉ cuối tuần" : "nguồn chưa có giá mới";
            var note = $"Chưa có giá mới từ {last.Time.LocalDateTime:HH:mm dd/MM} ({reason}): đoạn nét đứt giữ giá cuối cùng tới hiện tại · "
                       + WorldGoldSource.HistoryNote;

            var points = history.ToList();
            points.Add(last with { Time = now });
            return new ChartData(points, false, note, LastIsCarriedForward: true);
        }

        /// <summary>Giá bán gần nhất trước 0 giờ hôm nay, để tính thay đổi so với hôm qua. Null nếu chưa lưu được giá nào trước hôm nay.</summary>
        public static double? GetPreviousDaySell(string productId)
        {
            var today = new DateTimeOffset(DateTime.Today);
            return GoldHistoryStore.Load(productId).LastOrDefault(p => p.Time < today).Sell;
        }

        private static void AddIfError(List<string> errors, string? error)
        {
            if (error != null) errors.Add(error);
        }

        private static string Describe(Exception ex) => ex switch
        {
            TaskCanceledException => "quá thời gian chờ phản hồi",
            HttpRequestException { StatusCode: not null } h => $"máy chủ trả lỗi {(int)h.StatusCode}",
            HttpRequestException => "không kết nối được (kiểm tra mạng)",
            _ => ex.Message,
        };
    }
}
