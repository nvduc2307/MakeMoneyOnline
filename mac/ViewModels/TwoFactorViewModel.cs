using System.Text.Json;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLoginMac.Services;

namespace ManageLoginMac.ViewModels;

/// <summary>
/// Màn "2FA": nhập khóa bí mật (Base32) hoặc liên kết otpauth:// rồi sinh mã TOTP thật theo thời gian,
/// tự đổi mỗi chu kỳ. Khóa được lưu trên máy ở ~/.config/ManageLogin/2fa.json.
/// </summary>
public partial class TwoFactorViewModel : ObservableObject
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ManageLogin", "2fa.json");

    private readonly DispatcherTimer _timer;
    private TotpSecret? _secret;
    private string _lastCode = string.Empty;

    [ObservableProperty] private string _secretInput = string.Empty;
    [ObservableProperty] private bool _isSecretVisible;
    [ObservableProperty] private string _code = "------";
    [ObservableProperty] private string _codeFormatted = "--- ---";
    [ObservableProperty] private int _secondsRemaining = 30;
    [ObservableProperty] private double _progressFraction = 1;
    [ObservableProperty] private string _statusText = "Nhập khóa bí mật để bắt đầu.";
    [ObservableProperty] private bool _hasCode;

    public TwoFactorViewModel()
    {
        _secretInput = LoadSaved();
        Apply(_secretInput, save: false);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    partial void OnSecretInputChanged(string value) => Apply(value, save: true);

    private void Apply(string input, bool save)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            _secret = null;
            StatusText = "Nhập khóa bí mật để bắt đầu.";
        }
        else if (TotpService.TryParse(input, out var secret))
        {
            _secret = secret;
            StatusText = secret.Label is { Length: > 0 } label ? $"Tài khoản: {label}" : "Khóa hợp lệ.";
        }
        else
        {
            _secret = null;
            StatusText = "Khóa không hợp lệ - cần chuỗi Base32 hoặc liên kết otpauth://totp/...";
        }

        if (save) Save(input.Trim());
        Tick();
    }

    private void Tick()
    {
        HasCode = _secret != null;
        if (_secret == null)
        {
            Code = "------";
            CodeFormatted = "--- ---";
            SecondsRemaining = 30;
            ProgressFraction = 0;
            _lastCode = string.Empty;
            return;
        }

        var now = DateTimeOffset.UtcNow;
        SecondsRemaining = TotpService.SecondsRemaining(_secret, now);
        ProgressFraction = SecondsRemaining / (double)_secret.Period;

        var code = TotpService.Generate(_secret, now);
        if (code == _lastCode) return;
        _lastCode = code;
        Code = code;
        CodeFormatted = code.Length == 6 ? $"{code[..3]} {code[3..]}" : code;
    }

    [RelayCommand]
    private void ToggleSecretVisibility() => IsSecretVisible = !IsSecretVisible;

    private static string LoadSaved()
    {
        try
        {
            if (!File.Exists(FilePath)) return string.Empty;
            using var doc = JsonDocument.Parse(File.ReadAllText(FilePath));
            return doc.RootElement.TryGetProperty("secret", out var s) ? s.GetString() ?? string.Empty : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static void Save(string input)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(new { secret = input }));
        }
        catch
        {
            // Không ghi được (vd. không có quyền) - vẫn dùng được trong phiên hiện tại.
        }
    }
}
