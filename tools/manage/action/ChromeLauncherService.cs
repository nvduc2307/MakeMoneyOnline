using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ManageLogin.tools.manage.model;

namespace ManageLogin.tools.manage.action
{
    /// <summary>
    /// Khởi tạo thư mục dữ liệu riêng cho từng profile (user-data-dir) và mở Google Chrome trỏ vào
    /// thư mục đó, giúp mỗi profile có cookie/local storage/cache/phiên đăng nhập hoàn toàn độc lập
    /// với các profile khác - đúng tinh thần của một antidetect browser.
    /// </summary>
    public static class ChromeLauncherService
    {
        private static readonly string ProfilesRootPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "ChromeProfiles");

        /// <summary>Theo dõi tiến trình Chrome đang chạy cho từng profile (key = ProfileStorageItem.Id).</summary>
        private static readonly ConcurrentDictionary<int, Process> RunningProcesses = new();

        /// <summary>
        /// Relay SOCKS5 xác thực cục bộ (xem <see cref="Socks5AuthRelay"/>) đang chạy cho từng profile có
        /// proxy SOCKS5 yêu cầu username/password - cần dừng lại khi Chrome của profile đó thoát.
        /// </summary>
        private static readonly ConcurrentDictionary<int, Socks5AuthRelay> ActiveProxyRelays = new();

        /// <summary>true nếu Chrome của profile này hiện đang chạy (tiến trình còn sống).</summary>
        public static bool IsRunning(int profileId)
        {
            if (!RunningProcesses.TryGetValue(profileId, out var process))
                return false;

            try
            {
                if (!process.HasExited)
                    return true;
            }
            catch (InvalidOperationException)
            {
                // Có thể xảy ra nếu tiến trình đã bị hủy tham chiếu ngay sau khi Exited fire.
            }

            RunningProcesses.TryRemove(profileId, out _);
            return false;
        }

        /// <summary>
        /// Đóng Chrome đang chạy của một profile (như bấm nút "Đóng" trên giao diện).
        /// Gửi yêu cầu đóng nhẹ nhàng (giống bấm nút X) trước; nếu sau vài giây tiến trình vẫn
        /// chưa thoát (treo, có hộp thoại xác nhận...) thì buộc kết thúc trên một luồng nền,
        /// để không làm treo giao diện. Trả về false nếu profile này hiện không chạy.
        /// </summary>
        public static bool Close(int profileId)
        {
            if (!RunningProcesses.TryGetValue(profileId, out var process))
                return false;

            try
            {
                if (process.HasExited)
                {
                    RunningProcesses.TryRemove(profileId, out _);
                    return false;
                }

                process.CloseMainWindow();

                Task.Run(() =>
                {
                    try
                    {
                        if (!process.WaitForExit(5000) && !process.HasExited)
                            process.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                        // Tiến trình có thể đã tự thoát trong lúc chờ - bỏ qua.
                    }
                });

                return true;
            }
            catch (InvalidOperationException)
            {
                // Tiến trình đã kết thúc giữa chừng.
                RunningProcesses.TryRemove(profileId, out _);
                return false;
            }
        }

