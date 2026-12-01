using System.IO;
using System.Security.Cryptography;
using System.Text;
using ManageLogin.tools.manage.action;
using ManageLogin.tools.tikTok.model;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ManageLogin.tools.tikTok.action
{
    /// <summary>
    /// Gắn WebView2 vào cấu hình proxy đã chọn.
    /// - Mỗi cấu hình proxy có một thư mục dữ liệu riêng (%LocalAppData%\ManageLogin\WebView2\tiktok-&lt;hash&gt;), nên cookie
    ///   và phiên đăng nhập TikTok được giữ lại giữa các lần mở app.
    /// - Môi trường WebView2 được tạo một lần cho mỗi cấu hình và giữ trong suốt thời gian app chạy.
    /// - Chromium không nhận user/pass trong --proxy-server. SOCKS5 có tài khoản đi qua <see cref="Socks5AuthRelay"/>
    ///   (relay cục bộ 127.0.0.1 không cần đăng nhập). HTTP/HTTPS có tài khoản chưa được hỗ trợ ở đây.
    /// </summary>
    public static class TikTokBrowserSession
    {
        // Lưu Task (không lưu kết quả) để hai lần gọi liên tiếp không tạo hai môi trường trên cùng một thư mục dữ liệu.
        private static readonly Dictionary<string, Task<CoreWebView2Environment>> Environments = new();
        private static readonly Dictionary<string, Socks5AuthRelay> Relays = new();

        /// <summary>Gắn trình duyệt vào proxy. Gọi nhiều lần trên cùng một control thì chỉ có hiệu lực lần đầu.</summary>
        public static async Task AttachAsync(WebView2 browser, TikTokProxySettings proxy)
        {
            if (browser.CoreWebView2 != null) return;

            var key = proxy.Key;
            if (!Environments.TryGetValue(key, out var envTask))
            {
                var folder = UserDataFolderFor(key);
                Directory.CreateDirectory(folder);
                var options = new CoreWebView2EnvironmentOptions(additionalBrowserArguments: BuildProxyArgument(proxy, key));
                envTask = CreateEnvironmentInFolderAsync(folder, options);
                Environments[key] = envTask;
            }

            await browser.EnsureCoreWebView2Async(await envTask);
        }

        /// <summary>
        /// Xóa phiên đăng nhập TikTok đã lưu trong thư mục dữ liệu của cấu hình proxy hiện tại: cookie và dữ liệu DOM
        /// (localStorage, IndexedDB, cache storage). Trình duyệt phải đã được gắn (<see cref="AttachAsync"/>).
        /// Chỉ xóa phiên trên máy này; phiên trên máy chủ TikTok vẫn hết hạn theo cơ chế của TikTok.
        /// </summary>
        public static async Task ClearSessionAsync(WebView2 browser)
        {
            var web = browser.CoreWebView2 ?? throw new InvalidOperationException("Trình duyệt TikTok chưa sẵn sàng.");

            web.CookieManager.DeleteAllCookies();
            await web.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.Cookies | CoreWebView2BrowsingDataKinds.AllDomStorage);
        }

        private const string UserDataFolderEnv = "WEBVIEW2_USER_DATA_FOLDER";

        /// <summary>
        /// WebView2 ưu tiên biến môi trường WEBVIEW2_USER_DATA_FOLDER hơn tham số userDataFolder. App.xaml.cs đặt biến này
        /// để mọi công cụ dùng chung một thư mục, nên cookie TikTok (và proxy, vì Chromium chỉ có một tiến trình cho mỗi
        /// thư mục) bị dính vào hồ sơ dùng chung. Vì vậy tạm trỏ biến này về thư mục riêng của TikTok trong lúc tạo
        /// môi trường rồi khôi phục ngay.
        /// </summary>
        private static async Task<CoreWebView2Environment> CreateEnvironmentInFolderAsync(string folder, CoreWebView2EnvironmentOptions options)
        {
            var previous = Environment.GetEnvironmentVariable(UserDataFolderEnv);
            Environment.SetEnvironmentVariable(UserDataFolderEnv, folder);
            try
            {
                return await CoreWebView2Environment.CreateAsync(null, folder, options);
            }
            finally
            {
                Environment.SetEnvironmentVariable(UserDataFolderEnv, previous);
            }
        }

        private static string? BuildProxyArgument(TikTokProxySettings proxy, string key)
        {
            if (!proxy.IsActive) return null;

            if (proxy.Protocol == "socks5")
            {
                if (!proxy.HasAuth)
                    return $"--proxy-server=socks5://{proxy.Host}:{proxy.Port}";

                if (!Relays.TryGetValue(key, out var relay))
                {
                    relay = Socks5AuthRelay.Start(proxy.Host, proxy.Port, proxy.Username, proxy.Password);
                    Relays[key] = relay;
                }
                return $"--proxy-server=socks5://127.0.0.1:{relay.LocalPort}";
            }

            if (proxy.HasAuth)
                throw new InvalidOperationException(
                    "Proxy HTTP/HTTPS có tài khoản chưa được hỗ trợ trong cửa sổ TikTok. Hãy chọn SOCKS5 hoặc dùng proxy không cần đăng nhập.");

            return $"--proxy-server={proxy.Protocol}://{proxy.Host}:{proxy.Port}";
        }

        private static string UserDataFolderFor(string key)
        {
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..12].ToLowerInvariant();
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ManageLogin", "WebView2", "tiktok-" + hash);
        }
    }
}
