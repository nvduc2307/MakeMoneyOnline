using System;
using System.Collections.Generic;
using System.Linq;
using ManageLogin.tools.manage.model;

namespace ManageLogin.tools.manage.action
{
    /// <summary>
    /// Đọc / ghi danh sách nhóm profile, dùng chung file JSON với ProfileStorageService
    /// (%AppData%/ManageLogin/profiles.json) để nhóm và profile luôn nhất quán với nhau.
    /// </summary>
    public static class GroupStorageService
    {
        /// <summary>ID cố định của nhóm mặc định, luôn tồn tại và không thể xóa.</summary>
        public const int DefaultGroupId = 1;

        /// <summary>Đọc toàn bộ danh sách nhóm; tự tạo "Default group" nếu file chưa có nhóm nào.</summary>
        public static List<GroupStorageItem> LoadAll()
        {
            var data = ProfileStorageService.Load();
            if (EnsureDefaultGroup(data))
                ProfileStorageService.Save(data);
            return data.Groups;
        }

        /// <summary>Thêm một nhóm mới, tự tăng ID, ghi file và trả về item vừa thêm.</summary>
        public static GroupStorageItem AddGroup(string name)
        {
            var data = ProfileStorageService.Load();
            EnsureDefaultGroup(data);

            var item = new GroupStorageItem
            {
                Id = data.NextGroupId,
                Name = name.Trim(),
                CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            };
            data.NextGroupId++;
            data.Groups.Add(item);
            ProfileStorageService.Save(data);
            return item;
        }

        /// <summary>
        /// Đổi tên một nhóm đã có; đồng thời cập nhật lại chuỗi "id: tên" của mọi profile đang thuộc
        /// nhóm này để bảng "Quản lý Profile" hiển thị đúng tên mới ngay lập tức.
        /// Trả về false nếu không tìm thấy Id để cập nhật.
        /// </summary>
        public static bool RenameGroup(int id, string newName)
        {
            var data = ProfileStorageService.Load();
            var group = data.Groups.FirstOrDefault(g => g.Id == id);
            if (group == null) return false;

            group.Name = newName.Trim();

            foreach (var profile in data.Profiles.Where(p => ExtractGroupId(p.Group) == id))
                profile.Group = FormatGroupLabel(group);

            ProfileStorageService.Save(data);
            return true;
        }

        /// <summary>
        /// Xóa nhiều nhóm cùng lúc (không cho xóa nhóm mặc định); các profile thuộc nhóm bị xóa
        /// sẽ được chuyển về nhóm mặc định thay vì để trống.
        /// </summary>
        public static void RemoveGroups(IEnumerable<int> ids)
        {
            var idSet = new HashSet<int>(ids);
            idSet.Remove(DefaultGroupId);
            if (idSet.Count == 0) return;

            var data = ProfileStorageService.Load();
            EnsureDefaultGroup(data);
            var defaultGroup = data.Groups.First(g => g.Id == DefaultGroupId);

            foreach (var profile in data.Profiles.Where(p => idSet.Contains(ExtractGroupId(p.Group) ?? -1)))
                profile.Group = FormatGroupLabel(defaultGroup);

            int removed = data.Groups.RemoveAll(g => idSet.Contains(g.Id));
            if (removed > 0)
                ProfileStorageService.Save(data);
        }

        /// <summary>Nhãn hiển thị/lưu trữ thống nhất cho một nhóm, dạng "id: Tên nhóm" (dùng trong ComboBox chọn nhóm và ProfileStorageItem.Group).</summary>
        public static string FormatGroupLabel(GroupStorageItem group) => $"{group.Id}: {group.Name}";

        /// <summary>Lấy Id nhóm từ chuỗi "id: Tên nhóm" đã lưu trong ProfileStorageItem.Group. Trả về null nếu không đọc được.</summary>
        public static int? ExtractGroupId(string? groupLabel)
        {
            if (string.IsNullOrWhiteSpace(groupLabel)) return null;

            var separatorIndex = groupLabel.IndexOf(':');
            var idPart = separatorIndex > 0 ? groupLabel[..separatorIndex] : groupLabel;
            return int.TryParse(idPart.Trim(), out var id) ? id : null;
        }

        /// <summary>Tạo nhóm "Default group" (Id=1) nếu chưa có nhóm nào. Trả về true nếu vừa tạo (cần Save).</summary>
        private static bool EnsureDefaultGroup(ProfileStorageRoot data)
        {
            if (data.Groups.Count > 0) return false;

            data.Groups.Add(new GroupStorageItem
            {
                Id = DefaultGroupId,
                Name = "Default group",
                CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            });
            data.NextGroupId = Math.Max(data.NextGroupId, DefaultGroupId + 1);
            return true;
        }
    }
}
