using System.Text.Json.Serialization;

namespace ManageLogin.tools.manage.model
{
    /// <summary>Cấu hình chung của tính năng "Xoay Proxy" (xem RotatingProxyView.xaml), lưu vào
    /// %AppData%/ManageLogin/rotating-proxy-settings.json - áp dụng cho mọi hồ sơ đang dùng proxy SOCKS5,
    /// không phải cấu hình riêng của từng hồ sơ.</summary>
    public class RotatingProxySettingsData
    {
        /// <summary>Đồng bộ với nút "Bật lên"/"Trạng thái dịch vụ" ở đầu màn Xoay Proxy - chỉ áp dụng
        /// cấu hình DNS bên dưới khi dịch vụ đang bật.</summary>
        [JsonPropertyName("enabled")]
        public bool Enabled { get; set; }

        /// <summary>"ViaProxy" = buộc DNS tra qua proxy SOCKS5 (mặc định, khuyến nghị).
        /// "Custom" = ép dùng DNS-over-HTTPS tới CustomDnsHost.</summary>
        [JsonPropertyName("dnsMode")]
        public string DnsMode { get; set; } = "ViaProxy";

        /// <summary>Host/IP DNS-over-HTTPS dùng khi DnsMode = "Custom" (vd. "dns.google", "9.9.9.9").</summary>
        [JsonPropertyName("customDnsHost")]
        public string CustomDnsHost { get; set; } = string.Empty;
    }
}
