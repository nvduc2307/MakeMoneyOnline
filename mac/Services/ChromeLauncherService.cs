using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using ManageLogin.tools.manage.model;

namespace ManageLogin.tools.manage.action
{
    /// <summary>
    /// Bản macOS của ChromeLauncherService (bản Windows nằm ở tools/manage/action): mỗi profile có một
    /// user-data-dir riêng và được mở bằng một tiến trình Chrome riêng. Khác bản Windows ở chỗ tìm Chrome
    /// trong /Applications và đóng Chrome bằng SIGTERM (CloseMainWindow không có tác dụng trên macOS).
    /// </summary>
    public static class ChromeLauncherService
    {
        private static readonly string ProfilesRootPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "ChromeProfiles");

        private static readonly ConcurrentDictionary<int, Process> RunningProcesses = new();
        private static readonly ConcurrentDictionary<int, Socks5AuthRelay> ActiveProxyRelays = new();

        [DllImport("libc", SetLastError = true)]
        private static extern int kill(int pid, int sig);

        private const int SigTerm = 15;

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
            }

            RunningProcesses.TryRemove(profileId, out _);
            return false;
        }

        /// <summary>Đóng Chrome của một profile: SIGTERM trước (Chrome tự lưu phiên rồi thoát), sau 5 giây chưa thoát thì buộc kết thúc.</summary>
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

                if (kill(process.Id, SigTerm) != 0)
                    process.Kill();

                Task.Run(() =>
                {
                    try
                    {
                        if (!process.WaitForExit(5000) && !process.HasExited)
                            process.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                    }
                });

                return true;
            }
            catch (InvalidOperationException)
            {
                RunningProcesses.TryRemove(profileId, out _);
                return false;
            }
        }

        public static string EnsureProfileDataDirectory(int profileId)
        {
            var dir = Path.Combine(ProfilesRootPath, profileId.ToString());
            Directory.CreateDirectory(dir);
            return dir;
        }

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
            }
        }

        public static Process Launch(ProfileStorageItem profile)
        {
            if (IsRunning(profile.Id))
                throw new InvalidOperationException($"Hồ sơ \"{profile.Name}\" đang mở rồi.");

            if (!TryFindChromeExecutable(out var chromePath))
                throw new InvalidOperationException(
                    "Không tìm thấy Google Chrome trên máy này. Vui lòng cài Chrome vào thư mục /Applications rồi thử lại.");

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

        /// <summary>Dựng "--proxy-server"; proxy SOCKS5 có user/pass đi qua Socks5AuthRelay cục bộ vì Chrome không tự xác thực SOCKS5.</summary>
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

        /// <summary>Cấu hình DNS của "Xoay Proxy" khi profile dùng SOCKS5 (giống bản Windows).</summary>
        private static void AppendDnsArguments(IList<string> args, string scheme, string connectHost)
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
                // Ẩn thanh cảnh báo "unsupported command-line flag" của Chrome (cờ trên vẫn có hiệu lực).
                args.Add("--test-type");
            }
        }

        /// <summary>Ghi dòng lệnh Chrome vừa dùng vào ~/.config/ManageLogin/launch.log để đối chiếu khi nghi ngờ proxy không được áp dụng.</summary>
        private static void LogLaunch(ProfileStorageItem profile, string? proxyArg, bool usedAuthRelay, IList<string> args)
        {
            try
            {
                var logPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "launch.log");
                Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);

                var proxyDesc = proxyArg == null
                    ? "(không dùng proxy)"
                    : usedAuthRelay ? $"{proxyArg} (qua relay xác thực cục bộ)" : proxyArg;
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Mở hồ sơ #{profile.Id} \"{profile.Name}\" - " +
                           $"ProxySource=\"{profile.ProxySource}\" ProxyProtocol=\"{profile.ProxyProtocol}\" - " +
                           $"{proxyDesc} - Args: {string.Join(' ', args)}{Environment.NewLine}";
                File.AppendAllText(logPath, line);
            }
            catch
            {
            }
        }

        /// <summary>Tìm Chrome (hoặc Chromium) trong /Applications và ~/Applications.</summary>
        private static bool TryFindChromeExecutable(out string chromePath)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var candidates = new[]
            {
                "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
                Path.Combine(home, "Applications/Google Chrome.app/Contents/MacOS/Google Chrome"),
                "/Applications/Chromium.app/Contents/MacOS/Chromium",
                Path.Combine(home, "Applications/Chromium.app/Contents/MacOS/Chromium"),
            };

            var found = candidates.FirstOrDefault(File.Exists);
            chromePath = found ?? string.Empty;
            return found != null;
        }
    }
}
