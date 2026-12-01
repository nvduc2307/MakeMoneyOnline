namespace ManageLogin.tools.tikTok.model
{
    /// <summary>
    /// Proxy dùng cho cửa sổ TikTok Keyword. Nên chọn proxy Hoa Kỳ để xem đúng thị trường Mỹ.
    /// Tắt proxy thì kết nối trực tiếp.
    /// </summary>
    public sealed class TikTokProxySettings
    {
        /// <summary>Giao thức được hỗ trợ. HTTP/HTTPS chỉ dùng được khi không có user/pass (xem TikTokBrowserSession).</summary>
        public static readonly string[] Protocols = { "socks5", "http", "https" };

        public bool Enabled { get; set; }
        public string Protocol { get; set; } = "socks5";
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;

        /// <summary>Đang dùng proxy thật sự (bật và đã nhập host + port hợp lệ).</summary>
        public bool IsActive => Enabled && !string.IsNullOrWhiteSpace(Host) && Port is > 0 and <= 65535;

        public bool HasAuth => !string.IsNullOrEmpty(Username);

        /// <summary>Mô tả ngắn cho thanh trạng thái. Không hiện mật khẩu.</summary>
        public string Summary => IsActive
            ? $"{Protocol}://{Host}:{Port}" + (HasAuth ? " (có tài khoản)" : string.Empty)
            : "Kết nối trực tiếp";

        /// <summary>Khóa định danh cấu hình: dùng để cache môi trường trình duyệt và tách thư mục dữ liệu theo proxy.</summary>
        public string Key => IsActive ? $"{Protocol}|{Host}|{Port}|{Username}|{Password}" : "direct";

        public TikTokProxySettings Clone() => (TikTokProxySettings)MemberwiseClone();
    }
}
