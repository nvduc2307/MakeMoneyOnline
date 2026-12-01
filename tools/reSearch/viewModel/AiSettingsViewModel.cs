using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using ManageLogin.tools.reSearch.action;

namespace ManageLogin.tools.reSearch.viewModel
{
    /// <summary>
    /// Cài đặt AI dùng chung: nhà cung cấp đang chọn (Gemini/Claude) và API key + model cho từng nhà cung cấp.
    /// Key được mã hóa bằng Windows DPAPI (chỉ tài khoản Windows hiện tại giải mã được), lưu ở %AppData%\ManageLogin\ai-settings.json.
    /// </summary>
    public partial class AiSettingsViewModel : ObservableObject
    {
        private static readonly string FilePath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "ai-settings.json");

        private readonly Dictionary<string, string> _keys = new();
        private readonly Dictionary<string, string> _models = new();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Summary), nameof(HasKey), nameof(Model), nameof(ApiKey), nameof(ProviderName))]
        private string _provider = AiProviders.Gemini;

        public string ProviderName => AiProviders.DisplayName(Provider);
        public string Model => GetModel(Provider);
        public string? ApiKey => _keys.GetValueOrDefault(Provider);
        public bool HasKey => HasKeyFor(Provider);

        /// <summary>Dòng tóm tắt hiện ở tiêu đề panel phân tích, ví dụ "Gemini · gemini-2.5-flash".</summary>
        public string Summary => $"{ProviderName} · {Model}";

        /// <summary>Phát ra sau khi lưu (để phân tích đang chờ key chạy tiếp).</summary>
        public event EventHandler? Saved;

        public AiSettingsViewModel()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                using var doc = JsonDocument.Parse(File.ReadAllText(FilePath));
                var root = doc.RootElement;

                if (root.TryGetProperty("provider", out var p) && p.GetString() is { Length: > 0 } provider)
                    Provider = AiProviders.All.Contains(provider) ? provider : AiProviders.Gemini;

                foreach (var name in AiProviders.All)
                {
                    if (!root.TryGetProperty(name, out var section)) continue;
                    if (section.TryGetProperty("model", out var m) && m.GetString() is { Length: > 0 } model)
                        _models[name] = model;
                    if (section.TryGetProperty("key", out var k) && k.GetString() is { Length: > 0 } enc)
                    {
                        var bytes = ProtectedData.Unprotect(Convert.FromBase64String(enc), null, DataProtectionScope.CurrentUser);
                        _keys[name] = Encoding.UTF8.GetString(bytes);
                    }
                }
            }
            catch
            {
                // file hỏng hoặc chép từ máy/tài khoản khác: coi như chưa cấu hình
                _keys.Clear();
            }
        }

        /// <summary>Sẵn sàng dùng: có API key, hoặc nhà cung cấp không cần key (Claude Code CLI).</summary>
        public bool HasKeyFor(string provider) => !AiProviders.RequiresKey(provider) || !string.IsNullOrEmpty(_keys.GetValueOrDefault(provider));

        public string GetModel(string provider) => _models.GetValueOrDefault(provider) ?? AiProviders.DefaultModel(provider);

        /// <summary>
        /// Lưu lựa chọn từ hộp thoại Settings. newKey để trống nghĩa là giữ key cũ của nhà cung cấp đó.
        /// Trả về thông báo lỗi, hoặc null nếu thành công.
        /// </summary>
        public string? Apply(string provider, string newKey, string model)
        {
            newKey = newKey.Trim();
            model = model.Trim();
            if (AiProviders.RequiresKey(provider) && newKey.Length == 0 && !HasKeyFor(provider))
                return $"Hãy nhập API key của {AiProviders.DisplayName(provider)}.";

            if (AiProviders.RequiresKey(provider) && newKey.Length > 0) _keys[provider] = newKey;
            _models[provider] = model.Length > 0 ? model : AiProviders.DefaultModel(provider);

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                var data = new Dictionary<string, object> { ["provider"] = provider };
                foreach (var name in _keys.Keys.Union(_models.Keys))
                {
                    data[name] = new
                    {
                        model = GetModel(name),
                        key = _keys.TryGetValue(name, out var key)
                            ? Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser))
                            : null
                    };
                }
                File.WriteAllText(FilePath, JsonSerializer.Serialize(data));
            }
            catch (Exception ex)
            {
                return "Không lưu được: " + ex.Message;
            }

            Provider = provider;
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(Model));
            OnPropertyChanged(nameof(ApiKey));
            OnPropertyChanged(nameof(HasKey));
            Saved?.Invoke(this, EventArgs.Empty);
            return null;
        }
    }
}