        /// <summary>Thư mục dữ liệu Chrome dành riêng cho một profile; "khởi tạo" = tự tạo nếu chưa có.</summary>
        public static string EnsureProfileDataDirectory(int profileId)
        {
            var dir = Path.Combine(ProfilesRootPath, profileId.ToString());
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>
        /// Xóa thư mục dữ liệu Chrome riêng của một profile (cookie/local storage/cache...) khi profile
        /// bị xóa khỏi ứng dụng. Chỉ nên gọi sau khi đã chắc chắn Chrome của profile đó không còn chạy
        /// (xem <see cref="Close"/>/<see cref="IsRunning"/>). Bỏ qua lỗi (best-effort) vì đây là dọn dẹp phụ,
        /// không nên làm việc xóa profile thất bại chỉ vì vài file bị khóa.
        /// </summary>
        public static void DeleteProfileDataDirectory(int profileId)
        {
            var dir = Path.Combine(ProfilesRootPath, profileId.ToString());
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch
            {
                // Có thể một vài file vẫn đang bị khóa (Chrome vừa thoát) - bỏ qua, không chặn việc xóa profile.
            }
        }

        /// <summary>
        /// Khởi tạo thư mục dữ liệu cho profile (nếu chưa có) rồi mở Chrome trỏ vào thư mục đó,
        /// kèm theo proxy (nếu có) và các URL khởi động đã cấu hình.
        /// Ném <see cref="InvalidOperationException"/> nếu profile đang chạy hoặc không tìm thấy Chrome.
        /// </summary>
        public static Process Launch(ProfileStorageItem profile)
        {
            if (IsRunning(profile.Id))
                throw new InvalidOperationException($"Hồ sơ \"{profile.Name}\" đang mở rồi.");

            if (!TryFindChromeExecutable(out var chromePath))
                throw new InvalidOperationException(
                    "Không tìm thấy Google Chrome trên máy này. Vui lòng cài đặt Chrome rồi thử lại.");

            var userDataDir = EnsureProfileDataDirectory(profile.Id);

            var startInfo = new ProcessStartInfo
            {
                FileName = chromePath,
                UseShellExecute = false,
            };

            startInfo.ArgumentList.Add($"--user-data-dir={userDataDir}");
            startInfo.ArgumentList.Add("--no-first-run");
            startInfo.ArgumentList.Add("--no-default-browser-check");

            Socks5AuthRelay? relay;
            string? proxyArg;
            string proxyScheme = string.Empty;
            string proxyConnectHost = string.Empty;
            try
            {
                proxyArg = BuildProxyArgument(profile, out relay, out proxyScheme, out proxyConnectHost);
            }
            catch
            {
                // Không khởi động được relay xác thực cục bộ (vd. hết cổng) - không nên chặn việc mở Chrome
                // hoàn toàn, coi như không có proxy còn hơn crash; người dùng sẽ thấy Chrome mở kết nối trực
                // tiếp và có thể kiểm tra lại proxy trong hồ sơ.
                proxyArg = null;
                relay = null;
            }

            if (proxyArg != null)
            {
                startInfo.ArgumentList.Add(proxyArg);
                AppendDnsArguments(startInfo.ArgumentList, proxyScheme, proxyConnectHost);
            }

            foreach (var url in profile.StartUrls)
            {
                if (!string.IsNullOrWhiteSpace(url))
                    startInfo.ArgumentList.Add(url);
            }

            // Ghi log dòng lệnh Chrome thực sự được dùng (đặc biệt là có/không có --proxy-server và giá trị
            // chính xác của nó) để dễ đối chiếu khi proxy "hình như" không được áp dụng - xem file log tại
            // %AppData%\ManageLogin\launch.log sau khi mở hồ sơ.
            LogLaunch(profile, proxyArg, relay != null, startInfo.ArgumentList);

            Process process;
            try
            {
                process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException("Không thể khởi động tiến trình Chrome.");
            }
            catch
            {
                relay?.Dispose();
                throw;
            }

            RunningProcesses[profile.Id] = process;
            if (relay != null)
                ActiveProxyRelays[profile.Id] = relay;

            process.EnableRaisingEvents = true;
            process.Exited += (_, _) =>
            {
                RunningProcesses.TryRemove(profile.Id, out _);
                if (ActiveProxyRelays.TryRemove(profile.Id, out var finishedRelay))
                    finishedRelay.Dispose();
            };

            return process;
        }

        /// <summary>
        /// Dựng tham số "--proxy-server" từ ProxySource/ProxyProtocol/ProxyAddress đã lưu.
        /// Chấp nhận địa chỉ dạng "host:port" hoặc "host:port:user:pass" (giống định dạng khi tạo hồ sơ).
        ///
        /// Chrome không hỗ trợ nhúng user:pass vào "--proxy-server" cho SOCKS5 (giới hạn có thật của
        /// Chrome). Đã xác nhận thực tế: cùng một proxy SOCKS5 có xác thực, OmniLogin kết nối được còn
        /// Chrome (qua ManageLogin) thì không - vì OmniLogin tự xác thực thay Chrome. Nên nếu proxy là
        /// SOCKS5 và có username/password, ta khởi động một <see cref="Socks5AuthRelay"/> cục bộ tự xác
        /// thực với proxy thật, rồi trỏ Chrome vào relay này (127.0.0.1, không cần đăng nhập) thay vì trỏ
        /// thẳng vào proxy thật. `relay` trả ra ngoài để Launch() biết cần dừng nó khi Chrome thoát.
        ///
        /// Lấy ProxyAddress làm tín hiệu chính (có địa chỉ = người dùng muốn dùng proxy này), thay vì chỉ
        /// dựa vào nhãn ProxySource: một số hồ sơ cũ có thể bị lưu với ProxyAddress đã nhập nhưng
        /// ProxySource vẫn còn là "Không dùng proxy" (vd. do quên đổi Nguồn) - nếu chỉ xét ProxySource thì
        /// Chrome sẽ mở kết nối trực tiếp một cách âm thầm dù người dùng đã nhập proxy, rất khó nhận ra.
        /// </summary>
        private static string? BuildProxyArgument(ProfileStorageItem profile, out Socks5AuthRelay? relay, out string scheme, out string connectHost)
        {
            relay = null;
            scheme = string.Empty;
            connectHost = string.Empty;

            if (string.IsNullOrWhiteSpace(profile.ProxyAddress))
                return null;

            var parts = profile.ProxyAddress.Trim().Split(':');
            if (parts.Length != 2 && parts.Length != 4)
                return null;

            var host = parts[0];
            if (string.IsNullOrWhiteSpace(host) || !int.TryParse(parts[1], out var port))
                return null;

            scheme = profile.ProxyProtocol?.Trim().ToLowerInvariant() switch
            {
                "socks5" => "socks5",
                "socks4" => "socks4",
                "https" => "https",
                _ => "http",
            };

            if (scheme == "socks5" && parts.Length == 4 &&
                !string.IsNullOrWhiteSpace(parts[2]) && !string.IsNullOrWhiteSpace(parts[3]))
            {
                relay = Socks5AuthRelay.Start(host, port, parts[2], parts[3]);
                connectHost = "127.0.0.1";
                return $"--proxy-server=socks5://127.0.0.1:{relay.LocalPort}";
            }

            connectHost = host;
            return $"--proxy-server={scheme}://{host}:{port}";
        }

        /// <summary>
        /// Áp dụng cấu hình DNS chung của "Xoay Proxy" (xem RotatingProxySettingsService/RotatingProxyView.xaml)
        /// khi hồ sơ dùng proxy SOCKS5 và dịch vụ này đang bật:
        /// - "Qua Proxy" (mặc định, khuyến nghị): buộc Chrome không tự tra DNS cục bộ cho bất kỳ host nào
        ///   ngoài chính proxy, để toàn bộ tên miền phải được SOCKS5 tra hộ (remote DNS) - tránh lộ vị trí
        ///   thật qua ISP. Cơ chế này hoạt động ổn định trên mọi bản Chrome.
        /// - DNS provider cụ thể: thử ép Chrome dùng DNS-over-HTTPS tới provider đó. Đây là best-effort -
        ///   một số bản Chrome có thể bỏ qua cờ này vì Secure DNS hiện thường do policy/Preferences kiểm
        ///   soát chứ không phải command-line, nên không đảm bảo có hiệu lực 100% trên mọi máy.
        /// </summary>
        private static void AppendDnsArguments(System.Collections.Generic.IList<string> args, string scheme, string connectHost)
        {
            if (!string.Equals(scheme, "socks5", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(connectHost))
                return;

            var settings = RotatingProxySettingsService.Load();
            if (!settings.Enabled)
                return;

            if (string.Equals(settings.DnsMode, "Custom", StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(settings.CustomDnsHost))
            {
                args.Add($"--dns-over-https-templates=https://{settings.CustomDnsHost.Trim()}/dns-query");
                args.Add("--dns-over-https-mode=secure");
            }
            else
            {
                args.Add($"--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE {connectHost}");
                // Chrome coi --host-resolver-rules là cờ "không được hỗ trợ" nên hiện thanh cảnh báo đỏ ở đầu trang.
                // --test-type ẩn thanh cảnh báo đó (cờ vẫn có hiệu lực); chỉ thêm khi cần cờ trên để không ảnh hưởng profile khác.
                args.Add("--test-type");
            }
        }

        /// <summary>
        /// Ghi 1 dòng vào %AppData%\ManageLogin\launch.log mô tả chính xác dòng lệnh Chrome vừa dùng để mở
        /// hồ sơ (bao gồm cả --proxy-server nếu có). Mục đích: khi nghi ngờ "proxy không được áp dụng",
        /// mở file này lên xem là biết ngay app có thực sự gửi --proxy-server cho Chrome hay không -
        /// nếu log cho thấy --proxy-server đã đúng mà Chrome vẫn ra IP thật, thì lỗi nằm ở phía
        /// proxy/mạng chứ không phải ở ManageLogin. Ghi log là best-effort, lỗi thì bỏ qua.
        /// </summary>
        private static void LogLaunch(ProfileStorageItem profile, string? proxyArg, bool usedAuthRelay, System.Collections.Generic.IList<string> args)
        {
            try
            {
                var logPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "launch.log");
                Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);

                var proxyDesc = proxyArg == null
                    ? "(không dùng proxy)"
                    : usedAuthRelay
                        ? $"{proxyArg} (qua relay xác thực cục bộ vì proxy thật là \"{profile.ProxyAddress}\" có username/password)"
                        : proxyArg;
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Mở hồ sơ #{profile.Id} \"{profile.Name}\" - " +
                           $"ProxySource=\"{profile.ProxySource}\" ProxyProtocol=\"{profile.ProxyProtocol}\" ProxyAddress=\"{profile.ProxyAddress}\" - " +
                           $"{proxyDesc} - Args: {string.Join(' ', args)}{Environment.NewLine}";

                File.AppendAllText(logPath, line);
            }
            catch
            {
                // Ghi log thất bại (vd. không có quyền ghi) - không nên chặn việc mở Chrome vì lỗi này.
            }
        }

        /// <summary>Tìm chrome.exe ở các vị trí cài đặt phổ biến trên Windows, sau đó thử trong PATH.</summary>
        private static bool TryFindChromeExecutable(out string chromePath)
        {
            var candidates = new[]
            {
                Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\Google\Chrome\Application\chrome.exe"),
                Environment.ExpandEnvironmentVariables(@"%ProgramFiles(x86)%\Google\Chrome\Application\chrome.exe"),
                Environment.ExpandEnvironmentVariables(@"%LocalAppData%\Google\Chrome\Application\chrome.exe"),
            };

            var found = candidates.FirstOrDefault(File.Exists);
            if (found != null)
            {
                chromePath = found;
                return true;
            }

            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var dir in pathEnv.Split(Path.PathSeparator))
            {
                string candidate;
                try
                {
                    candidate = Path.Combine(dir, "chrome.exe");
                }
                catch (ArgumentException)
                {
                    continue; // entry PATH không hợp lệ, bỏ qua.
                }

                if (File.Exists(candidate))
                {
                    chromePath = candidate;
                    return true;
                }
            }

            chromePath = string.Empty;
            return false;
        }
    }
}
