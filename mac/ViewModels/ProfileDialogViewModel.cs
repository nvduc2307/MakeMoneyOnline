using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.manage.action;
using ManageLogin.tools.manage.model;

namespace ManageLoginMac.ViewModels;

/// <summary>ViewModel cho hộp thoại "Hồ sơ mới"/"Chỉnh sửa hồ sơ" (rút gọn từ CreateProfileViewModel của bản Windows).</summary>
public partial class ProfileDialogViewModel : ObservableObject
{
    public const string NoProxySource = "Không dùng proxy (kết nối trực tiếp)";
    public const string CustomProxySource = "Tùy chỉnh";

    /// <summary>Chặn đệ quy khi đồng bộ hai chiều giữa ô "Kết nối" (gộp) và các ô Host/Port/Username/Password.</summary>
    private bool _isSyncingProxyFields;

    [ObservableProperty] private string _profileName = string.Empty;
    [ObservableProperty] private string _selectedGroup = "1: Default group";
    [ObservableProperty] private string _startUrl = string.Empty;
    [ObservableProperty] private string _proxySource = NoProxySource;
    [ObservableProperty] private string _proxyProtocol = "Socks5";
    [ObservableProperty] private string _proxyAddress = string.Empty;
    [ObservableProperty] private string _proxyHost = string.Empty;
    [ObservableProperty] private string _proxyPort = string.Empty;
    [ObservableProperty] private string _proxyUsername = string.Empty;
    [ObservableProperty] private string _proxyPassword = string.Empty;
    [ObservableProperty] private bool _isPasswordVisible;
    [ObservableProperty] private string _browserEngine = "Chrome 148 (v63)";
    [ObservableProperty] private string _selectedOs = "MacOS";
    [ObservableProperty] private string _selectedBrowser = "Chrome";
    [ObservableProperty] private string _browserVersion = "148.0.7778.56";
    [ObservableProperty] private string _selectedResolution = "Ngẫu nhiên";
    [ObservableProperty] private string _selectedLanguage = "Mặc định";
    [ObservableProperty] private string _validationMessage = string.Empty;
    [ObservableProperty] private string _proxyCheckResult = string.Empty;
    [ObservableProperty] private bool _proxyCheckSucceeded;
    [ObservableProperty] private bool _isCheckingProxy;
    [ObservableProperty] private bool _isEditMode;

    public ProfileDialogViewModel(IEnumerable<string>? groups = null)
    {
        var groupList = groups?.ToList();
        Groups = new ObservableCollection<string>(
            groupList is { Count: > 0 } ? groupList : new List<string> { "1: Default group" });
        _selectedGroup = Groups[0];
    }

    public ObservableCollection<string> Groups { get; }
    public ObservableCollection<string> StartUrls { get; } = new();

    public string[] ProxySources { get; } = { NoProxySource, CustomProxySource };
    public string[] ProxyProtocols { get; } = { "Socks5", "HTTP", "HTTPS", "Socks4" };
    public string[] BrowserEngines { get; } = { "Chrome 148 (v63)", "Chrome 147 (v62)", "Chrome 146 (v61)" };
    public string[] OsOptions { get; } = { "Window", "MacOS", "Linux", "Android", "iPhone", "Custom" };
    public string[] BrowserOptions { get; } = { "Chrome", "Edge" };
    public string[] BrowserVersions { get; } = { "148.0.7778.56", "147.0.7690.89", "146.0.7602.45" };
    public string[] ResolutionOptions { get; } = { "Theo máy hiện tại", "Ngẫu nhiên", "Tùy chỉnh" };
    public string[] LanguageOptions { get; } = { "Mặc định", "Ngẫu nhiên", "Tùy chỉnh" };

    public string DialogTitle => IsEditMode ? "Chỉnh sửa hồ sơ" : "Hồ sơ mới";
    public string PrimaryButtonText => IsEditMode ? "Cập nhật" : "Tạo hồ sơ";
    public bool HasValidationMessage => !string.IsNullOrEmpty(ValidationMessage);
    public bool HasProxyCheckResult => !string.IsNullOrEmpty(ProxyCheckResult);
    public bool UsesProxy => ProxySource != NoProxySource;

