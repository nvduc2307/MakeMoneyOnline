using System.Security.Cryptography;
using System.Web;

namespace ManageLoginMac.Services;

/// <summary>Thông số TOTP (RFC 6238) lấy từ khóa Base32 hoặc liên kết otpauth://.</summary>
public sealed record TotpSecret(byte[] Key, int Digits, int Period, HashAlgorithmName Algorithm, string? Label);

public static class TotpService
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Đọc khóa bí mật dạng Base32 (có thể kèm khoảng trắng/dấu gạch) hoặc liên kết otpauth://totp/...?secret=...</summary>
    public static bool TryParse(string? input, out TotpSecret secret)
    {
        secret = null!;
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text)) return false;

        int digits = 6, period = 30;
        var algorithm = HashAlgorithmName.SHA1;
        string? label = null;
        string base32 = text;

        if (text.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
                !string.Equals(uri.Host, "totp", StringComparison.OrdinalIgnoreCase))
                return false;

            var query = HttpUtility.ParseQueryString(uri.Query);
            base32 = query["secret"] ?? string.Empty;
            if (int.TryParse(query["digits"], out var d) && d is >= 6 and <= 8) digits = d;
            if (int.TryParse(query["period"], out var p) && p > 0) period = p;
            algorithm = query["algorithm"]?.ToUpperInvariant() switch
            {
                "SHA256" => HashAlgorithmName.SHA256,
                "SHA512" => HashAlgorithmName.SHA512,
                _ => HashAlgorithmName.SHA1,
            };
            label = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/'));
        }

        var key = DecodeBase32(base32);
        if (key == null || key.Length == 0) return false;

        secret = new TotpSecret(key, digits, period, algorithm, label);
        return true;
    }

    public static string Generate(TotpSecret secret, DateTimeOffset now)
    {
        long counter = now.ToUnixTimeSeconds() / secret.Period;
        var message = new byte[8];
        for (int i = 7; i >= 0; i--)
        {
            message[i] = (byte)(counter & 0xFF);
            counter >>= 8;
        }

        byte[] hash = secret.Algorithm.Name switch
        {
            "SHA256" => HMACSHA256.HashData(secret.Key, message),
            "SHA512" => HMACSHA512.HashData(secret.Key, message),
            _ => HMACSHA1.HashData(secret.Key, message),
        };

        int offset = hash[^1] & 0x0F;
        int binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        int mod = (int)Math.Pow(10, secret.Digits);
        return (binary % mod).ToString().PadLeft(secret.Digits, '0');
    }

    public static int SecondsRemaining(TotpSecret secret, DateTimeOffset now) =>
        secret.Period - (int)(now.ToUnixTimeSeconds() % secret.Period);

    private static byte[]? DecodeBase32(string input)
    {
        var clean = new string(input.Where(c => c != ' ' && c != '-' && c != '=').ToArray()).ToUpperInvariant();
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in clean)
        {
            int val = Base32Alphabet.IndexOf(c);
            if (val < 0) return null;
            buffer = (buffer << 5) | val;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)((buffer >> bits) & 0xFF));
            }
        }
        return bytes.ToArray();
    }
}
