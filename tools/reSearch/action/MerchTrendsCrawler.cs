using System.Net.Http;
using System.Text.Json;
using ManageLogin.tools.reSearch.model;

namespace ManageLogin.tools.reSearch.action
{
    /// <summary>Crawl danh sách trend từ API JSON mà trang https://merchtrends.io/trends đang dùng.</summary>
    public class MerchTrendsCrawler
    {
        private const string FeedUrl = "https://merchtrends.io/api/trends/feed";
        private const int PageSize = 50;

        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0 Safari/537.36");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            return client;
        }


        /// <summary>Lấy một trang listing của trend. cursor = null để lấy trang đầu.</summary>
        public async Task<ProductsResponse> FetchProductsAsync(int trendId, string? cursor, int limit = 24, CancellationToken ct = default)
        {
            var url = $"{FeedUrl}/{trendId}/products?limit={limit}";
            if (!string.IsNullOrEmpty(cursor)) url += "&cursor=" + Uri.EscapeDataString(cursor);
            var json = await Http.GetStringAsync(url, ct);
            return JsonSerializer.Deserialize<ProductsResponse>(json) ?? new ProductsResponse();
        }

        // ===== Brand: API MerchTrends không có, nên đọc từ trang sản phẩm Amazon =====
        // Amazon chặn khi thấy nhiều request dồn dập hoặc không giống trình duyệt, nên: giữ cookie giữa các lần gọi, gửi header như Chrome,
        // gọi từng cái một cách nhau 1-3 giây, và gặp trang chặn (503/CAPTCHA) thì chờ rồi thử lại tối đa 2 lần.
        private static readonly System.Net.CookieContainer AmazonCookies = new();
        private static readonly HttpClient AmazonHttp = CreateAmazonClient();
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> BrandCache = new();
        private static readonly SemaphoreSlim AmazonGate = new(1, 1);
        private static DateTime _lastAmazonRequest = DateTime.MinValue;
        private static readonly System.Text.RegularExpressions.Regex BylineRegex =
            // Phải là thẻ <a id="bylineInfo">: trang còn có thẻ bọc data-csa-c-content-id="bylineInfo" khớp "id=..." nhưng không chứa chữ brand.
            new("<a[^>]*\\sid=\"bylineInfo\"[^>]*>\\s*([^<]*)<", System.Text.RegularExpressions.RegexOptions.Compiled);

        // Dự phòng: brand nằm trong link của dòng byline (field-brandtextbin=Tên+Brand).
        private static readonly System.Text.RegularExpressions.Regex BrandParamRegex =
            new("field-brandtextbin=([^\"&]+)", System.Text.RegularExpressions.RegexOptions.Compiled);

        private static HttpClient CreateAmazonClient()
        {
            var handler = new HttpClientHandler
            {
                CookieContainer = AmazonCookies,
                UseCookies = true,
                AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate | System.Net.DecompressionMethods.Brotli
            };
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
        }

        private static HttpRequestMessage BuildAmazonRequest(string asin)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, $"https://www.amazon.com/dp/{asin}");
            req.Headers.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36");
            req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8");
            req.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
            req.Headers.TryAddWithoutValidation("Upgrade-Insecure-Requests", "1");
            req.Headers.TryAddWithoutValidation("Sec-Fetch-Dest", "document");
            req.Headers.TryAddWithoutValidation("Sec-Fetch-Mode", "navigate");
            req.Headers.TryAddWithoutValidation("Sec-Fetch-Site", "none");
            req.Headers.TryAddWithoutValidation("Sec-Fetch-User", "?1");
            return req;
        }

        private static bool LooksBlocked(System.Net.HttpStatusCode status, string html) =>
            status is System.Net.HttpStatusCode.ServiceUnavailable or System.Net.HttpStatusCode.TooManyRequests or System.Net.HttpStatusCode.Forbidden
            || html.Contains("api-services-support@amazon.com", StringComparison.OrdinalIgnoreCase)
            || html.Contains("Type the characters you see", StringComparison.OrdinalIgnoreCase)
            || html.Contains("/errors/validateCaptcha", StringComparison.OrdinalIgnoreCase);

        /// <summary>Trả về brand của ASIN, hoặc null nếu Amazon không trả về (bị chặn / không có).</summary>
        public async Task<string?> FetchBrandAsync(string asin, CancellationToken ct = default)
        {
            if (BrandCache.TryGetValue(asin, out var cached)) return cached;

            // Chỉ một request tới Amazon tại một thời điểm, cách nhau ngẫu nhiên 1-3 giây.
            await AmazonGate.WaitAsync(ct);
            try
            {
                if (BrandCache.TryGetValue(asin, out cached)) return cached;

                for (var attempt = 0; attempt < 3; attempt++)
                {
                    var gap = TimeSpan.FromMilliseconds(Random.Shared.Next(1000, 3000)) - (DateTime.UtcNow - _lastAmazonRequest);
                    if (gap > TimeSpan.Zero) await Task.Delay(gap, ct);

                    string html;
                    System.Net.HttpStatusCode status;
                    try
                    {
                        using var req = BuildAmazonRequest(asin);
                        using var res = await AmazonHttp.SendAsync(req, ct);
                        status = res.StatusCode;
                        html = await res.Content.ReadAsStringAsync(ct);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { html = ""; status = System.Net.HttpStatusCode.ServiceUnavailable; }
                    _lastAmazonRequest = DateTime.UtcNow;

                    if (LooksBlocked(status, html) || html.Length == 0)
                    {
                        // Bị chặn: chờ lâu dần (4s, 8s) rồi thử lại.
                        if (attempt < 2) await Task.Delay(TimeSpan.FromSeconds(4 * (attempt + 1)), ct);
                        continue;
                    }

                    var m = BylineRegex.Match(html);
                    var text = m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : "";
                    text = System.Text.RegularExpressions.Regex.Replace(text, @"^Brand:\s*", "");
                    text = System.Text.RegularExpressions.Regex.Replace(text, @"^Visit the\s+(.*?)\s+Store$", "$1");
                    if (text.Length == 0)
                    {
                        var p = BrandParamRegex.Match(html);
                        if (p.Success) text = Uri.UnescapeDataString(p.Groups[1].Value.Replace('+', ' ')).Trim();
                    }
                    if (text.Length == 0) return null;   // trang tải được nhưng không tìm thấy brand
                    BrandCache[asin] = text;   // chỉ cache kết quả thành công để còn thử lại nếu bị chặn
                    return text;
                }
                return null;
            }
            finally
            {
                AmazonGate.Release();
            }
        }

        public async Task<List<TrendItem>> FetchAllAsync(CancellationToken ct = default)
        {
            var result = new List<TrendItem>();
            var seen = new HashSet<int>();
            var offset = 0;
            var total = int.MaxValue;

            while (offset < total)
            {
                var json = await Http.GetStringAsync($"{FeedUrl}?limit={PageSize}&offset={offset}", ct);
                var page = JsonSerializer.Deserialize<TrendFeedResponse>(json)
                           ?? throw new InvalidOperationException("Phản hồi rỗng từ MerchTrends.");

                total = page.TotalCount;
                var added = 0;
                foreach (var section in page.Sections)
                    foreach (var e in section.Entities)
                        if (seen.Add(e.Id)) { result.Add(e); added++; }

                if (added == 0) break; // tránh vòng lặp vô hạn
                offset += PageSize;
            }

            for (var i = 0; i < result.Count; i++) result[i].Rank = i + 1;
            return result;
        }
    }
}
