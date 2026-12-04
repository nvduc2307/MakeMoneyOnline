using System.Configuration;
using System.Data;
using System.Windows;
using ManageLogin.tools.proxifier.action;

namespace ManageLogin
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // Proxifier: tiến trình được nâng quyền chỉ chạy engine rồi thoát, không mở cửa sổ.
            if (e.Args.Length == 2 && e.Args[0] == ProxifierService.EngineArg)
            {
                string dir = e.Args[1];
                Shutdown(Task.Run(() => ProxifierService.RunEngine(dir)).GetAwaiter().GetResult());
                return;
            }
            if (e.Args.Length == 2 && e.Args[0] == ProxifierService.SelfTestArg)
            {
                string dir = e.Args[1];
                Shutdown(Task.Run(() => ProxifierService.RunSelfTest(dir)).GetAwaiter().GetResult());
                return;
            }

            // WebView2 mặc định ghi dữ liệu cạnh file exe (Program Files khi đã cài, không có quyền ghi)
            // nên không khởi tạo được trình duyệt nhúng của Find Product/Google Trends. Chuyển sang LocalAppData.
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER")))
            {
                var dataDir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ManageLogin", "WebView2");
                System.IO.Directory.CreateDirectory(dataDir);
                Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", dataDir);
            }

            // Mọi cửa sổ dùng chung một icon với file exe/bộ cài
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((s, _) =>
                {
                    if (s is Window w && w.Icon == null)
                        w.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(
                            new Uri("pack://application:,,,/app.ico"));
                }));
            base.OnStartup(e);
            // Người dùng đã chọn cập nhật thì bộ cài chạy sau khi app đóng.
            Exit += (_, _) => ManageLogin.tools.update.action.UpdateFlow.InstallPendingOnExit();
            _ = StartAsync();
        }

        /// <summary>Khôi phục phiên đã lưu; không có thì hiện màn hình đăng nhập. Thoát app nếu không đăng nhập được.</summary>
        private async Task StartAsync()
        {
            try
            {
                // Có phiên đã lưu thì phải hỏi máy chủ (mất vài giây): hiện cửa sổ chờ để app không trông như treo.
                ManageLogin.tools.login.view.SplashView? splash = null;
                if (ManageLogin.tools.login.action.AuthService.HasSavedSession())
                {
                    splash = new ManageLogin.tools.login.view.SplashView();
                    splash.Show();
                }

                ManageLogin.tools.login.model.AuthResult restored;
                try
                {
                    restored = await ManageLogin.tools.login.action.AuthService.TryRestoreAsync();
                }
                finally
                {
                    splash?.Close();
                }

                if (!restored.IsSuccess)
                {
                    var login = new ManageLogin.tools.login.view.LoginView();
                    if (!string.IsNullOrWhiteSpace(restored.Message)) login.ShowNotice(restored.Message);
                    if (login.ShowDialog() != true)
                    {
                        Shutdown();
                        return;
                    }
                }

                // Đăng nhập thành công (hoặc khôi phục được phiên) thì mở trang quản lý.
                var main = new ManageLogin.tools.manage.view.ManageView();
                MainWindow = main;
                ShutdownMode = ShutdownMode.OnMainWindowClose;
                main.Show();
                main.Activate();

                // Kiểm tra bản mới chạy nền, không chặn việc dùng app.
                _ = ManageLogin.tools.update.action.UpdateFlow.CheckOnStartupAsync();
            }
            catch (Exception ex)
            {
                // StartAsync chạy nền: nếu không bắt lỗi ở đây, app sẽ treo không cửa sổ mà không báo gì.
                MessageBox.Show($"Không thể khởi động ứng dụng:\n{ex.Message}", "ManageLogin",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
            }
        }
    }

}
