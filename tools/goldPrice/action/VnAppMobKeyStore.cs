using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ManageLogin.tools.goldPrice.action
{
    /// <summary>
    /// Khóa API của VNAppMob (phạm vi "gold"). VNAppMob cho tự xin khóa miễn phí, mỗi khóa hết hạn sau 15 ngày,
    /// nên app tự xin khóa mới khi khóa cũ sắp hết hạn hoặc bị từ chối.
    /// Lưu tại %AppData%\ManageLogin\gold-price\vnappmob-key.json, khóa được mã hóa bằng DPAPI (chỉ tài khoản Windows hiện tại giải mã được).
    /// </summary>
    internal static class VnAppMobKeyStore
    {
        private const string RequestUrl = "https://vapi.vnappmob.com/api/request_api_key?scope=gold";
        private static readonly TimeSpan RenewBefore = TimeSpan.FromHours(12);

        private static readonly string FilePath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "gold-price", "vnappmob-key.json");

        private static readonly SemaphoreSlim Gate = new(1, 1);
        private static (string Key, DateTimeOffset ExpiresAt)? _cached;

        private sealed record Stored(string EncryptedKey, long ExpiresAt);

        /// <param name="renew">true để bỏ khóa đang có và xin khóa mới (khi máy chủ từ chối khóa cũ).</param>
        public static async Task<string> GetAsync(bool renew, CancellationToken ct)
        {
            await Gate.WaitAsync(ct);
            try
            {
                if (!renew)
                {
                    _cached ??= Load();
                    if (_cached is { } current && current.ExpiresAt - DateTimeOffset.Now > RenewBefore) return current.Key;
                }

                using var doc = await GoldHttp.GetJsonAsync(RequestUrl, ct);
                var key = GoldHttp.ReadString(doc.RootElement, "results");
                if (string.IsNullOrWhiteSpace(key)) throw new InvalidDataException("VNAppMob không cấp khóa API.");

                var expiresAt = ReadExpiry(key) ?? DateTimeOffset.Now.AddDays(14);
                _cached = (key, expiresAt);
                Save(key, expiresAt);
                return key;
            }
            finally
            {
                Gate.Release();
            }
        }

        /// <summary>Khóa là JWT: đọc trường "exp" (giây Unix) trong phần payload, không cần kiểm chữ ký.</summary>
        private static DateTimeOffset? ReadExpiry(string jwt)
        {
            try
            {
                var parts = jwt.Split('.');
                if (parts.Length < 2) return null;
                var payload = parts[1].Replace('-', '+').Replace('_', '/');
                payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
                using var doc = JsonDocument.Parse(Convert.FromBase64String(payload));
                return doc.RootElement.TryGetProperty("exp", out var exp) && exp.TryGetInt64(out var seconds)
                    ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                    : null;
            }
            catch
            {
                return null;
            }
        }

        private static (string, DateTimeOffset)? Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(FilePath));
                if (stored == null || string.IsNullOrEmpty(stored.EncryptedKey)) return null;
                var key = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored.EncryptedKey), null, DataProtectionScope.CurrentUser));
                return (key, DateTimeOffset.FromUnixTimeSeconds(stored.ExpiresAt));
            }
            catch
            {
                // file hỏng hoặc chép từ máy/tài khoản khác: xin khóa mới
                return null;
            }
        }

        private static void Save(string key, DateTimeOffset expiresAt)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                var encrypted = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));
                File.WriteAllText(FilePath, JsonSerializer.Serialize(new Stored(encrypted, expiresAt.ToUnixTimeSeconds())));
            }
            catch
            {
                // không ghi được file thì vẫn dùng khóa trong bộ nhớ; lần mở sau sẽ xin khóa mới
            }
        }
    }
}
