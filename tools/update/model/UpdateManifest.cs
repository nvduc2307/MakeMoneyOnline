using System.Text.Json.Serialization;

namespace ManageLogin.tools.update.model
{
    /// <summary>
    /// Nội dung file latest.json đính kèm mỗi GitHub Release. Do scripts/release.ps1 sinh ra.
    /// </summary>
    public sealed class UpdateManifest
    {
        /// <summary>Số phiên bản dạng 1.2.0.</summary>
        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        /// <summary>Đường dẫn https tới bộ cài (ManageLogin-Setup-x.y.z.exe).</summary>
        [JsonPropertyName("url")]
        public string Url { get; set; } = string.Empty;

        /// <summary>SHA-256 của bộ cài (hex), dùng để kiểm tra file tải về.</summary>
        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; } = string.Empty;

        /// <summary>Ghi chú thay đổi hiển thị trong hộp thoại cập nhật.</summary>
        [JsonPropertyName("notes")]
        public string Notes { get; set; } = string.Empty;
    }
}
