using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using ManageLogin.tools.update.model;

namespace ManageLogin.tools.update.action
{
    /// <summary>
    /// Kiểm tra, tải và chạy bộ cài bản mới từ GitHub Releases.
    /// Mọi lỗi mạng khi kiểm tra đều bị bỏ qua để app vẫn khởi động bình thường.
    /// </summary>
    public static class UpdateService
    {
        /// <summary>latest.json của bản Release mới nhất (không phải pre-release).</summary>
        public const string ManifestUrl =
            "https://github.com/nvduc2307/MakeMoneyOnline/releases/latest/download/latest.json";

        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ManageLogin-Updater");
            return client;
        }

        /// <summary>Phiên bản đang chạy, lấy từ <Version> trong ManageLogin.csproj.</summary>
        public static Version CurrentVersion =>
            Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0, 0);

        /// <summary>Trả về manifest nếu có bản mới hơn bản đang chạy, không thì null.</summary>
        public static async Task<UpdateManifest?> CheckAsync(CancellationToken ct = default)
        {
            try
            {
                var json = await Http.GetStringAsync(ManifestUrl, ct);
                var manifest = JsonSerializer.Deserialize<UpdateManifest>(json);
                if (manifest is null
                    || !Version.TryParse(manifest.Version, out var remote)
                    || string.IsNullOrWhiteSpace(manifest.Sha256)
                    || !Uri.TryCreate(manifest.Url, UriKind.Absolute, out var uri)
                    || uri.Scheme != Uri.UriSchemeHttps)
                {
                    return null;
                }
                return remote > CurrentVersion ? manifest : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Tải bộ cài vào thư mục tạm và kiểm tra SHA-256. Ném lỗi nếu hash không khớp.</summary>
        public static async Task<string> DownloadAsync(UpdateManifest manifest, IProgress<double>? progress,
            CancellationToken ct = default)
        {
            var path = Path.Combine(Path.GetTempPath(), $"ManageLogin-Setup-{manifest.Version}.exe");

            using (var response = await Http.GetAsync(manifest.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? -1;
                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var target = File.Create(path);

                var buffer = new byte[81920];
                long read = 0;
                int n;
                while ((n = await source.ReadAsync(buffer, ct)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, n), ct);
                    read += n;
                    if (total > 0) progress?.Report((double)read / total);
                }
            }

            string hash;
            using (var stream = File.OpenRead(path))
            {
                hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
            }

            if (!string.Equals(hash, manifest.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
                throw new InvalidDataException("Bộ cài tải về không đúng (sai SHA-256). Đã hủy cập nhật.");
            }
            return path;
        }

        /// <summary>
        /// Chạy bộ cài với giao diện tiến trình, không hỏi thêm. Bộ cài yêu cầu quyền admin nên Windows sẽ hiện UAC;
        /// nếu người dùng từ chối UAC thì hàm ném lỗi và app không cần thoát.
        /// </summary>
        public static void RunInstaller(string installerPath)
        {
            Process.Start(new ProcessStartInfo(installerPath, "/SILENT /SUPPRESSMSGBOXES /NORESTART")
            {
                UseShellExecute = true,
            });
        }
    }
}
