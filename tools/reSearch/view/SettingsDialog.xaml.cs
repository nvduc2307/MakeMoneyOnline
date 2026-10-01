using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using ManageLogin.tools.reSearch.action;
using ManageLogin.tools.reSearch.viewModel;

namespace ManageLogin.tools.reSearch.view
{
    /// <summary>Hộp thoại chọn tài khoản AI (Gemini hoặc Claude), API key và mô hình.</summary>
    public partial class SettingsDialog : Window
    {
        private readonly AiSettingsViewModel _settings;

        public SettingsDialog(AiSettingsViewModel settings)
        {
            InitializeComponent();
            _settings = settings;
            ProviderBox.SelectedValue = settings.Provider;   // kích hoạt ProviderBox_SelectionChanged
        }

        private string SelectedProvider => (string)ProviderBox.SelectedValue;

        /// <summary>Đổi nhà cung cấp: nạp lại model, gợi ý model, trạng thái key và ghi chú của nhà cung cấp đó.</summary>
        private void ProviderBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ProviderBox.SelectedValue is not string provider) return;

            ModelBox.ItemsSource = AiProviders.SuggestedModels(provider);
            ModelBox.Text = _settings.GetModel(provider);
            KeyBox.Clear();
            ErrorText.Text = "";

            KeySection.Visibility = AiProviders.RequiresKey(provider) ? Visibility.Visible : Visibility.Collapsed;
            KeyStatus.Text = _settings.HasKeyFor(provider) ? "Đã lưu key (để trống nếu muốn giữ nguyên). " : "Chưa có key. ";
            KeyLinkText.Text = "Lấy API key";
            KeyLink.NavigateUri = new Uri(AiProviders.KeyHelpUrl(provider));

            Note.Text = provider == AiProviders.CodexCli
                ? "Dùng Codex (ứng dụng ChatGPT/Codex) đã đăng nhập sẵn bằng tài khoản ChatGPT trên máy, tính vào hạn mức gói ChatGPT của bạn. Chạy chậm hơn API vài giây. \"mặc định\" nghĩa là để Codex tự chọn model."
                : provider == AiProviders.ClaudeCli
                ? "Dùng lệnh `claude` (Claude Code) đã đăng nhập sẵn trên máy, tính vào hạn mức gói Pro/Max của bạn. Chạy chậm hơn API vài giây; nếu chưa đăng nhập, hãy chạy `claude` trong terminal một lần."
                : provider == AiProviders.Claude
                ? "Claude API cần API key riêng ở console.anthropic.com (tính tiền theo lượng dùng). Muốn dùng gói Pro/Max thì chọn Claude Code."
                : "Đăng nhập Google rồi tạo API key ở Google AI Studio (có gói miễn phí, giới hạn số lượt gọi).";
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var error = _settings.Apply(SelectedProvider, KeyBox.Password, ModelBox.Text);
            if (error != null)
            {
                ErrorText.Text = error;
                return;
            }
            DialogResult = true;
        }

        private void KeyLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            e.Handled = true;
        }
    }
}
