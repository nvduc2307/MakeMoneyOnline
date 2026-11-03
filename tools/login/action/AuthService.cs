using ManageLogin.tools.login.model;

namespace ManageLogin.tools.login.action
{
    /// <summary>
    /// Đăng nhập bằng tài khoản quản lý trên Google Sheet (qua Apps Script). Server trả lease ký RSA;
    /// app lưu lease để dùng offline tối đa tới LeaseExpiresUtc (72 giờ) và làm mới sau mỗi 24 giờ.
    /// </summary>
    public static class AuthService
    {
        /// <summary>Phiên hiện tại sau khi đăng nhập thành công.</summary>
        public static LeasePayload? CurrentSession { get; private set; }

        public static async Task<AuthResult> LoginAsync(string username, string password, bool rememberMe, LoginAccountType accountType)
        {
            AuthConfiguration config = AuthConfiguration.Load();
            if (!config.IsConfigured)
                return AuthResult.Failure("Chưa cấu hình máy chủ xác thực (auth.config.json).");

            string deviceHash = MachineCodeProvider.GetMachineCode();
            AuthServerCallResult call = await new AuthServerClient(config.Endpoint).SendAsync(new AuthServerRequest
            {
                Action = "login",
                Username = username.Trim(),
                Password = password,
                DeviceHash = deviceHash
            });

            if (!call.IsReachable) return AuthResult.Failure(call.ErrorMessage);

            AuthServerResponse response = call.Response ?? new AuthServerResponse();
            if (!response.Success || string.IsNullOrWhiteSpace(response.ClientCredential))
                return AuthResult.Failure(MessageOf(response));

            LeaseCheck check = LeaseVerifier.Verify(response.Lease, deviceHash, DateTimeOffset.UtcNow, out var payload, out string message);
            if (check != LeaseCheck.Valid || payload == null) return AuthResult.Failure(message);

            // Sheet tài khoản không có cột vai trò nên không đối chiếu tab Owner/Member (accountType giữ lại cho tương thích).
            if (rememberMe)
                AuthStateStore.Save(new AuthState { ClientCredential = response.ClientCredential.Trim(), Lease = response.Lease });
            else
                AuthStateStore.Delete();

            CurrentSession = payload;
            return AuthResult.Success(payload);
        }

        /// <summary>Gửi yêu cầu đăng ký; tài khoản được ghi vào sheet Accounts ở trạng thái Pending, chờ quản trị viên duyệt.</summary>
        public static async Task<AuthResult> RegisterAsync(string username, string displayName, string password)
        {
            AuthConfiguration config = AuthConfiguration.Load();
            if (!config.IsConfigured)
                return AuthResult.Failure("Chưa cấu hình máy chủ xác thực (auth.config.json).");

            AuthServerCallResult call = await new AuthServerClient(config.Endpoint).SendAsync(new AuthServerRequest
            {
                Action = "register",
                Username = username.Trim(),
                DisplayName = displayName.Trim(),
                Password = password,
                DeviceHash = MachineCodeProvider.GetMachineCode()
            });

            if (!call.IsReachable) return AuthResult.Failure(call.ErrorMessage);

            AuthServerResponse response = call.Response ?? new AuthServerResponse();
            return response.Success
                ? AuthResult.Success(new LeasePayload { Username = username.Trim() }, MessageOf(response))
                : AuthResult.Failure(MessageOf(response));
        }

        /// <summary>Có phiên đã lưu (Ghi nhớ đăng nhập) cần kiểm tra lại khi mở app hay không.</summary>
        public static bool HasSavedSession()
        {
            AuthState? state = AuthStateStore.Load();
            return state != null && !string.IsNullOrWhiteSpace(state.ClientCredential);
        }

        /// <summary>Khôi phục phiên đã lưu (Remember me). Không có phiên hợp lệ thì trả Failure để hiện màn hình đăng nhập.</summary>
        public static async Task<AuthResult> TryRestoreAsync()
        {
            AuthState? state = AuthStateStore.Load();
            if (state == null || string.IsNullOrWhiteSpace(state.ClientCredential))
                return AuthResult.Failure(string.Empty);

            string deviceHash = MachineCodeProvider.GetMachineCode();
            DateTimeOffset now = DateTimeOffset.UtcNow;
            LeaseCheck cached = LeaseVerifier.Verify(state.Lease, deviceHash, now, out var cachedPayload, out string cachedMessage);

            AuthConfiguration config = AuthConfiguration.Load();
            if (!config.IsConfigured) return UseCachedOrFail(cached, cachedPayload, cachedMessage, "Chưa cấu hình máy chủ xác thực.");

            // Luôn hỏi máy chủ mỗi lần mở app để tài khoản bị tắt IsActive / hết hạn bị chặn ngay.
            // Chỉ khi không liên lạc được máy chủ mới dùng phiên lưu sẵn (còn hạn tới khi lease 72 giờ hết).
            AuthServerCallResult call = await new AuthServerClient(config.Endpoint).SendAsync(new AuthServerRequest
            {
                Action = "validate",
                Credential = state.ClientCredential,
                DeviceHash = deviceHash
            }, maxAttempts: 1);

            if (!call.IsReachable) return UseCachedOrFail(cached, cachedPayload, cachedMessage, call.ErrorMessage);

            AuthServerResponse response = call.Response ?? new AuthServerResponse();
            if (!response.Success)
            {
                // Server từ chối rõ ràng (khóa, hết hạn, thu hồi máy...) thì không dùng cache để lách.
                AuthStateStore.Delete();
                return AuthResult.Failure(MessageOf(response));
            }

            LeaseCheck refreshed = LeaseVerifier.Verify(response.Lease, deviceHash, DateTimeOffset.UtcNow, out var payload, out string message);
            if (refreshed != LeaseCheck.Valid || payload == null)
            {
                AuthStateStore.Delete();
                return AuthResult.Failure(message);
            }

            state.Lease = response.Lease;
            AuthStateStore.Save(state);
            CurrentSession = payload;
            return AuthResult.Success(payload);
        }

        public static void Logout()
        {
            CurrentSession = null;
            AuthStateStore.Delete();
        }

        private static AuthResult UseCachedOrFail(LeaseCheck cached, LeasePayload? payload, string cachedMessage, string failure)
        {
            if (cached == LeaseCheck.Valid && payload != null)
            {
                CurrentSession = payload;
                return AuthResult.Success(payload, "Đang dùng phiên ngoại tuyến.");
            }
            return AuthResult.Failure(cached == LeaseCheck.Invalid ? failure : cachedMessage);
        }

        private static string MessageOf(AuthServerResponse response) => response.Code switch
        {
            // Tài khoản chưa tích IsActive (mới đăng ký hoặc đã bị khóa): không cấp phiên, chỉ hướng dẫn liên hệ.
            "INACTIVE" => "Tài khoản chưa được kích hoạt. Vui lòng liên hệ nhà cung cấp để kích hoạt tài khoản.",
            "EXPIRED" => "Tài khoản đã hết hạn. Vui lòng liên hệ nhà cung cấp để gia hạn.",
            _ => string.IsNullOrWhiteSpace(response.Message) ? "Không thể xác thực tài khoản." : response.Message
        };
    }
}
