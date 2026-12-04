using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace ManageLogin.tools.proxifier.action;

// Điều khiển Proxifier từ ManageLogin.
// WinDivert cần quyền Administrator nên engine chạy trong một tiến trình ManageLogin.exe được nâng quyền
// (--proxifier-engine). UI và engine trao đổi qua file trong thư mục dữ liệu: config.json, status.txt, stop.flag, proxifier.log.
public static class ProxifierService
{
    public const string EngineArg = "--proxifier-engine";
    public const string SelfTestArg = "--proxifier-selftest";

    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "proxifier");

    public const string DefaultConfigJson = """
    {
      "relayPort": 34567,
      "proxies": {
        "work": { "type": "socks5", "host": "127.0.0.1", "port": 1080 }
      },
      "rules": [
        { "app": "chrome.exe", "ip": "*", "ports": "443,80", "action": "proxy:work" },
        { "app": "*", "ip": "192.168.0.0/16", "ports": "*", "action": "direct" }
      ],
      "default": "direct"
    }
    """;

    // ── Phía UI ──────────────────────────────────────────────────────────

    /// <summary>Đọc config.json; chưa có thì tạo file mặc định. Ném lỗi nếu file hỏng.</summary>
    public static AppConfig LoadConfig(string dir)
    {
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "config.json");
        if (!File.Exists(path)) File.WriteAllText(path, DefaultConfigJson);
        return AppConfig.Parse(ReadShared(path));
    }

    /// <summary>Kiểm tra cấu hình rồi mới ghi; ném lỗi nếu proxy hoặc rule sai.</summary>
    public static void SaveConfig(string dir, AppConfig cfg)
    {
        string json = JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true });
        AppConfig.Parse(json);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "config.json"), json);
    }

    /// <summary>Tên các tiến trình đang chạy (dạng chrome.exe), dùng để chọn app cho rule.</summary>
    public static List<string> RunningAppNames()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try { names.Add(p.ProcessName + ".exe"); }
            catch (InvalidOperationException) { }
            finally { p.Dispose(); }
        }
        return names.ToList();
    }

    /// <summary>Đang chạy khi engine vẫn ghi heartbeat trong 3 giây gần nhất.</summary>
    public static bool IsRunning(string dir)
    {
        string status = Path.Combine(dir, "status.txt");
        try
        {
            return File.Exists(status)
                   && ReadShared(status).StartsWith("running", StringComparison.Ordinal)
                   && DateTime.UtcNow - File.GetLastWriteTimeUtc(status) < TimeSpan.FromSeconds(3);
        }
        catch (IOException) { return false; }
    }

    /// <summary>Nâng quyền và bật engine. Windows hiện hộp UAC; hủy UAC thì ném Win32Exception (1223).</summary>
    public static void Start(string dir)
    {
        Directory.CreateDirectory(dir);
        var psi = new ProcessStartInfo(Environment.ProcessPath!, $"{EngineArg} \"{dir}\"")
        {
            UseShellExecute = true,
            Verb = "runas",
        };
        Process.Start(psi)?.Dispose();
    }

    public static void Stop(string dir)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "stop.flag"), "");
    }

    public static string ReadLogTail(string dir, int maxBytes = 64_000)
    {
        string path = Path.Combine(dir, "proxifier.log");
        if (!File.Exists(path)) return "";
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (fs.Length > maxBytes) fs.Seek(-maxBytes, SeekOrigin.End);
        using var r = new StreamReader(fs);
        return r.ReadToEnd();
    }

    // ── Phía tiến trình elevated (gọi từ App.OnStartup) ───────────────────

    /// <summary>Chạy engine tới khi có lệnh dừng hoặc lỗi. Trả về mã thoát.</summary>
    public static int RunEngine(string dir)
    {
        Directory.CreateDirectory(dir);
        string stopFlag = Path.Combine(dir, "stop.flag");
        string status = Path.Combine(dir, "status.txt");
        File.Delete(stopFlag);
        File.Delete(Path.Combine(dir, "proxifier.log"));
        Log.Init(Path.Combine(dir, "proxifier.log"));
        Log.Info("Proxifier khởi động");

        using var cts = new CancellationTokenSource();
        try
        {
            var cfg = AppConfig.Parse(File.ReadAllText(Path.Combine(dir, "config.json")));
            var flows = new FlowTable();
            var capture = new Capture(cfg, flows);

            // Heartbeat để UI biết engine còn sống; cũng là nơi nhận lệnh dừng từ UI.
            _ = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    if (File.Exists(stopFlag))
                    {
                        Log.Info("Nhận lệnh dừng");
                        capture.Stop();
                        return;
                    }
                    try { File.WriteAllText(status, $"running {DateTime.UtcNow:O}"); } catch (IOException) { }
                    await Task.Delay(1000, cts.Token).ConfigureAwait(false);
                }
            }, cts.Token);

            var relay = new Relay(cfg, flows).RunAsync(cts.Token);
            _ = relay.ContinueWith(t =>
            {
                Log.Warn($"Relay lỗi: {t.Exception?.InnerException?.Message}");
                capture.Stop();
            }, TaskContinuationOptions.OnlyOnFaulted);

            Log.Info($"Đang chạy: relay 127.0.0.1:{cfg.RelayPort}, {cfg.Rules.Count} rule");
            capture.Run();
            return 0;
        }
        catch (Exception ex)
        {
            Log.Warn(ex is Win32Exception or DllNotFoundException
                ? $"Không mở được WinDivert: {ex.Message}. Cần quyền Administrator và WinDivert.dll + WinDivert64.sys cạnh ManageLogin.exe."
                : ex.Message);
            return 2;
        }
        finally
        {
            cts.Cancel();
            try { File.WriteAllText(status, "stopped"); } catch (IOException) { }
            Log.Info("Đã dừng");
        }
    }

    /// <summary>Chạy bộ kiểm tra rule và giao thức proxy (không cần quyền admin). Kết quả ghi vào proxifier.log.</summary>
    public static int RunSelfTest(string dir)
    {
        Directory.CreateDirectory(dir);
        Log.Init(Path.Combine(dir, "proxifier-selftest.log"));
        return SelfTest.RunAsync().GetAwaiter().GetResult();
    }

    private static string ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var r = new StreamReader(fs);
        return r.ReadToEnd();
    }
}
