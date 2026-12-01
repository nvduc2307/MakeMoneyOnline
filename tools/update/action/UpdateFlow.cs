using ManageLogin.tools.update.model;
using ManageLogin.tools.update.view;

namespace ManageLogin.tools.update.action
{
    /// <summary>
    /// Bắt buộc cập nhật: nếu có bản mới thì hiện cửa sổ bắt buộc và chặn app.
    /// Không kiểm tra được (mất mạng, lỗi máy chủ) thì cho dùng tiếp.
    /// </summary>
    public static class UpdateFlow
    {
        /// <summary>Trả về true nếu được tiếp tục dùng app. False nếu người dùng thoát ở cửa sổ cập nhật.</summary>
        public static async Task<bool> EnsureUpToDateAsync()
        {
#if DEBUG
            // Bản dev (build Debug, chạy từ Visual Studio) không kiểm tra cập nhật.
            return true;
#endif
            var manifest = await UpdateService.CheckAsync();
            if (manifest is null) return true;

            var window = new UpdateRequiredWindow(manifest);
            window.ShowDialog();
            return false;
        }
    }
}
