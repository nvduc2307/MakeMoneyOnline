using System.Text.Json;
using Microsoft.Web.WebView2.Wpf;

namespace ManageLogin.tools.reSearch.view
{
    /// <summary>
    /// Tải một trang tìm kiếm trong WebView2 rồi chạy script để đọc kết quả (JSON).
    /// Dùng cho Etsy và Amazon vì cả hai chặn HttpClient bằng CAPTCHA/403.
    /// Không đọc được kết quả thì <see cref="Completed"/> nhận null, để giao diện hiện trình duyệt cho người dùng xử lý CAPTCHA.
    /// </summary>
    public sealed class SearchBrowser
    {
        private readonly WebView2 _browser;
        private readonly string _script;
        private bool _ready;
        private int _version;

        public SearchBrowser(WebView2 browser, string script)
        {
            _browser = browser;
            _script = script;
        }

        /// <summary>JSON kết quả (mảng, hoặc object có trường "items"), hoặc null nếu không đọc được.</summary>
        public event Action<JsonElement?>? Completed;

        /// <summary>Lỗi khởi tạo trình duyệt (thiếu WebView2 Runtime...).</summary>
        public event Action<string>? Failed;

        public async Task NavigateAsync(string url)
        {
            try
            {
                if (!_ready)
                {
                    await _browser.EnsureCoreWebView2Async();
                    _browser.CoreWebView2.NavigationCompleted += async (_, _) => await ExtractAsync();
                    _ready = true;
                }
                _browser.CoreWebView2.Navigate(url);
            }
            catch (Exception ex)
            {
                Failed?.Invoke(ex.Message);
            }
        }

        /// <summary>Đọc kết quả từ trang hiện tại; trang chưa vẽ xong thì thử lại vài lần.</summary>
        private async Task ExtractAsync()
        {
            var version = ++_version;

            for (var attempt = 0; attempt < 8; attempt++)
            {
                try
                {
                    var raw = await _browser.CoreWebView2.ExecuteScriptAsync(_script);
                    if (version != _version) return;   // đã có lần đọc mới hơn

                    var json = JsonSerializer.Deserialize<string>(raw);
                    if (!string.IsNullOrEmpty(json))
                    {
                        var root = JsonDocument.Parse(json).RootElement.Clone();
                        var items = root.ValueKind == JsonValueKind.Array ? root : root.GetProperty("items");
                        if (items.GetArrayLength() > 0)
                        {
                            // Trang có thể còn đang vẽ thêm kết quả: chờ cho tới khi số kết quả không đổi qua 2 lần đọc liên tiếp (tối đa ~8 giây),
                            // nếu không sẽ chỉ lấy được một phần trang (ví dụ 18 thay vì ~65 listing).
                            var count = items.GetArrayLength();
                            for (int stable = 0, reads = 0; stable < 2 && reads < 8; reads++)
                            {
                                await Task.Delay(1000);
                                if (version != _version) return;
                                try
                                {
                                    var again = JsonSerializer.Deserialize<string>(await _browser.CoreWebView2.ExecuteScriptAsync(_script));
                                    if (string.IsNullOrEmpty(again)) continue;
                                    var againRoot = JsonDocument.Parse(again).RootElement.Clone();
                                    var againItems = againRoot.ValueKind == JsonValueKind.Array ? againRoot : againRoot.GetProperty("items");
                                    if (againItems.GetArrayLength() == count) stable++;
                                    else { count = againItems.GetArrayLength(); root = againRoot; stable = 0; }
                                }
                                catch (Exception) { /* trang đang chuyển hướng: giữ kết quả đã có */ break; }
                            }
                            Completed?.Invoke(root);
                            return;
                        }
                    }
                }
                catch (Exception)
                {
                    // trang đang chuyển hướng: thử lại
                }
                await Task.Delay(700);
            }

            if (version == _version) Completed?.Invoke(null);
        }
    }
}
