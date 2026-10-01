using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ManageLogin.tools.manage.model
{
    /// <summary>Dữ liệu một profile được lưu vào file JSON.</summary>
    public class ProfileStorageItem
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("group")]
        public string Group { get; set; } = string.Empty;

        [JsonPropertyName("startUrls")]
        public List<string> StartUrls { get; set; } = new();

        [JsonPropertyName("proxySource")]
        public string ProxySource { get; set; } = string.Empty;

        [JsonPropertyName("proxyProtocol")]
        public string ProxyProtocol { get; set; } = string.Empty;

        [JsonPropertyName("proxyAddress")]
        public string ProxyAddress { get; set; } = string.Empty;

        [JsonPropertyName("browserEngine")]
        public string BrowserEngine { get; set; } = string.Empty;

        [JsonPropertyName("os")]
        public string Os { get; set; } = string.Empty;

        [JsonPropertyName("browser")]
        public string Browser { get; set; } = string.Empty;

        [JsonPropertyName("browserVersion")]
        public string BrowserVersion { get; set; } = string.Empty;

        [JsonPropertyName("resolution")]
        public string Resolution { get; set; } = string.Empty;

        [JsonPropertyName("language")]
        public string Language { get; set; } = string.Empty;

        [JsonPropertyName("createdAt")]
        public string CreatedAt { get; set; } = string.Empty;
    }

    /// <summary>Dữ liệu một nhóm profile được lưu vào file JSON.</summary>
    public class GroupStorageItem
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("createdAt")]
        public string CreatedAt { get; set; } = string.Empty;
    }

    /// <summary>Cấu trúc gốc của file profiles.json.</summary>
    public class ProfileStorageRoot
    {
        [JsonPropertyName("profiles")]
        public List<ProfileStorageItem> Profiles { get; set; } = new();

        [JsonPropertyName("nextId")]
        public int NextId { get; set; } = 1;

        [JsonPropertyName("groups")]
        public List<GroupStorageItem> Groups { get; set; } = new();

        [JsonPropertyName("nextGroupId")]
        public int NextGroupId { get; set; } = 1;
    }
}
