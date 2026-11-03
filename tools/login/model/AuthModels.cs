using System.Text.Json.Serialization;

namespace ManageLogin.tools.login.model
{
    public sealed class SignedLease
    {
        [JsonPropertyName("payload")] public string Payload { get; set; } = string.Empty;
        [JsonPropertyName("signature")] public string Signature { get; set; } = string.Empty;
    }

    /// <summary>Nội dung lease do server ký RSA; app chỉ tin sau khi kiểm chữ ký.</summary>
    public sealed class LeasePayload
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; }
        [JsonPropertyName("accountId")] public string AccountId { get; set; } = string.Empty;
        [JsonPropertyName("username")] public string Username { get; set; } = string.Empty;
        [JsonPropertyName("displayName")] public string DisplayName { get; set; } = string.Empty;
        [JsonPropertyName("role")] public string Role { get; set; } = string.Empty;
        [JsonPropertyName("product")] public string Product { get; set; } = string.Empty;
        [JsonPropertyName("deviceHash")] public string DeviceHash { get; set; } = string.Empty;
        [JsonPropertyName("issuedUtc")] public DateTimeOffset IssuedUtc { get; set; }
        [JsonPropertyName("expiresUtc")] public DateTimeOffset ExpiresUtc { get; set; }
        [JsonPropertyName("leaseExpiresUtc")] public DateTimeOffset LeaseExpiresUtc { get; set; }
        [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
        [JsonPropertyName("nonce")] public string Nonce { get; set; } = string.Empty;

        public LoginAccountType AccountType =>
            string.Equals(Role, "Owner", StringComparison.OrdinalIgnoreCase)
                ? LoginAccountType.Owner
                : LoginAccountType.Member;
    }

    internal sealed class AuthServerRequest
    {
        [JsonPropertyName("action")] public string Action { get; set; } = string.Empty;
        [JsonPropertyName("username")] public string Username { get; set; } = string.Empty;
        [JsonPropertyName("password")] public string Password { get; set; } = string.Empty;
        [JsonPropertyName("displayName")] public string DisplayName { get; set; } = string.Empty;
        [JsonPropertyName("credential")] public string Credential { get; set; } = string.Empty;
        [JsonPropertyName("deviceHash")] public string DeviceHash { get; set; } = string.Empty;
        [JsonPropertyName("product")] public string Product { get; set; } = string.Empty;
        [JsonPropertyName("machineName")] public string MachineName { get; set; } = string.Empty;
    }

    internal sealed class AuthServerResponse
    {
        [JsonPropertyName("success")] public bool Success { get; set; }
        [JsonPropertyName("code")] public string Code { get; set; } = string.Empty;
        [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
        [JsonPropertyName("lease")] public SignedLease? Lease { get; set; }
        [JsonPropertyName("clientCredential")] public string ClientCredential { get; set; } = string.Empty;
    }

    /// <summary>Phiên lưu trên máy (mã hóa DPAPI): credential của máy + lease gần nhất.</summary>
    internal sealed class AuthState
    {
        [JsonPropertyName("clientCredential")] public string ClientCredential { get; set; } = string.Empty;
        [JsonPropertyName("lease")] public SignedLease? Lease { get; set; }
    }

    public sealed class AuthResult
    {
        private AuthResult(bool isSuccess, string message, LeasePayload? session)
        {
            IsSuccess = isSuccess;
            Message = message;
            Session = session;
        }

        public bool IsSuccess { get; }
        public string Message { get; }
        public LeasePayload? Session { get; }

        public static AuthResult Success(LeasePayload session, string message = "") => new(true, message, session);
        public static AuthResult Failure(string message) => new(false, message, null);
    }
}