    partial void OnIsEditModeChanged(bool value)
    {
        OnPropertyChanged(nameof(DialogTitle));
        OnPropertyChanged(nameof(PrimaryButtonText));
    }

    partial void OnValidationMessageChanged(string value) => OnPropertyChanged(nameof(HasValidationMessage));
    partial void OnProxyCheckResultChanged(string value) => OnPropertyChanged(nameof(HasProxyCheckResult));

    partial void OnProxySourceChanged(string value)
    {
        ClearProxyCheck();
        OnPropertyChanged(nameof(UsesProxy));
    }

    partial void OnProxyProtocolChanged(string value) => ClearProxyCheck();

    partial void OnProxyAddressChanged(string value)
    {
        ClearProxyCheck();

        // Gõ địa chỉ proxy nhưng Nguồn đang "Không dùng proxy" -> tự chuyển sang "Tùy chỉnh" để địa chỉ thực sự được áp dụng.
        if (!string.IsNullOrWhiteSpace(value) && ProxySource == NoProxySource)
            ProxySource = CustomProxySource;

        SyncSplitFieldsFromAddress(value);
    }

    partial void OnProxyHostChanged(string value) => RecombineProxyAddress();
    partial void OnProxyPortChanged(string value) => RecombineProxyAddress();
    partial void OnProxyUsernameChanged(string value) => RecombineProxyAddress();
    partial void OnProxyPasswordChanged(string value) => RecombineProxyAddress();

    private void ClearProxyCheck()
    {
        ProxyCheckSucceeded = false;
        ProxyCheckResult = string.Empty;
    }

    /// <summary>Tách "host:port" hoặc "host:port:user:pass" vừa dán/gõ vào các ô riêng.</summary>
    private void SyncSplitFieldsFromAddress(string? value)
    {
        if (_isSyncingProxyFields) return;
        _isSyncingProxyFields = true;
        try
        {
            var trimmed = (value ?? string.Empty).Trim();
            var parts = trimmed.Split(':');
            if (trimmed.Length > 0 && (parts.Length == 2 || parts.Length == 4))
            {
                ProxyHost = parts[0];
                ProxyPort = parts[1];
                ProxyUsername = parts.Length == 4 ? parts[2] : string.Empty;
                ProxyPassword = parts.Length == 4 ? parts[3] : string.Empty;
            }
            else if (trimmed.Length == 0)
            {
                ProxyHost = ProxyPort = ProxyUsername = ProxyPassword = string.Empty;
            }
        }
        finally
        {
            _isSyncingProxyFields = false;
        }
    }

    /// <summary>Gộp Host/Port/Username/Password trở lại thành ProxyAddress duy nhất mà launcher và kiểm tra proxy dùng.</summary>
    private void RecombineProxyAddress()
    {
        if (_isSyncingProxyFields) return;
        _isSyncingProxyFields = true;
        try
        {
            var host = ProxyHost?.Trim() ?? string.Empty;
            var port = ProxyPort?.Trim() ?? string.Empty;
            var user = ProxyUsername?.Trim() ?? string.Empty;
            var pass = ProxyPassword?.Trim() ?? string.Empty;

            ProxyAddress = host.Length == 0 && port.Length == 0
                ? string.Empty
                : user.Length > 0 || pass.Length > 0 ? $"{host}:{port}:{user}:{pass}" : $"{host}:{port}";
        }
        finally
        {
            _isSyncingProxyFields = false;
        }
    }

    /// <summary>Nạp dữ liệu một profile đã lưu để sửa.</summary>
    public void LoadFromProfile(ProfileStorageItem item)
    {
        ProfileName = item.Name;
        if (!string.IsNullOrWhiteSpace(item.Group))
        {
            if (!Groups.Contains(item.Group)) Groups.Add(item.Group);
            SelectedGroup = item.Group;
        }

        ProxySource = string.IsNullOrWhiteSpace(item.ProxySource) ? NoProxySource : item.ProxySource;
        if (!string.IsNullOrWhiteSpace(item.ProxyProtocol)) ProxyProtocol = item.ProxyProtocol;
        ProxyAddress = item.ProxyAddress ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(item.BrowserEngine)) BrowserEngine = item.BrowserEngine;
        if (!string.IsNullOrWhiteSpace(item.Os)) SelectedOs = item.Os;
        if (!string.IsNullOrWhiteSpace(item.Browser)) SelectedBrowser = item.Browser;
        if (!string.IsNullOrWhiteSpace(item.BrowserVersion)) BrowserVersion = item.BrowserVersion;
        if (!string.IsNullOrWhiteSpace(item.Resolution)) SelectedResolution = item.Resolution;
        if (!string.IsNullOrWhiteSpace(item.Language)) SelectedLanguage = item.Language;

