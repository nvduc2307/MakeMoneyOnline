using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ManageLogin.tools.manage.action
{
    /// <summary>Kết quả một lần kiểm tra kết nối proxy.</summary>
    public sealed class ProxyTestResult
    {
        public bool Success { get; private init; }
        public string? PublicIp { get; private init; }
        public string? ErrorMessage { get; private init; }

        public static ProxyTestResult Ok(string ip) => new() { Success = true, PublicIp = ip };
        public static ProxyTestResult Fail(string error) => new() { Success = false, ErrorMessage = error };
    }

    /// <summary>
    /// Kiểm tra kết nối qua proxy (HTTP/HTTPS/SOCKS4/SOCKS5) trước khi tạo hoặc mở hồ sơ, bằng cách
    /// gọi thử một dịch vụ trả về địa chỉ IP công khai thông qua proxy. .NET hỗ trợ SOCKS4/SOCKS5
    /// (kèm xác thực user/pass nếu có) ngay trong SocketsHttpHandler nên không cần thư viện ngoài.
    /// </summary>
    public static class ProxyTestService
    {
        private const string NoProxySource = "Không dùng proxy (kết nối trực tiếp)";
        private const string IpEchoUrl = "https://api.ipify.org?format=text";
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(12);

        /// <summary>
        /// Kiểm tra kết nối theo đúng cấu hình đang nhập trong form (Nguồn/Giao thức/Host/Port/Username/Password).
        /// Nếu Nguồn = "Không dùng proxy" thì kiểm tra kết nối Internet trực tiếp của máy. Nhận Host/Port/
        /// Username/Password là các tham số riêng (thay vì một chuỗi "host:port:user:pass" gộp rồi tách lại)
        /// để không bao giờ bỏ sót username/password khi kiểm tra, và tránh lỗi nếu mật khẩu chứa ký tự ":".
        /// </summary>
        public static async Task<ProxyTestResult> TestAsync(string proxySource, string proxyProtocol,
            string host, string port, string? username, string? password,
            CancellationToken cancellationToken = default)
        {
            if (string.Equals(proxySource, NoProxySource, StringComparison.Ordinal))
                return await CheckAsync(null, cancellationToken);

            host = host?.Trim() ?? string.Empty;
            port = port?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(port))
                return ProxyTestResult.Fail("Vui lòng nhập Host và Port của proxy trước khi kiểm tra.");

            if (!int.TryParse(port, out var portNum) || portNum is < 1 or > 65535)
                return ProxyTestResult.Fail("Port của proxy không hợp lệ (phải là số từ 1 đến 65535).");

            var scheme = proxyProtocol?.Trim().ToLowerInvariant() switch
            {
                "socks5" => "socks5",
                "socks4" => "socks4",
                "https" => "https",
                _ => "http",
            };

            var webProxy = new WebProxy(new Uri($"{scheme}://{host}:{portNum}"));
            if (!string.IsNullOrEmpty(username))
                webProxy.Credentials = new NetworkCredential(username, password ?? string.Empty);

            return await CheckAsync(webProxy, cancellationToken);
        }

        /// <summary>
        /// Overload dùng cho profile đã lưu: ProxyAddress được lưu dạng chuỗi gộp "host:port" hoặc
        /// "host:port:user:pass" (xem CreateProfileViewModel.RecombineProxyAddress) thay vì các trường
        /// riêng lẻ như lúc đang nhập ở hộp thoại tạo hồ sơ, nên tách ra trước khi kiểm tra.
        /// </summary>
        public static Task<ProxyTestResult> TestAsync(string proxySource, string proxyProtocol, string proxyAddress,
            CancellationToken cancellationToken = default)
        {
            var parts = (proxyAddress ?? string.Empty).Trim().Split(':');
            var host = parts.Length >= 2 ? parts[0] : string.Empty;
            var port = parts.Length >= 2 ? parts[1] : string.Empty;
            var username = parts.Length == 4 ? parts[2] : null;
            var password = parts.Length == 4 ? parts[3] : null;

            return TestAsync(proxySource, proxyProtocol, host, port, username, password, cancellationToken);
        }

        private static async Task<ProxyTestResult> CheckAsync(WebProxy? proxy, CancellationToken cancellationToken)
        {
            using var handler = new SocketsHttpHandler
            {
                Proxy = proxy,
                UseProxy = proxy != null,
                ConnectTimeout = RequestTimeout,
            };
            using var client = new HttpClient(handler) { Timeout = RequestTimeout };

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(RequestTimeout);

                var ip = await client.GetStringAsync(IpEchoUrl, cts.Token);
                return ProxyTestResult.Ok(ip.Trim());
            }
            catch (OperationCanceledException)
            {
                return ProxyTestResult.Fail("Hết thời gian chờ - proxy không phản hồi.");
            }
            catch (HttpRequestException ex)
            {
                return ProxyTestResult.Fail($"Không kết nối được qua proxy ({ex.Message}).");
            }
            catch (Exception ex)
            {
                return ProxyTestResult.Fail($"Lỗi không xác định: {ex.Message}");
            }
        }
    }
}
