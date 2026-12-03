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
        private static Task<string>? _download;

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
                    // Tải ngay trên luồng nền (không dùng await để tránh chờ UI khi thoát); cài khi đóng app.
                    _download = Task.Run(() => UpdateService.DownloadAsync(manifest, null));
                    ToastService.Instance.Success("Đang tải bản cập nhật. Sẽ cài khi bạn đóng ManageLogin.");
                },
                title: "Có bản cập nhật mới");
        }

        /// <summary>Gọi khi app thoát. Nếu người dùng đã bấm cập nhật thì tải và chạy bộ cài.</summary>
        public static void InstallPendingOnExit()
        {
            if (_download is null) return;
            try
            {
                // Nếu tải chưa xong thì chờ ở đây; luồng nền không cần UI nên không bị treo.
                var path = _download.GetAwaiter().GetResult();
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
