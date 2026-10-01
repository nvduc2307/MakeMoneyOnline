namespace ManageLogin.tools.login.model
{
    /// <summary>Loại tài khoản đăng nhập, tương ứng 2 tab "Owner" / "Member" trên giao diện gốc.</summary>
    public enum LoginAccountType
    {
        Owner,
        Member
    }

    /// <summary>Dữ liệu thô của form đăng nhập, dùng để gửi cho service xác thực.</summary>
    public class LoginModel
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public bool RememberMe { get; set; }
        public LoginAccountType AccountType { get; set; } = LoginAccountType.Owner;
    }
}
