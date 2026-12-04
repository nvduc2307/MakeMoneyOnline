using System.IO;

namespace ManageLogin.tools.proxifier.action;

// Ghi nhật ký ra file (tiến trình elevated không có cửa sổ console để xem).
public static class Log
{
    private static readonly object Gate = new();
    private static string? _file;

    public static void Init(string path) => _file = path;

    public static void Info(string msg) => Write($"{DateTime.Now:HH:mm:ss} {msg}");
    public static void Warn(string msg) => Write($"{DateTime.Now:HH:mm:ss} [WARN] {msg}");

    private static void Write(string line)
    {
        if (_file is null) return;
        lock (Gate)
        {
            try { File.AppendAllText(_file, line + Environment.NewLine); }
            catch (IOException) { }
        }
    }
}
