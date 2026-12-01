using System.ComponentModel;
using System.Windows;
using ManageLogin.tools.update.action;
using ManageLogin.tools.update.model;

namespace ManageLogin.tools.update.view
{
    /// <summary>
    /// Cửa sổ bắt buộc khi có bản mới: không có nút bỏ qua. Người dùng cập nhật, hoặc thoát app.
    /// Đóng cửa sổ khi đang tải thì không cho.
    /// </summary>
    public partial class UpdateRequiredWindow : Window
    {
        private readonly UpdateManifest _manifest;
        private bool _busy;

        public UpdateRequiredWindow(UpdateManifest manifest)
        {
            InitializeComponent();
            _manifest = manifest;
            VersionText.Text = $"ManageLogin {manifest.Version} đã có (bạn đang dùng {UpdateService.CurrentVersion.ToString(3)}).";
            NotesText.Text = manifest.Notes;
            NotesBox.Visibility = string.IsNullOrWhiteSpace(manifest.Notes) ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Kéo thẻ để di chuyển cửa sổ (không có thanh tiêu đề).</summary>
        private void Card_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ChangedButton == System.Windows.Input.MouseButton.Left && !_busy) DragMove();
        }

        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true);
            Bar.Visibility = Visibility.Visible;
            StatusText.Text = "Đang tải bản cập nhật...";
            try
            {
                var progress = new Progress<double>(p =>
                {
                    Bar.Value = p * 100;
                    StatusText.Text = $"Đang tải bản cập nhật... {p:P0}";
                });
                var path = await UpdateService.DownloadAsync(_manifest, progress);
                StatusText.Text = "Đang chạy bộ cài...";
                UpdateService.RunInstaller(path);
                // Bộ cài thay file rồi mở lại app sau khi xong.
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                SetBusy(false);
                Bar.Visibility = Visibility.Collapsed;
                StatusText.Text = $"Không thể cập nhật: {ex.Message}";
            }
        }

        private void Exit_Click(object sender, RoutedEventArgs e) => Close();

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                return;
            }
            base.OnClosing(e);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            UpdateButton.IsEnabled = !busy;
            ExitButton.IsEnabled = !busy;
        }
    }
}
