using System;
using System.Collections.Generic;
using ManageLogin.tools.login.action;
using ManageLogin.tools.login.model;

namespace ManageLogin.tools.manage.action
{
    /// <summary>
    /// Phân quyền theo vai trò trong lease đã được server ký (không tin tab Owner/Member trên màn đăng nhập).
    /// Admin (Owner) dùng mọi tool; user (Member) chỉ dùng các tool trong <see cref="UserToolKeys"/>.
    /// Không có phiên hợp lệ thì không có quyền gì. Khóa tool là ContentKey của NavItem trong ManageViewModel.
    /// </summary>
    public static class AccessControl
    {
        /// <summary>Tool user được dùng: Quản lý Profile, Quản lý nhóm, Giá vàng.</summary>
        private static readonly HashSet<string> UserToolKeys = new(StringComparer.Ordinal)
        {
            "profile",
            "groups",
            "gold-price",
        };

        public static bool IsAdmin => AuthService.CurrentSession?.AccountType == LoginAccountType.Owner;

        public static bool CanAccess(string? toolKey)
        {
            if (AuthService.CurrentSession == null) return false;
            if (IsAdmin) return true;
            return toolKey != null && UserToolKeys.Contains(toolKey);
        }
    }
}
