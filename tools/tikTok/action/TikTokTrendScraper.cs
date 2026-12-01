using System.Text.Json;
using ManageLogin.tools.tikTok.model;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ManageLogin.tools.tikTok.action
{
    /// <summary>
    /// Đọc bảng hashtag thịnh hành ở Hoa Kỳ trên TikTok Creative Center (trang công khai, dữ liệu vẽ bằng JavaScript
    /// nên đọc từ WebView2 như cách Google Trends và Etsy đang làm trong app).
    /// Khi chưa đăng nhập TikTok, trang chỉ hiện 3 hashtag đầu. Sau khi người dùng tự đăng nhập trong khung trình duyệt,
    /// nút "View more" hiện thêm dòng; scraper bấm nút này tối đa <see cref="MaxViewMoreClicks"/> lần.
    /// </summary>
    public sealed class TikTokTrendScraper
    {
        public const string PageUrl = "https://ads.tiktok.com/creative/creativeCenter/trends/hashtag";
        private const int MaxViewMoreClicks = 6;
        private static readonly TimeSpan PageLoadTimeout = TimeSpan.FromSeconds(45);

        private readonly WebView2 _browser;

        public TikTokTrendScraper(WebView2 browser) => _browser = browser;

        public static string BuildUrl(int periodDays) => $"{PageUrl}?period={periodDays}&region=US";

        /// <summary>Mở trang theo khoảng thời gian rồi đọc danh sách hashtag.</summary>
        public async Task<List<TikTokKeywordRow>> FetchAsync(int periodDays, IProgress<string>? progress, CancellationToken ct)
        {
            var web = _browser.CoreWebView2 ?? throw new InvalidOperationException("Trình duyệt TikTok chưa sẵn sàng.");

            progress?.Report("Đang mở TikTok Creative Center (Hoa Kỳ)...");
            await NavigateAndWaitAsync(web, BuildUrl(periodDays), ct);

            if (!await WaitForRowsAsync(web, ct))
                throw new InvalidOperationException(
                    "Không thấy bảng hashtag. Trang chưa tải xong, bị chặn, hoặc cần đăng nhập TikTok: " +
                    "bấm \"Mở TikTok\", đăng nhập trong khung bên trái rồi bấm \"Đọc danh sách\" lại.");

            // Đọc tới khi số dòng không tăng nữa (hoặc hết nút "View more").
            var previous = -1;
            for (var i = 0; i < MaxViewMoreClicks; i++)
            {
                ct.ThrowIfCancellationRequested();
                var current = await CountRowsAsync(web);
                progress?.Report($"Đang đọc danh sách... {current} hashtag");
                if (current == previous) break;
                previous = current;

                if (!await ClickViewMoreAsync(web)) break;
                await Task.Delay(1500, ct);
            }

            var raw = await web.ExecuteScriptAsync(ScrapeScript);
            var json = JsonSerializer.Deserialize<string>(raw) ?? "[]";
            var scraped = JsonSerializer.Deserialize<List<ScrapedTrendRow>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();

            var rows = new List<TikTokKeywordRow>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in scraped)
            {
                if (string.IsNullOrWhiteSpace(item.Hashtag) || !seen.Add(item.Hashtag)) continue;
                rows.Add(new TikTokKeywordRow
                {
                    Rank = item.Rank > 0 ? item.Rank : rows.Count + 1,
                    Hashtag = item.Hashtag,
                    PostsText = item.PostsText,
                    ViewsText = item.ViewsText,
                    Posts = TikTokKeywordAnalyzer.ParseCount(item.PostsText),
                    Views = TikTokKeywordAnalyzer.ParseCount(item.ViewsText),
                    Industries = item.Industries.Where(s => !string.IsNullOrWhiteSpace(s)).ToList(),
                });
            }
            return rows;
        }

        private static async Task NavigateAndWaitAsync(CoreWebView2 web, string url, CancellationToken ct)
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnDone(object? s, CoreWebView2NavigationCompletedEventArgs e) => done.TrySetResult();

            web.NavigationCompleted += OnDone;
            try
            {
                web.Navigate(url);
                await done.Task.WaitAsync(PageLoadTimeout, ct);
            }
            catch (TimeoutException)
            {
                // trang tải chậm: vẫn thử đọc phần đã có
            }
            finally
            {
                web.NavigationCompleted -= OnDone;
            }
        }

        private static async Task<bool> WaitForRowsAsync(CoreWebView2 web, CancellationToken ct)
        {
            for (var i = 0; i < 40; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (await CountRowsAsync(web) > 0) return true;
                await Task.Delay(500, ct);
            }
            return false;
        }

        private static async Task<int> CountRowsAsync(CoreWebView2 web)
        {
            var raw = await web.ExecuteScriptAsync(CountRowsScript);
            return int.TryParse(raw, out var n) ? n : 0;
        }

        private static async Task<bool> ClickViewMoreAsync(CoreWebView2 web)
        {
            var raw = await web.ExecuteScriptAsync(ClickViewMoreScript);
            return raw == "true";
        }

        /// <summary>Mỗi dòng có nút "See analytics". Từ nút đó đi lên tới phần tử lớn nhất chỉ chứa đúng một nút = một dòng.</summary>
        public sealed record ScrapedTrendRow(int Rank, string Hashtag, string PostsText, string ViewsText, List<string> Industries);

        private const string CountRowsScript = @"(() => [...document.querySelectorAll('*')]
  .filter(e => e.childElementCount === 0 && (e.textContent || '').trim() === 'See analytics').length)()";

        private const string ClickViewMoreScript = @"(() => {
  const leaf = [...document.querySelectorAll('*')]
    .filter(e => e.childElementCount === 0 && (e.textContent || '').trim() === 'View more' && e.offsetParent !== null)
    .pop();
  if (!leaf) return false;
  (leaf.closest('button, a, [role=button]') || leaf).click();
  return true;
})()";

        // Dòng hiển thị dạng: 1 / #saturween / [ngành...] / 142.4K / Posts / 165.4M / Views / See analytics
        private const string ScrapeScript = @"(() => {
  const SEE = 'See analytics';
  const countSee = t => t.split(SEE).length - 1;
  const leaves = [...document.querySelectorAll('*')]
    .filter(e => e.childElementCount === 0 && (e.textContent || '').trim() === SEE);
  const out = [];
  const seen = new Set();
  for (const leaf of leaves) {
    let row = leaf;
    while (row.parentElement && countSee(row.parentElement.innerText || '') === 1) row = row.parentElement;
    if (seen.has(row)) continue;
    seen.add(row);
    const lines = (row.innerText || '').split('\n').map(s => s.trim()).filter(Boolean);
    const hi = lines.findIndex(l => /^#\S/.test(l));
    const pi = lines.findIndex((l, i) => i > hi && l === 'Posts');
    if (hi < 0 || pi < 1) continue;
    out.push({
      rank: /^\d+$/.test(lines[0]) ? parseInt(lines[0], 10) : 0,
      hashtag: lines[hi],
      postsText: lines[pi - 1] || '',
      viewsText: lines[pi + 1] || '',
      industries: lines.slice(hi + 1, pi - 1)
    });
  }
  return JSON.stringify(out);
})()";
    }
}
