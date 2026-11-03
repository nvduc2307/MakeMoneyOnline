using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ManageLogin.tools.login.model;
using Microsoft.Win32;

namespace ManageLogin.tools.login.action
{
    internal static class Base64Url
    {
        public static byte[] Decode(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new FormatException("Base64Url value is empty.");

            string padded = value.Replace('-', '+').Replace('_', '/');
            switch (padded.Length % 4)
            {
                case 0: break;
                case 2: padded += "=="; break;
                case 3: padded += "="; break;
                default: throw new FormatException("Base64Url value has an invalid length.");
            }
            return Convert.FromBase64String(padded);
        }
    }

    /// <summary>Public key khớp private key đặt trong Script Properties (AUTH_PRIVATE_KEY) của Apps Script.</summary>
    internal static class LeasePublicKey
    {
        private const string ModulusBase64 =
            "nOOJlbVr2eN0uN+YOwbow8DBU2uqlZbSob0pKVu0avg/f+qSDUVc0Tm/C6D2LOj6ct+VNdWWj8DyIjeYat6EYBQvMqD933G/EjfMVSZ5unw2Mf2v+Qgn/8gqFbB/L6r4NpNGK8LGDiT/KpxERHmvH0VQgrB0zbgewCen1JN9bCNreX4FQF3+5fbFd7UDQlNLaeA5lG6lEWNuhWfnI2gUcQpFx3yGqTM6C1y2sj1uS1mcrcD2Q3JpVDiWBPvF48xscewP9RmIHkAnz7Hn85b1G34Sjzn9gt6UrIOUW0xFfm2M16jLuukZaD/2vbwPXPO0J4RBMG1bVl30kQ8WDyQD9Q==";
        private const string ExponentBase64 = "AQAB";

        public static RSAParameters Create() => new()
        {
            Modulus = Convert.FromBase64String(ModulusBase64),
            Exponent = Convert.FromBase64String(ExponentBase64)
        };
    }

    /// <summary>Định danh máy: SHA-256 của MachineGuid Windows + muối riêng của app.</summary>
    internal static class MachineCodeProvider
    {
        private const string ProductSalt = "ManageLogin.DeviceHash.v1";

        public static string GetMachineCode()
        {
            string identity = ReadMachineGuid();
            if (string.IsNullOrWhiteSpace(identity))
                identity = Environment.MachineName + "|" + Environment.OSVersion.VersionString;

            byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(ProductSalt + "|" + identity.Trim()));
            return Convert.ToHexString(digest)[..24];
        }

        private static string ReadMachineGuid()
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography", false);
                return key?.GetValue("MachineGuid") as string ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }
    }

    internal enum LeaseCheck
    {
        Valid,
        Invalid,
        Expired,
        LeaseExpired
    }

    internal static class LeaseVerifier
    {
        public const string ProductName = "ManageLogin";
        private const int SchemaVersion = 1;

        /// <summary>Kiểm chữ ký RSA, sản phẩm, máy, trạng thái và thời hạn của lease.</summary>
        public static LeaseCheck Verify(SignedLease? lease, string deviceHash, DateTimeOffset utcNow,
            out LeasePayload? payload, out string message)
        {
            payload = null;
            message = "Phiên đăng nhập không hợp lệ.";
            if (lease == null || string.IsNullOrWhiteSpace(lease.Payload) || string.IsNullOrWhiteSpace(lease.Signature))
                return LeaseCheck.Invalid;

            byte[] payloadBytes, signature;
            try
            {
                payloadBytes = Base64Url.Decode(lease.Payload);
                signature = Base64Url.Decode(lease.Signature);
            }
            catch (FormatException)
            {
                return LeaseCheck.Invalid;
            }

            try
            {
                using var rsa = RSA.Create();
                rsa.ImportParameters(LeasePublicKey.Create());
                if (!rsa.VerifyData(payloadBytes, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                    return LeaseCheck.Invalid;
            }
            catch (CryptographicException)
            {
                return LeaseCheck.Invalid;
            }

            try
            {
                payload = JsonSerializer.Deserialize<LeasePayload>(payloadBytes);
            }
            catch (JsonException)
            {
                return LeaseCheck.Invalid;
            }

            if (payload == null || payload.SchemaVersion != SchemaVersion
                || string.IsNullOrWhiteSpace(payload.AccountId) || string.IsNullOrWhiteSpace(payload.Username)
                || payload.ExpiresUtc <= payload.IssuedUtc || payload.LeaseExpiresUtc <= payload.IssuedUtc
                || payload.LeaseExpiresUtc > payload.ExpiresUtc
                || !string.Equals(payload.Product, ProductName, StringComparison.Ordinal)
                || !string.Equals(payload.DeviceHash, deviceHash, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(payload.Status, "Active", StringComparison.OrdinalIgnoreCase)
                || utcNow < payload.IssuedUtc.AddMinutes(-5))
            {
                payload = null;
                return LeaseCheck.Invalid;
            }

            if (utcNow >= payload.ExpiresUtc)
            {
                message = "Tài khoản đã hết hạn.";
                return LeaseCheck.Expired;
            }

            if (utcNow >= payload.LeaseExpiresUtc)
            {
                message = "Phiên đăng nhập đã quá hạn ngoại tuyến, cần kết nối Internet để đăng nhập lại.";
                return LeaseCheck.LeaseExpired;
            }

            message = string.Empty;
            return LeaseCheck.Valid;
        }
    }
}
