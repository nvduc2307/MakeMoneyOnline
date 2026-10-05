using System.Text.Json;
using ManageLogin.tools.gTrends.model;
using Microsoft.Web.WebView2.Wpf;

namespace ManageLogin.tools.gTrends.action
{
    /// <summary>
    /// Crawl bảng "Đang thịnh hành" của https://trends.google.com/trending. Trang này vẽ bằng JavaScript và
    /// không có API công khai, nên tải trong WebView2 rồi đọc các dòng của bảng (tr[data-row-id]).
    /// </summary>
    public sealed class GoogleTrendsScraper
    {
        private const int MaxPages = 8;
        private readonly WebView2 _browser;

        public GoogleTrendsScraper(WebView2 browser) => _browser = browser;

        public static string BuildUrl(string geo, int hours, string category) =>
            $"https://trends.google.com/trending?geo={geo}&hl=vi&hours={hours}" + (category is "" or "0" ? "" : $"&category={category}");

        /// <summary>Tải trang rồi đọc lần lượt các trang của bảng. <paramref name="progress"/> nhận số dòng đã đọc.</summary>
        public async Task<List<GoogleTrendRow>> FetchAsync(string geo, int hours, string category, IProgress<int>? progress, CancellationToken ct)
        {
            await _browser.EnsureCoreWebView2Async();
            var web = _browser.CoreWebView2;

            var loaded = new TaskCompletionSource();
            void OnDone(object? s, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e) => loaded.TrySetResult();
            web.NavigationCompleted += OnDone;
            try
            {
                web.Navigate(BuildUrl(geo, hours, category));
                await loaded.Task.WaitAsync(TimeSpan.FromSeconds(45), ct);
            }
            finally { web.NavigationCompleted -= OnDone; }

            if (!await WaitForRowsAsync(ct))
                throw new InvalidOperationException("Không thấy bảng xu hướng (trang chưa tải xong, bị chặn hoặc cần đồng ý cookie).");

            var all = new List<GoogleTrendRow>();
            var seen = new HashSet<string>();
            for (var page = 0; page < MaxPages; page++)
            {
                await RevealSparklinesAsync(ct);
                foreach (var row in await ReadRowsAsync())
                    if (seen.Add(row.Title)) all.Add(row);
                progress?.Report(all.Count);

                var firstTitle = await EvalStringAsync(FirstTitleScript);
                if (!await EvalBoolAsync(ClickNextScript)) break;
                if (!await WaitForPageChangeAsync(firstTitle, ct)) break;
            }

            for (var i = 0; i < all.Count; i++) all[i].Rank = i + 1;
            return all;
        }

        private async Task<bool> WaitForRowsAsync(CancellationToken ct)
        {
            for (var i = 0; i < 40; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (await EvalBoolAsync("document.querySelectorAll('tr[data-row-id]').length > 0")) return true;
                await Task.Delay(500, ct);
            }
            return false;
        }

        private async Task<bool> WaitForPageChangeAsync(string previousFirst, CancellationToken ct)
        {
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(400, ct);
                var now = await EvalStringAsync(FirstTitleScript);
                if (now.Length > 0 && now != previousFirst) return true;
            }
            return false;
        }

        /// <summary>Google chỉ vẽ sparkline của dòng đang nằm trong khung nhìn, nên cuộn qua từng dòng.</summary>
        private async Task RevealSparklinesAsync(CancellationToken ct)
        {
            var count = (int)await EvalDoubleAsync("document.querySelectorAll('tr[data-row-id]').length");
            for (var i = 0; i < count; i += 4)
            {
                ct.ThrowIfCancellationRequested();
                await _browser.CoreWebView2.ExecuteScriptAsync(
                    $"document.querySelectorAll('tr[data-row-id]')[{i}]?.scrollIntoView({{block:'center'}})");
                await Task.Delay(120, ct);
            }
            await Task.Delay(400, ct);
        }

        private async Task<List<GoogleTrendRow>> ReadRowsAsync()
        {
            var raw = await _browser.CoreWebView2.ExecuteScriptAsync(ScrapeScript);
            var json = JsonSerializer.Deserialize<string>(raw) ?? "[]";
            return JsonSerializer.Deserialize<List<GoogleTrendRow>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        }

        private async Task<string> EvalStringAsync(string script) =>
            JsonSerializer.Deserialize<string>(await _browser.CoreWebView2.ExecuteScriptAsync(script)) ?? "";

        private async Task<bool> EvalBoolAsync(string script) =>
            await _browser.CoreWebView2.ExecuteScriptAsync(script) == "true";

        private async Task<double> EvalDoubleAsync(string script) =>
            double.TryParse(await _browser.CoreWebView2.ExecuteScriptAsync(script),
                System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;

        private const string FirstTitleScript =
            "(document.querySelector('tr[data-row-id] td:nth-child(2)')?.innerText || '').split('\\n')[0]";

        // Nút "Chuyển sang trang tiếp theo": bị vô hiệu ở trang cuối.
        private const string ClickNextScript = @"(() => {
  const b = document.querySelector('button[jsname=""ViaHrd""]');
  if (!b || b.disabled || b.getAttribute('aria-disabled') === 'true') return false;
  b.click(); return true;
})()";

        // Cột: [0] checkbox, [1] tên + mô tả, [2] lượng tìm kiếm + mức tăng, [3] bắt đầu + trạng thái, [4] truy vấn liên quan, [5] sparkline.
        private const string ScrapeScript = @"(() => {
  const lines = el => el ? el.innerText.split('\n').map(s => s.replace(/ /g, ' ').trim()).filter(Boolean) : [];
  const out = [];
  for (const tr of document.querySelectorAll('tr[data-row-id]')) {
    const td = [...tr.querySelectorAll(':scope > td')];
    if (td.length < 6) continue;
    const vol = lines(td[2]).filter(s => s !== 'arrow_upward' && s !== 'arrow_downward');
    const start = lines(td[3]);
    const poly = [...td[5].querySelectorAll('polyline')].filter(p => p.getAttribute('fill') === 'none').pop();
    out.push({
      title: lines(td[1])[0] || '',
      volume: vol[0] || '',
      change: vol[1] || '',
      started: start[0] || '',
      status: start.filter(s => s !== 'trending_up' && s !== 'timelapse').pop() || '',
      isActive: start.includes('trending_up'),
      breakdown: lines(td[4]),
      sparkPoints: poly ? (poly.getAttribute('points') || '').trim() : ''
    });
  }
  return JSON.stringify(out);
})()";
    }
}