        StartUrls.Clear();
        foreach (var url in item.StartUrls)
            StartUrls.Add(url);

        IsEditMode = true;
    }

    [RelayCommand]
    private void AddUrl()
    {
        var trimmed = StartUrl?.Trim() ?? string.Empty;
        if (trimmed.Length == 0) return;

        if (!IsValidUrl(trimmed))
        {
            ValidationMessage = "URL không hợp lệ - cần bắt đầu bằng http:// hoặc https://";
            return;
        }

        StartUrls.Add(trimmed);
        StartUrl = string.Empty;
        ValidationMessage = string.Empty;
    }

    [RelayCommand]
    private void RemoveUrl(string? url)
    {
        if (url != null) StartUrls.Remove(url);
    }

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordVisible = !IsPasswordVisible;

    [RelayCommand(CanExecute = nameof(CanCheckProxy))]
    private async Task CheckProxyAsync()
    {
        IsCheckingProxy = true;
        CheckProxyCommand.NotifyCanExecuteChanged();
        ProxyCheckSucceeded = false;
        ProxyCheckResult = "Đang kiểm tra kết nối...";

        try
        {
            var result = await ProxyTestService.TestAsync(
                ProxySource, ProxyProtocol, ProxyHost, ProxyPort, ProxyUsername, ProxyPassword);
            ProxyCheckSucceeded = result.Success;
            ProxyCheckResult = result.Success
                ? $"✓ Proxy OK - kết nối thành công (IP: {result.PublicIp})"
                : $"✗ Proxy lỗi - {result.ErrorMessage ?? "kiểm tra kết nối thất bại."}";
        }
        catch (Exception ex)
        {
            ProxyCheckSucceeded = false;
            ProxyCheckResult = $"✗ Lỗi không xác định: {ex.Message}";
        }
        finally
        {
            IsCheckingProxy = false;
            CheckProxyCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanCheckProxy() => !IsCheckingProxy;

    /// <summary>Kiểm tra dữ liệu khi bấm nút chính; lỗi (mỗi lỗi một dòng) nằm trong ValidationMessage.</summary>
    public bool Validate()
    {
        var errors = new List<string>();

        var name = ProfileName?.Trim() ?? string.Empty;
        if (name.Length == 0) errors.Add("Vui lòng nhập tên hồ sơ.");
        else if (name.Length > 100) errors.Add("Tên hồ sơ không được vượt quá 100 ký tự.");

        if (string.IsNullOrWhiteSpace(SelectedGroup)) errors.Add("Vui lòng chọn nhóm.");

        if (UsesProxy)
        {
            var host = ProxyHost?.Trim() ?? string.Empty;
            var portText = ProxyPort?.Trim() ?? string.Empty;
            var user = ProxyUsername?.Trim() ?? string.Empty;
            var pass = ProxyPassword?.Trim() ?? string.Empty;

            if (host.Length == 0 || portText.Length == 0)
                errors.Add("Vui lòng nhập đầy đủ Host và Port của proxy.");
            else if (!int.TryParse(portText, out var port) || port < 1 || port > 65535)
                errors.Add("Port của proxy không hợp lệ (phải là số từ 1 đến 65535).");

            if (user.Length > 0 != pass.Length > 0)
                errors.Add("Vui lòng nhập đầy đủ cả Username và Password của proxy, hoặc để trống cả hai.");
        }

        if (StartUrls.Any(u => !IsValidUrl(u)))
            errors.Add("Có URL không hợp lệ trong danh sách URL mở khi bật profile.");

        ValidationMessage = string.Join("\n", errors);
        return errors.Count == 0;
    }

    private static bool IsValidUrl(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
