using System.IO;
using System.Text.Json;

namespace ManageLogin.tools.reSearch.action
{
    /// <summary>
    /// Ảnh chụp mỗi ngày các số công khai đã đọc từ trang listing Etsy: doanh số và số review của shop, số review của listing.
    /// Sau ~30 ngày từ hai mốc này đo được đơn/review thật của shop và số review 30 ngày của listing.
    /// Mỗi ngày một điểm (ghi đè trong ngày). File %AppData%\ManageLogin\etsy\snapshots.json.
    /// </summary>
    public static class EtsySnapshotStore
    {
        private static readonly string FilePath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "etsy", "snapshots.json");

        private const int KeepDays = 400;
        private const int MinAgeDays = 25;   // mốc so sánh phải đủ cũ để đo được "30 ngày"
        private const int WindowDays = 30;
        private const int MinShopReviewDelta = 5;   // dưới mức này, tỷ lệ đơn/review quá nhiễu

        private static readonly object Gate = new();
        private static Data? _data;

        /// <summary>Sales/Reviews: shop dùng cả hai; listing chỉ dùng Reviews (Sales = 0).</summary>
        private sealed record Snap(int Day, double Sales, double Reviews);

        private sealed class Data
        {
            public Dictionary<string, List<Snap>> Shops { get; set; } = new();
            public Dictionary<string, List<Snap>> Listings { get; set; } = new();
        }

        /// <summary>Ghi các số của hôm nay. Bỏ qua phần không có (ví dụ shop chưa đọc được tên).</summary>
        public static void Record(string shop, double? shopSales, double? shopReviews, string listingId, int listingReviews, DateTime today)
        {
            lock (Gate)
            {
                var data = Load();
                var day = DayKey(today);
                if (shop.Length > 0 && shopSales is >= 0 && shopReviews is >= 0)
                    Upsert(Get(data.Shops, shop), new Snap(day, shopSales.Value, shopReviews.Value));
                if (listingId.Length > 0)
                    Upsert(Get(data.Listings, listingId), new Snap(day, 0, listingReviews));
                Save(data);
            }
        }

        /// <summary>Đơn trên mỗi review của shop trong ~30 ngày. Null khi chưa đủ lịch sử hoặc số review quá ít.</summary>
        public static double? ShopSalesPerReview(string shop)
        {
            lock (Gate)
            {
                var pair = Baseline(Load().Shops, shop.ToLowerInvariant());
                if (pair == null) return null;
                var (now, then) = pair.Value;
                var dSales = now.Sales - then.Sales;
                var dReviews = now.Reviews - then.Reviews;
                return dReviews >= MinShopReviewDelta && dSales >= 0 ? dSales / dReviews : null;
            }
        }

        /// <summary>Số review của listing trong ~30 ngày (đo từ lịch sử). Null khi chưa đủ lịch sử.</summary>
        public static double? ListingReviewsLast30(string listingId)
        {
            lock (Gate)
            {
                var pair = Baseline(Load().Listings, listingId);
                if (pair == null) return null;
                var (now, then) = pair.Value;
                var delta = now.Reviews - then.Reviews;
                var age = (FromKey(now.Day) - FromKey(then.Day)).TotalDays;
                return delta >= 0 ? delta * WindowDays / age : null;
            }
        }

        // Mốc so sánh: điểm có tuổi ≥ 25 ngày và gần 30 ngày nhất; điểm mới nhất phải là của hôm qua hoặc hôm nay.
        private static (Snap Now, Snap Then)? Baseline(Dictionary<string, List<Snap>> map, string key)
        {
            if (key.Length == 0 || !map.TryGetValue(key, out var list) || list.Count < 2) return null;

            var now = list[^1];
            if (now.Day < DayKey(DateTime.Today.AddDays(-1))) return null;

            var nowDate = FromKey(now.Day);
            var candidates = list.Where(s => (nowDate - FromKey(s.Day)).TotalDays >= MinAgeDays).ToList();
            if (candidates.Count == 0) return null;
            var then = candidates.MinBy(s => Math.Abs((nowDate - FromKey(s.Day)).TotalDays - WindowDays))!;
            return (now, then);
        }

        private static void Upsert(List<Snap> list, Snap snap)
        {
            if (list.Count > 0 && list[^1].Day == snap.Day) list[^1] = snap;
            else list.Add(snap);
            list.RemoveAll(s => s.Day < snap.Day - KeepDays);
        }

        private static List<Snap> Get(Dictionary<string, List<Snap>> map, string key)
        {
            var k = key.ToLowerInvariant();
            if (!map.TryGetValue(k, out var list)) map[k] = list = new List<Snap>();
            return list;
        }

        private static int DayKey(DateTime d) => d.Year * 10000 + d.Month * 100 + d.Day;
        private static DateTime FromKey(int k) => new(k / 10000, k / 100 % 100, k % 100);

        private static Data Load()
        {
            if (_data != null) return _data;
            try
            {
                _data = File.Exists(FilePath)
                    ? JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath)) ?? new Data()
                    : new Data();
            }
            catch
            {
                _data = new Data();   // file hỏng: bắt đầu lại lịch sử thay vì làm hỏng cửa sổ
            }
            return _data;
        }

        private static void Save(Data data)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                var temp = FilePath + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(data));
                File.Move(temp, FilePath, overwrite: true);
            }
            catch
            {
                // Không ghi được thì mất ảnh chụp hôm nay, không ảnh hưởng hiển thị.
            }
        }
    }
}
