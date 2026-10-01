using System;
using System.IO;
using System.Text.Json;
using ManageLogin.tools.manage.model;

namespace ManageLogin.tools.manage.action
{
    /// <summary>Đọc/ghi cấu hình chung của "Xoay Proxy" (RotatingProxySettingsData) vào file JSON,
    /// cùng chỗ với profiles.json - xem ProfileStorageService cho pattern tương tự.</summary>
    public static class RotatingProxySettingsService
    {
        private static readonly string FolderPath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin");

        private static readonly string FilePath = Path.Combine(FolderPath, "rotating-proxy-settings.json");

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        public static RotatingProxySettingsData Load()
        {
            if (!File.Exists(FilePath))
                return new RotatingProxySettingsData();

            try
            {
                var json = File.ReadAllText(FilePath);
                return JsonSerializer.Deserialize<RotatingProxySettingsData>(json, JsonOptions) ?? new RotatingProxySettingsData();
            }
            catch
            {
                // File hỏng/không đọc được - dùng mặc định thay vì làm crash ứng dụng.
                return new RotatingProxySettingsData();
            }
        }

        public static void Save(RotatingProxySettingsData data)
        {
            Directory.CreateDirectory(FolderPath);
            var json = JsonSerializer.Serialize(data, JsonOptions);
            File.WriteAllText(FilePath, json);
        }
    }
}
