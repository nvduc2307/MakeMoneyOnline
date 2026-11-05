using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ManageLogin.tools.tikTok.model;

namespace ManageLogin.tools.tikTok.action
{
    /// <summary>
    /// Lưu cấu hình proxy của cửa sổ TikTok Keyword tại %AppData%\ManageLogin\tiktok-keyword.json.
    /// Mật khẩu proxy được mã hóa bằng DPAPI (chỉ tài khoản Windows hiện tại giải mã được), giống API key AI.
    /// </summary>
    public static class TikTokSettingsStore
    {
        private static readonly string FilePath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "tiktok-keyword.json");

        public sealed record StoredProxy(bool Enabled, string? Protocol, string? Host, int Port, string? Username, string? EncryptedPassword);

        public static TikTokProxySettings LoadProxy()
        {
            try
            {
                if (!File.Exists(FilePath)) return new TikTokProxySettings();
                var stored = JsonSerializer.Deserialize<StoredProxy>(File.ReadAllText(FilePath));
                if (stored == null) return new TikTokProxySettings();

                var protocol = stored.Protocol is { } p && Array.IndexOf(TikTokProxySettings.Protocols, p) >= 0 ? p : "socks5";
                return new TikTokProxySettings
                {
                    Enabled = stored.Enabled,
                    Protocol = protocol,
                    Host = stored.Host ?? string.Empty,
                    Port = stored.Port,
                    Username = stored.Username ?? string.Empty,
                    Password = string.IsNullOrEmpty(stored.EncryptedPassword)
                        ? string.Empty
                        : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored.EncryptedPassword), null, DataProtectionScope.CurrentUser)),
                };
            }
            catch
            {
                // file hỏng hoặc chép từ máy/tài khoản khác: coi như chưa cấu hình
                return new TikTokProxySettings();
            }
        }

        /// <summary>Lưu cấu hình. Trả về thông báo lỗi, hoặc null nếu thành công.</summary>
        public static string? SaveProxy(TikTokProxySettings proxy)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                var encrypted = string.IsNullOrEmpty(proxy.Password)
                    ? null
                    : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(proxy.Password), null, DataProtectionScope.CurrentUser));
                var stored = new StoredProxy(proxy.Enabled, proxy.Protocol, proxy.Host, proxy.Port, proxy.Username, encrypted);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(stored));
                return null;
            }
            catch (Exception ex)
            {
                return "Không lưu được cấu hình proxy: " + ex.Message;
            }
        }
    }
}
