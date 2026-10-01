using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ManageLogin.tools.manage.model;

namespace ManageLogin.tools.manage.action
{
    /// <summary>
    /// Đọc / ghi danh sách profile vào file JSON tại %AppData%/ManageLogin/profiles.json.
    /// </summary>
    public static class ProfileStorageService
    {
        private static readonly string FolderPath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin");

        private static readonly string FilePath = Path.Combine(FolderPath, "profiles.json");

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        /// <summary>Đọc toàn bộ dữ liệu profile từ file. Trả về đối tượng mặc định nếu file chưa tồn tại.</summary>
        public static ProfileStorageRoot Load()
        {
            if (!File.Exists(FilePath))
                return new ProfileStorageRoot();

            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<ProfileStorageRoot>(json, JsonOptions) ?? new ProfileStorageRoot();
        }

        /// <summary>Ghi toàn bộ dữ liệu profile ra file.</summary>
        public static void Save(ProfileStorageRoot data)
        {
            Directory.CreateDirectory(FolderPath);
            var json = JsonSerializer.Serialize(data, JsonOptions);
            File.WriteAllText(FilePath, json);
        }

        /// <summary>Thêm một profile mới, tự tăng ID, ghi file và trả về item vừa thêm.</summary>
        public static ProfileStorageItem AddProfile(ProfileStorageItem item)
        {
            var data = Load();
            item.Id = data.NextId;
            data.NextId++;
            data.Profiles.Add(item);
            Save(data);
            return item;
        }

        /// <summary>Tìm dữ liệu đầy đủ của một profile theo Id (vd. để lấy proxy/URL khi mở Chrome). Trả về null nếu không thấy.</summary>
        public static ProfileStorageItem? GetById(int id)
        {
            var data = Load();
            return data.Profiles.FirstOrDefault(p => p.Id == id);
        }

        /// <summary>Ghi đè dữ liệu một profile đã có (giữ nguyên Id), dùng khi bấm "Cập nhật" ở hộp thoại chỉnh sửa.
        /// Trả về false nếu không tìm thấy Id để cập nhật.</summary>
        public static bool UpdateProfile(ProfileStorageItem item)
        {
            var data = Load();
            var index = data.Profiles.FindIndex(p => p.Id == item.Id);
            if (index < 0) return false;

            data.Profiles[index] = item;
            Save(data);
            return true;
        }

        /// <summary>Xóa một profile khỏi file lưu trữ theo Id. Trả về true nếu tìm thấy và đã xóa.</summary>
        public static bool RemoveProfile(int id)
        {
            var data = Load();
            int removed = data.Profiles.RemoveAll(p => p.Id == id);
            if (removed > 0)
                Save(data);
            return removed > 0;
        }

        /// <summary>Xóa nhiều profile cùng lúc theo danh sách Id (chỉ ghi file một lần cho hiệu quả).</summary>
        public static void RemoveProfiles(IEnumerable<int> ids)
        {
            var idSet = new HashSet<int>(ids);
            if (idSet.Count == 0) return;

            var data = Load();
            int removed = data.Profiles.RemoveAll(p => idSet.Contains(p.Id));
            if (removed > 0)
                Save(data);
        }
    }
}
