using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ManageLogin.tools.login.model;

namespace ManageLogin.tools.login.action
{
    /// <summary>URL /exec của Apps Script: biến môi trường MANAGELOGIN_AUTH_API_URL hoặc file auth.config.json cạnh exe.</summary>
    internal sealed class AuthConfiguration
    {
        private const string Placeholder = "REPLACE_WITH_DEPLOYMENT_ID";

        [JsonPropertyName("endpoint")] public string Endpoint { get; set; } = string.Empty;

        public bool IsConfigured =>
            Uri.TryCreate(Endpoint, UriKind.Absolute, out Uri? uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && Endpoint.IndexOf(Placeholder, StringComparison.OrdinalIgnoreCase) < 0;

        public static AuthConfiguration Load()
        {
            string fromEnvironment = Environment.GetEnvironmentVariable("MANAGELOGIN_AUTH_API_URL") ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(fromEnvironment))
                return new AuthConfiguration { Endpoint = fromEnvironment.Trim() };

            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "auth.config.json");
                if (File.Exists(path))
                    return JsonSerializer.Deserialize<AuthConfiguration>(File.ReadAllText(path)) ?? new AuthConfiguration();
            }
            catch
            {
                // file hỏng thì coi như chưa cấu hình
            }
            return new AuthConfiguration();
        }
    }

    /// <summary>Lưu phiên đăng nhập vào %LocalAppData%\ManageLogin, mã hóa bằng DPAPI theo user Windows.</summary>
    internal static class AuthStateStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ManageLogin.AuthState.v1");

        private static string Directory_ => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ManageLogin");

        private static string FilePath => Path.Combine(Directory_, "auth-state.dat");

        public static AuthState? Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser);
                return JsonSerializer.Deserialize<AuthState>(plain);
            }
            catch
            {
                return null;
            }
        }

        public static void Save(AuthState state)
        {
            Directory.CreateDirectory(Directory_);
            byte[] data = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(state), Entropy, DataProtectionScope.CurrentUser);
            string temp = FilePath + ".tmp";
            File.WriteAllBytes(temp, data);
            File.Move(temp, FilePath, overwrite: true);
        }

        public static void Delete()
        {
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
            }
            catch
            {
                // không xóa được thì bỏ qua, lần sau sẽ bị server từ chối nếu hết quyền
            }
        }
    }

    internal sealed class AuthServerCallResult
    {
        public bool IsReachable { get; init; }
        public string ErrorMessage { get; init; } = string.Empty;
        public AuthServerResponse? Response { get; init; }
    }

    /// <summary>Gọi Apps Script web app. Apps Script trả 302 sang script.googleusercontent.com nên tự theo redirect (chỉ host Google).</summary>
    internal sealed class AuthServerClient
    {
        private const int MaxAttempts = 3;
        private const int MaxRedirects = 5;
        private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(20)
        };

        private readonly string _endpoint;

        public AuthServerClient(string endpoint) => _endpoint = endpoint;

        public async Task<AuthServerCallResult> SendAsync(AuthServerRequest request, int maxAttempts = MaxAttempts)
        {
            request.Product = LeaseVerifier.ProductName;
            request.MachineName = Environment.MachineName;
            string body = JsonSerializer.Serialize(request);
            string lastError = "Không kết nối được máy chủ xác thực.";

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    (int status, string text) = await PostAsync(body);

                    AuthServerResponse? response = null;
                    try { response = JsonSerializer.Deserialize<AuthServerResponse>(text); }
                    catch (JsonException) { }

                    if (response != null && !string.IsNullOrEmpty(response.Code) && status != 500)
                        return new AuthServerCallResult { IsReachable = true, Response = response };

                    lastError = $"Máy chủ xác thực trả về HTTP {status}.";
                    if (!(status == 0 || status == 408 || status == 429 || status >= 500)) break;
                }
                catch (TaskCanceledException)
                {
                    lastError = "Kết nối máy chủ xác thực quá thời gian.";
                }
                catch (HttpRequestException exception)
                {
                    lastError = "Không kết nối được máy chủ xác thực: " + exception.Message;
                }

                if (attempt < maxAttempts) await Task.Delay(250);
            }

            return new AuthServerCallResult { IsReachable = false, ErrorMessage = lastError };
        }

        private async Task<(int Status, string Body)> PostAsync(string body)
        {
            Uri uri = new(_endpoint);
            bool isPost = true;

            for (int redirect = 0; redirect <= MaxRedirects; redirect++)
            {
                using var message = new HttpRequestMessage(isPost ? HttpMethod.Post : HttpMethod.Get, uri);
                if (isPost) message.Content = new StringContent(body, Encoding.UTF8, "application/json");

                using HttpResponseMessage response = await Http.SendAsync(message);
                int status = (int)response.StatusCode;

                if (status is 301 or 302 or 303 or 307 or 308)
                {
                    Uri? next = response.Headers.Location;
                    if (next != null && !next.IsAbsoluteUri) next = new Uri(uri, next);
                    if (next == null || !IsTrustedGoogleHost(next))
                        return (status, await response.Content.ReadAsStringAsync());

                    uri = next;
                    isPost = false;
                    continue;
                }

                return (status, await response.Content.ReadAsStringAsync());
            }
            return (0, string.Empty);
        }

        private static bool IsTrustedGoogleHost(Uri uri) =>
            uri.Scheme == Uri.UriSchemeHttps
            && (uri.Host.Equals("script.google.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".googleusercontent.com", StringComparison.OrdinalIgnoreCase));
    }
}
