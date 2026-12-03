using System.Windows;
using ManageLogin.tools.common;
using ManageLogin.tools.update.model;

namespace ManageLogin.tools.update.action
{
    /// <summary>
    /// Cập nhật không chặn việc dùng app: sau khi vào app thì hiện toast có nút.
    /// Bấm nút thì đánh dấu; khi app thoát thì tải và chạy bộ cài. Lần mở sau là bản mới.
    /// </summary>
    public static class UpdateFlow
    {
        private static UpdateManifest? _pending;

        /// <summary>Gọi sau khi vào app. Có bản mới thì hiện toast có nút "Cập nhật ngay".</summary>
        public static async Task CheckOnStartupAsync()
        {
#if DEBUG
            // Bản dev (build Debug, chạy từ Visual Studio) không kiểm tra cập nhật.
            return;
#endif
            var manifest = await UpdateService.CheckAsync();
            if (manifest is null) return;

            ToastService.Instance.ShowAction(
                $"ManageLogin {manifest.Version} · bạn đang dùng {UpdateService.CurrentVersion.ToString(3)}",
                "Cập nhật ngay",
                () =>
                {
                    _pending = manifest;
                    ToastService.Instance.Success("Bản cập nhật sẽ được cài khi bạn đóng ManageLogin.");
                },
                title: "Có bản cập nhật mới");
        }

        /// <summary>Gọi khi app thoát. Nếu người dùng đã bấm cập nhật thì tải và chạy bộ cài.</summary>
        public static void InstallPendingOnExit()
        {
            if (_pending is null) return;
            try
            {
                var path = UpdateService.DownloadAsync(_pending, null).GetAwaiter().GetResult();
                UpdateService.RunInstaller(path);
            }
            catch (Exception ex)
            {
                // Không cài được thì lần mở sau app sẽ báo lại.
                MessageBox.Show($"Không thể cập nhật:\n{ex.Message}", "ManageLogin",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
