using System.Windows;
using ManageLogin.tools.tikTok.model;

namespace ManageLogin.tools.tikTok.view
{
    /// <summary>Hộp thoại nhập proxy cho cửa sổ TikTok Keyword. <see cref="Result"/> có giá trị khi người dùng bấm Lưu.</summary>
    public partial class TikTokProxyDialog : Window
    {
        public TikTokProxySettings? Result { get; private set; }

        public TikTokProxyDialog(TikTokProxySettings current)
        {
            InitializeComponent();

            EnabledBox.IsChecked = current.Enabled;
            ProtocolBox.SelectedIndex = Math.Max(0, Array.IndexOf(TikTokProxySettings.Protocols, current.Protocol));
            HostBox.Text = current.Host;
            PortBox.Text = current.Port > 0 ? current.Port.ToString() : string.Empty;
            UserBox.Text = current.Username;
            PassBox.Password = current.Password;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var proxy = new TikTokProxySettings
            {
                Enabled = EnabledBox.IsChecked == true,
                Protocol = TikTokProxySettings.Protocols[Math.Max(0, ProtocolBox.SelectedIndex)],
                Host = HostBox.Text.Trim(),
                Port = int.TryParse(PortBox.Text.Trim(), out var port) ? port : 0,
                Username = UserBox.Text.Trim(),
                Password = PassBox.Password,
            };

            if (proxy.Enabled)
            {
                if (string.IsNullOrWhiteSpace(proxy.Host) || proxy.Port is < 1 or > 65535)
                {
                    MessageBox.Show(this, "Hãy nhập Host và Port hợp lệ (Port từ 1 đến 65535).", "Proxy", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (proxy.Protocol != "socks5" && proxy.HasAuth)
                {
                    MessageBox.Show(this,
                        "Proxy HTTP/HTTPS có tài khoản chưa được hỗ trợ trong cửa sổ TikTok. Hãy chọn SOCKS5 hoặc bỏ tên đăng nhập.",
                        "Proxy", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            Result = proxy;
            DialogResult = true;
        }
    }
}
