using System.IO;
using System.Text.Json;
using ManageLogin.tools.goldPrice.model;

namespace ManageLogin.tools.goldPrice.action
{
    /// <summary>
    /// Lịch sử giá vàng trong nước: PNJ và BTMC chỉ công bố giá hiện tại nên app tự lưu mỗi lần giá đổi;
    /// SJC thì nạp thêm lịch sử tải từ VNAppMob.
    /// Mỗi loại vàng một file %AppData%\ManageLogin\gold-price\history\{id}.json. Chỉ lưu khi giá đổi so với lần trước,
    /// nên mỗi điểm là một mức giá có hiệu lực tới điểm kế tiếp.
    /// </summary>
    public static class GoldHistoryStore
    {
        private static readonly string Folder =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "gold-price", "history");

        private static readonly TimeSpan KeepFor = TimeSpan.FromDays(3 * 365);
        private static readonly object Gate = new();
        private static readonly Dictionary<string, List<StoredPoint>> Cache = new();

        /// <summary>Dạng lưu xuống file: T = giây Unix, B/S = giá mua/bán VND/lượng.</summary>
        private sealed record StoredPoint(long T, double? B, double? S);

        public static IReadOnlyList<GoldPricePoint> Load(string productId)
        {
            lock (Gate)
            {
                return GetList(productId)
                    .Select(p => new GoldPricePoint(DateTimeOffset.FromUnixTimeSeconds(p.T).ToLocalTime(), p.B, p.S))
                    .ToList();
            }
        }

        /// <summary>
        /// Ghi giá hiện tại và (nếu có) các lần cập nhật trước đó mà nguồn trả kèm. Trả về thông báo lỗi khi không ghi được file, hoặc null.
        /// </summary>
        public static string? Record(GoldQuote quote, IEnumerable<GoldPricePoint>? earlier = null)
        {
            lock (Gate)
            {
                var list = GetList(quote.Product.Id);
                var before = list.Count;
                var lastBefore = list.Count > 0 ? list[^1] : null;

                foreach (var p in earlier ?? Enumerable.Empty<GoldPricePoint>())
                    list.Add(new StoredPoint(p.Time.ToUnixTimeSeconds(), p.Buy, p.Sell));

                // Giá đã đổi mà nguồn vẫn ghi giờ cũ hơn điểm cuối đã lưu: lấy giờ hiện tại để mức giá mới nằm đúng sau mức cũ.
                var time = quote.UpdatedAt.ToUnixTimeSeconds();
                if (lastBefore != null && time <= lastBefore.T && (lastBefore.B != quote.Buy || lastBefore.S != quote.Sell))
                    time = Math.Max(DateTimeOffset.Now.ToUnixTimeSeconds(), lastBefore.T + 1);
                list.Add(new StoredPoint(time, quote.Buy, quote.Sell));

                var cleaned = Normalize(list);
                var changed = cleaned.Count != before || !cleaned.SequenceEqual(list.Take(before));
                Cache[quote.Product.Id] = cleaned;
                return changed ? Save(quote.Product.Id, cleaned) : null;
            }
        }

        /// <summary>Sắp theo giờ, bỏ điểm trùng giờ (giữ điểm sau), bỏ điểm cùng giá với điểm liền trước, bỏ điểm quá cũ.</summary>
        private static List<StoredPoint> Normalize(List<StoredPoint> points)
        {
            var cutoff = (DateTimeOffset.Now - KeepFor).ToUnixTimeSeconds();
            var result = new List<StoredPoint>(points.Count);
            foreach (var p in points.Select((p, i) => (p, i)).OrderBy(x => x.p.T).ThenBy(x => x.i).Select(x => x.p))
            {
                if (result.Count > 0 && result[^1].T == p.T) result[^1] = p;
                else result.Add(p);
            }

            var deduped = new List<StoredPoint>(result.Count);
            foreach (var p in result)
            {
                if (deduped.Count > 0 && deduped[^1].B == p.B && deduped[^1].S == p.S) continue;
                deduped.Add(p);
            }

            // Giữ lại điểm cuối cùng trước mốc cắt để vẫn biết giá ở đầu khoảng thời gian còn lưu.
            var firstKept = deduped.FindIndex(p => p.T >= cutoff);
            if (firstKept > 1) deduped.RemoveRange(0, firstKept - 1);
            return deduped;
        }

        private static List<StoredPoint> GetList(string productId)
        {
            if (Cache.TryGetValue(productId, out var cached)) return cached;
            var list = new List<StoredPoint>();
            try
            {
                var path = PathFor(productId);
                if (File.Exists(path))
                    list = JsonSerializer.Deserialize<List<StoredPoint>>(File.ReadAllText(path)) ?? new List<StoredPoint>();
            }
            catch
            {
                // File hỏng: bắt đầu lại từ đầu thay vì làm hỏng cả cửa sổ.
                list = new List<StoredPoint>();
            }
            Cache[productId] = list;
            return list;
        }

        private static string? Save(string productId, List<StoredPoint> points)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var path = PathFor(productId);
                var temp = path + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(points));
                File.Move(temp, path, overwrite: true);
                return null;
            }
            catch (Exception ex)
            {
                return "Không lưu được lịch sử giá: " + ex.Message;
            }
        }

        private static string PathFor(string productId) => Path.Combine(Folder, GoldUnits.Slug(productId) + ".json");
    }
}
