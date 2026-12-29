using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CoTuong.Api.Controllers;
using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CoTuong.Api.Tests;

public class AuthAndProfileTests
{
    private sealed class FakeClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class FakeAuthUserRepository : IAuthUserRepository
    {
        private long _nextId = 1;
        public List<User> Users { get; } = new();

        public Task<bool> ExistsByUsernameAsync(string username, CancellationToken ct = default)
            => Task.FromResult(Users.Any(u => string.Equals(u.Username, username.Trim(), StringComparison.OrdinalIgnoreCase)));

        public Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default)
            => Task.FromResult(Users.Any(u => u.Email is not null && string.Equals(u.Email, email.Trim(), StringComparison.OrdinalIgnoreCase)));

        public Task<User?> FindByIdAsync(long userId, CancellationToken ct = default)
            => Task.FromResult(Users.FirstOrDefault(u => u.Id == userId));

        public Task<User?> FindByUsernameAsync(string username, CancellationToken ct = default)
            => Task.FromResult(Users.FirstOrDefault(u => string.Equals(u.Username, username.Trim(), StringComparison.OrdinalIgnoreCase)));

        public Task<User?> FindByEmailAsync(string email, CancellationToken ct = default)
            => Task.FromResult(Users.FirstOrDefault(u => u.Email is not null && string.Equals(u.Email, email.Trim(), StringComparison.OrdinalIgnoreCase)));

        public Task<User?> FindByUsernameOrEmailAsync(string identifier, CancellationToken ct = default)
        {
            var id = identifier.Trim();
            return Task.FromResult(Users.FirstOrDefault(u =>
                string.Equals(u.Username, id, StringComparison.OrdinalIgnoreCase) ||
                (u.Email is not null && string.Equals(u.Email, id, StringComparison.OrdinalIgnoreCase))));
        }

        public Task AddAsync(User user, CancellationToken ct = default)
        {
            if (user.Id == 0) user.Id = _nextId++;
            Users.Add(user);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(User user, CancellationToken ct = default)
        {
            Users.Remove(user);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeEmailSender : IAuthEmailSender
    {
        public bool ShouldFail { get; set; }
        public List<(string Email, string Username, string Otp)> RegistrationOtps { get; } = new();
        public List<(string Email, string Username, string Otp)> ResetOtps { get; } = new();
        public List<(string Email, string Username)> PasswordChangedNotifications { get; } = new();

        public Task SendRegistrationOtpAsync(string toEmail, string username, string otp, TimeSpan expiresIn, CancellationToken ct = default)
        {
            if (ShouldFail) throw new EmailDeliveryException("SMTP failed");
            RegistrationOtps.Add((toEmail, username, otp));
            return Task.CompletedTask;
        }

        public Task SendPasswordResetOtpAsync(string toEmail, string username, string otp, TimeSpan expiresIn, CancellationToken ct = default)
        {
            if (ShouldFail) throw new EmailDeliveryException("SMTP failed");
            ResetOtps.Add((toEmail, username, otp));
            return Task.CompletedTask;
        }

        public Task SendPasswordChangedNotificationAsync(string toEmail, string username, DateTimeOffset changedAt, CancellationToken ct = default)
        {
            if (ShouldFail) throw new EmailDeliveryException("SMTP failed");
            PasswordChangedNotifications.Add((toEmail, username));
            return Task.CompletedTask;
        }
    }

    private const string TestJwtSecret = "UnitTest-Only-Jwt-Signing-Key-With-At-Least-32-Bytes!";

    private sealed class TestFixture
    {
        public FakeClock Clock { get; } = new();
        public FakeAuthUserRepository Users { get; } = new();
        public InMemoryOtpSessionStore OtpStore { get; } = new();
        public Pbkdf2PasswordHasher Hasher { get; } = new();
        public FakeEmailSender EmailSender { get; } = new();
        public InMemoryAuthSecurityStateStore SecurityState { get; } = new();
        public JwtTokenService JwtService { get; }
        public IConfiguration Config { get; }

        public TestFixture(JwtOptions? jwtOptions = null)
        {
            Config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:DefaultAvatarUrl"] = "/avatars/default-avatar.svg"
                })
                .Build();
            JwtService = new JwtTokenService(
                Options.Create(jwtOptions ?? new JwtOptions { SecretKey = TestJwtSecret }),
                SecurityState);
        }

        public AuthController CreateAuthController(ClaimsPrincipal? principal = null)
        {
            var ctrl = new AuthController(
                Users,
                OtpStore,
                Hasher,
                EmailSender,
                JwtService,
                SecurityState,
                Config,
                NullLogger<AuthController>.Instance,
                Clock);

            ctrl.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = principal ?? new ClaimsPrincipal() }
            };
            return ctrl;
        }

        public UsersController CreateUsersController(ClaimsPrincipal? principal = null)
        {
            var ctrl = new UsersController(Users, Config, Clock)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext { User = principal ?? new ClaimsPrincipal() }
                }
            };
            return ctrl;
        }
    }

    private static RegisterRequest ValidRegister(string username = "hung_player1", string email = "hung@example.com")
        => new()
        {
            Username = username,
            Password = "Password@123",
            ConfirmPassword = "Password@123",
            FullName = "Phan Quốc Hùng",
            Email = email,
            AcceptTerms = true
        };

    // ==================== SPAC-15 TESTS ====================

    [Fact]
    public async Task Register_RejectsMissingRequiredFields_AndInvalidFormats()
    {
        var fx = new TestFixture();
        var ctrl = fx.CreateAuthController();

        var result = await ctrl.Register(new RegisterRequest
        {
            Username = "ab",
            Password = "weakpassword",
            ConfirmPassword = "different",
            FullName = "",
            Email = "",
            AcceptTerms = false,
            Phone = "abc",
            BirthDate = "2099-01-01",
            Gender = "InvalidGender",
            AvatarUrl = "javascript:alert(1)"
        });

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(fx.Users.Users);
    }

    [Fact]
    public async Task Register_ValidRequest_HashesPassword_SetsDefaultAvatar_SendsOtp_AndDoesNotExposeOtp()
    {
        var fx = new TestFixture();
        var ctrl = fx.CreateAuthController();

        var result = await ctrl.Register(ValidRegister());
        var obj = Assert.IsType<ObjectResult>(result);
        Assert.Equal(201, obj.StatusCode);

        var body = Assert.IsType<RegisterResponse>(obj.Value);
        Assert.Equal("hung_player1", body.Username);
        Assert.Equal("/avatars/default-avatar.svg", body.AvatarUrl);
        Assert.False(body.IsVerified);
        Assert.Null(typeof(RegisterResponse).GetProperty("OtpPreview"));

        var saved = Assert.Single(fx.Users.Users);
        Assert.StartsWith("PBKDF2$", saved.PasswordHash);
        Assert.True(saved.PasswordHash.Length <= 100);
        Assert.Single(fx.EmailSender.RegistrationOtps);
        Assert.Equal(6, fx.EmailSender.RegistrationOtps[0].Otp.Length);
    }

    [Fact]
    public async Task Register_RejectsDuplicateUsernameAndDuplicateEmail()
    {
        var fx = new TestFixture();
        var ctrl = fx.CreateAuthController();

        Assert.Equal(201, Assert.IsType<ObjectResult>(await ctrl.Register(ValidRegister("player_01", "a@example.com"))).StatusCode);
        Assert.IsType<ConflictObjectResult>(await ctrl.Register(ValidRegister("player_01", "b@example.com")));
        Assert.IsType<ConflictObjectResult>(await ctrl.Register(ValidRegister("player_02", "A@EXAMPLE.COM")));
    }

    [Fact]
    public async Task Register_WhenSmtpFails_Returns503_AndRollsBackUserAndOtp()
    {
        var fx = new TestFixture();
        fx.EmailSender.ShouldFail = true;
        var ctrl = fx.CreateAuthController();

        var result = await ctrl.Register(ValidRegister());
        var obj = Assert.IsType<ObjectResult>(result);
        Assert.Equal(503, obj.StatusCode);
        Assert.Empty(fx.Users.Users);
        Assert.False(fx.OtpStore.Exists("hung_player1"));
    }

    // ==================== SPAC-16 TESTS ====================

    [Fact]
    public async Task VerifyOtp_ActivatesAccount_AndOtpIsSingleUse()
    {
        var fx = new TestFixture();
        var ctrl = fx.CreateAuthController();

        await ctrl.Register(ValidRegister());
        var otp = fx.EmailSender.RegistrationOtps[0].Otp;

        var ok = await ctrl.VerifyOtp(new VerifyOtpRequest { Username = "hung_player1", Otp = otp });
        Assert.IsType<OkObjectResult>(ok);
        Assert.True(fx.Users.Users[0].IsVerified);

        // Dùng lại OTP lần 2 phải bị từ chối
        var reuse = await ctrl.VerifyOtp(new VerifyOtpRequest { Username = "hung_player1", Otp = otp });
        Assert.IsType<BadRequestObjectResult>(reuse);
    }

    [Fact]
    public async Task VerifyOtp_FifthWrongAttempt_ImmediatelyInvalidatesOtp()
    {
        var fx = new TestFixture();
        var ctrl = fx.CreateAuthController();

        await ctrl.Register(ValidRegister());
        var correctOtp = fx.EmailSender.RegistrationOtps[0].Otp;
        var wrongOtp = correctOtp == "000000" ? "111111" : "000000";

        for (int i = 0; i < 5; i++)
        {
            var wrongRes = await ctrl.VerifyOtp(new VerifyOtpRequest { Username = "hung_player1", Otp = wrongOtp });
            Assert.IsType<BadRequestObjectResult>(wrongRes);
        }

        // Sau lần sai thứ 5, OTP đã bị hủy ngay lập tức -> nhập đúng cũng phải fail
        Assert.False(fx.OtpStore.Exists("hung_player1"));
        var afterLock = await ctrl.VerifyOtp(new VerifyOtpRequest { Username = "hung_player1", Otp = correctOtp });
        Assert.IsType<BadRequestObjectResult>(afterLock);
        Assert.False(fx.Users.Users[0].IsVerified);
    }

    [Fact]
    public async Task VerifyOtp_RejectsExpiredOtp_AndResendEnforces60sCooldown()
    {
        var fx = new TestFixture();
        var ctrl = fx.CreateAuthController();

        await ctrl.Register(ValidRegister());
        var firstOtp = fx.EmailSender.RegistrationOtps[0].Otp;

        // Trong vòng 60s -> resend bị 429
        fx.Clock.Advance(TimeSpan.FromSeconds(30));
        var tooEarly = await ctrl.ResendOtp(new ResendOtpRequest { Username = "hung_player1" });
        Assert.Equal(429, Assert.IsType<ObjectResult>(tooEarly).StatusCode);

        // Sau 60s -> resend thành công, OTP mới vô hiệu hóa OTP cũ
        fx.Clock.Advance(TimeSpan.FromSeconds(35));
        var resendOk = await ctrl.ResendOtp(new ResendOtpRequest { Username = "hung_player1" });
        Assert.IsType<OkObjectResult>(resendOk);
        var secondOtp = fx.EmailSender.RegistrationOtps[1].Otp;

        if (firstOtp != secondOtp)
        {
            Assert.IsType<BadRequestObjectResult>(await ctrl.VerifyOtp(new VerifyOtpRequest { Username = "hung_player1", Otp = firstOtp }));
        }

        // Quá 5 phút -> hết hạn
        fx.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.IsType<BadRequestObjectResult>(await ctrl.VerifyOtp(new VerifyOtpRequest { Username = "hung_player1", Otp = secondOtp }));
    }

    // ==================== SPAC-28 TESTS ====================

    [Fact]
    public async Task Login_SupportsUsernameAndEmail_BlocksUnverified_AndUpgradesLegacySha256()
    {
        var fx = new TestFixture();
        var ctrl = fx.CreateAuthController();

        // Tài khoản chưa kích hoạt bị 403
        await ctrl.Register(ValidRegister("hung_unverified", "unv@example.com"));
        var unvLogin = await ctrl.Login(new LoginRequest { Identifier = "hung_unverified", Password = "Password@123" });
        Assert.Equal(403, Assert.IsType<ObjectResult>(unvLogin).StatusCode);

        // Tài khoản cũ dùng SHA-256 hex
        var legacySha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("Password@123")));
        await fx.Users.AddAsync(new User
        {
            Username = "legacy_user",
            Email = "legacy@example.com",
            FullName = "Legacy Player",
            PasswordHash = legacySha,
            IsVerified = true,
            CreatedAt = fx.Clock.GetUtcNow()
        });

        // Đăng nhập bằng email thành công và tự nâng cấp lên PBKDF2
        var ok = Assert.IsType<OkObjectResult>(await ctrl.Login(new LoginRequest
        {
            Identifier = "legacy@example.com",
            Password = "Password@123",
            RememberMe = true
        }));
        var payload = Assert.IsType<LoginResponse>(ok.Value);
        Assert.False(string.IsNullOrWhiteSpace(payload.AccessToken));
        Assert.StartsWith("PBKDF2$", fx.Users.Users.First(u => u.Username == "legacy_user").PasswordHash);
    }

    [Fact]
    public async Task Login_LocksAccountFor15Minutes_After5ConsecutiveFailures()
    {
        var fx = new TestFixture();
        var ctrl = fx.CreateAuthController();
        await fx.Users.AddAsync(new User
        {
            Username = "lock_tester",
            Email = "lock@example.com",
            FullName = "Lock Tester",
            PasswordHash = fx.Hasher.HashPassword("Password@123"),
            IsVerified = true,
            CreatedAt = fx.Clock.GetUtcNow()
        });

        for (int i = 0; i < 4; i++)
            Assert.IsType<UnauthorizedObjectResult>(await ctrl.Login(new LoginRequest { Identifier = "lock_tester", Password = "Wrong@123" }));

        // Lần sai thứ 5 -> 423 Locked 15 phút
        var fifth = Assert.IsType<ObjectResult>(await ctrl.Login(new LoginRequest { Identifier = "lock_tester", Password = "Wrong@123" }));
        Assert.Equal(423, fifth.StatusCode);

        // Nhập đúng trong khi đang bị khóa -> vẫn 423
        var duringLock = Assert.IsType<ObjectResult>(await ctrl.Login(new LoginRequest { Identifier = "lock_tester", Password = "Password@123" }));
        Assert.Equal(423, duringLock.StatusCode);

        // Sau 15 phút -> đăng nhập lại thành công
        fx.Clock.Advance(TimeSpan.FromMinutes(15));
        Assert.IsType<OkObjectResult>(await ctrl.Login(new LoginRequest { Identifier = "lock_tester", Password = "Password@123" }));
    }

    [Fact]
    public async Task Logout_RevokesCurrentJwtSession()
    {
        var fx = new TestFixture();
        var user = new User
        {
            Username = "logout_user",
            Email = "logout@example.com",
            FullName = "Logout User",
            PasswordHash = fx.Hasher.HashPassword("Password@123"),
            IsVerified = true,
            CreatedAt = fx.Clock.GetUtcNow()
        };
        await fx.Users.AddAsync(user);

        var loginCtrl = fx.CreateAuthController();
        var loginOk = Assert.IsType<OkObjectResult>(await loginCtrl.Login(new LoginRequest { Identifier = "logout_user", Password = "Password@123" }));
        var token = Assert.IsType<LoginResponse>(loginOk.Value).AccessToken;

        var principal = fx.JwtService.ValidateToken(token, fx.Clock.GetUtcNow());
        Assert.NotNull(principal);

        var authedCtrl = fx.CreateAuthController(principal);
        Assert.IsType<OkObjectResult>(authedCtrl.Logout());

        // Sau logout, token bị vô hiệu hóa ngay
        Assert.Null(fx.JwtService.ValidateToken(token, fx.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task ForgotAndResetPassword_EnforcesGenericResponse_RateLimit_10MinWindow_AndRevokesSessions()
    {
        var fx = new TestFixture();
        var user = new User
        {
            Username = "reset_user",
            Email = "reset@example.com",
            FullName = "Reset User",
            Phone = "0901234567",
            PasswordHash = fx.Hasher.HashPassword("OldPass@123"),
            IsVerified = true,
            CreatedAt = fx.Clock.GetUtcNow()
        };
        await fx.Users.AddAsync(user);

        var ctrl = fx.CreateAuthController();
        var loginOk = Assert.IsType<OkObjectResult>(await ctrl.Login(new LoginRequest { Identifier = "reset_user", Password = "OldPass@123" }));
        var oldToken = Assert.IsType<LoginResponse>(loginOk.Value).AccessToken;
        Assert.NotNull(fx.JwtService.ValidateToken(oldToken, fx.Clock.GetUtcNow()));

        // Email không tồn tại vẫn trả 200 chung và không gửi email
        Assert.IsType<OkObjectResult>(await ctrl.ForgotPassword(new ForgotPasswordRequest { Email = "unknown@example.com" }));
        Assert.Empty(fx.EmailSender.ResetOtps);

        // Email hợp lệ -> gửi OTP
        Assert.IsType<OkObjectResult>(await ctrl.ForgotPassword(new ForgotPasswordRequest { Email = "reset@example.com" }));
        Assert.Single(fx.EmailSender.ResetOtps);
        var otp = fx.EmailSender.ResetOtps[0].Otp;

        // Xác thực OTP -> nhận resetToken hiệu lực 10 phút
        var verifyOk = Assert.IsType<OkObjectResult>(ctrl.VerifyResetOtp(new VerifyResetOtpRequest { Email = "reset@example.com", Otp = otp }));
        var resetToken = verifyOk.Value!.GetType().GetProperty("resetToken")!.GetValue(verifyOk.Value)!.ToString()!;

        // Không được đặt trùng mật khẩu cũ
        Assert.IsType<BadRequestObjectResult>(await ctrl.ResetPassword(new ResetPasswordRequest
        {
            Email = "reset@example.com",
            ResetToken = resetToken,
            NewPassword = "OldPass@123",
            ConfirmPassword = "OldPass@123"
        }));

        // Đặt mật khẩu mới trong cửa sổ 10 phút
        fx.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.IsType<OkObjectResult>(await ctrl.ResetPassword(new ResetPasswordRequest
        {
            Email = "reset@example.com",
            ResetToken = resetToken,
            NewPassword = "NewPass@456",
            ConfirmPassword = "NewPass@456"
        }));

        // Phiên cũ bị thu hồi, email thông báo đã gửi, thông tin cá nhân được bảo toàn
        Assert.Null(fx.JwtService.ValidateToken(oldToken, fx.Clock.GetUtcNow()));
        Assert.Single(fx.EmailSender.PasswordChangedNotifications);
        Assert.Equal("0901234567", user.Phone);
        Assert.Equal("Reset User", user.FullName);

        // Đăng nhập bằng mật khẩu mới thành công
        fx.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.IsType<OkObjectResult>(await ctrl.Login(new LoginRequest { Identifier = "reset_user", Password = "NewPass@456" }));
    }

    [Fact]
    public async Task ForgotPassword_EnforcesMax5RequestsPerHour()
    {
        var fx = new TestFixture();
        await fx.Users.AddAsync(new User
        {
            Username = "rate_user",
            Email = "rate@example.com",
            FullName = "Rate User",
            PasswordHash = fx.Hasher.HashPassword("Password@123"),
            IsVerified = true,
            CreatedAt = fx.Clock.GetUtcNow()
        });

        var ctrl = fx.CreateAuthController();
        for (int i = 0; i < 5; i++)
        {
            Assert.IsType<OkObjectResult>(await ctrl.ForgotPassword(new ForgotPasswordRequest { Email = "rate@example.com" }));
            fx.Clock.Advance(TimeSpan.FromSeconds(65));
        }

        // Lần thứ 6 trong 1 giờ -> 429
        var sixth = Assert.IsType<ObjectResult>(await ctrl.ForgotPassword(new ForgotPasswordRequest { Email = "rate@example.com" }));
        Assert.Equal(429, sixth.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_RevokesOldSessions_AndSendsNotificationEmail()
    {
        var fx = new TestFixture();
        var user = new User
        {
            Username = "change_pwd_user",
            Email = "changepwd@example.com",
            FullName = "Change Pwd",
            PasswordHash = fx.Hasher.HashPassword("Current@123"),
            IsVerified = true,
            CreatedAt = fx.Clock.GetUtcNow()
        };
        await fx.Users.AddAsync(user);

        var loginCtrl = fx.CreateAuthController();
        var token = Assert.IsType<LoginResponse>(
            Assert.IsType<OkObjectResult>(await loginCtrl.Login(new LoginRequest { Identifier = "change_pwd_user", Password = "Current@123" })).Value
        ).AccessToken;
        var principal = fx.JwtService.ValidateToken(token, fx.Clock.GetUtcNow())!;

        fx.Clock.Advance(TimeSpan.FromSeconds(2));
        var authedCtrl = fx.CreateAuthController(principal);
        Assert.IsType<OkObjectResult>(await authedCtrl.ChangePassword(new ChangePasswordRequest
        {
            CurrentPassword = "Current@123",
            NewPassword = "Updated@456",
            ConfirmPassword = "Updated@456"
        }));

        Assert.Null(fx.JwtService.ValidateToken(token, fx.Clock.GetUtcNow()));
        Assert.Single(fx.EmailSender.PasswordChangedNotifications);
    }

    // ==================== SPAC-30 TESTS ====================

    [Fact]
    public async Task UsersMe_GetAndPartialPut_PreservesOtherFields_AndRejectsUsernameOrEmailChange()
    {
        var fx = new TestFixture();
        var user = new User
        {
            Username = "profile_user",
            Email = "profile@example.com",
            FullName = "Phan Quốc Hùng",
            Phone = "0909123456",
            BirthDate = new DateOnly(2003, 5, 10),
            Gender = "Nam",
            AvatarUrl = "/avatars/default-avatar.svg",
            PasswordHash = fx.Hasher.HashPassword("Password@123"),
            IsVerified = true,
            CreatedAt = fx.Clock.GetUtcNow()
        };
        await fx.Users.AddAsync(user);

        var issued = fx.JwtService.GenerateToken(user, false, fx.Clock.GetUtcNow());
        var principal = fx.JwtService.ValidateToken(issued.Token, fx.Clock.GetUtcNow())!;
        var ctrl = fx.CreateUsersController(principal);

        // GET /api/users/me
        var getOk = Assert.IsType<OkObjectResult>(await ctrl.GetMe());
        var profile = Assert.IsType<UserProfileResponse>(getOk.Value);
        Assert.Equal("profile_user", profile.Username);
        Assert.Equal("profile@example.com", profile.Email);
        Assert.Equal("2003-05-10", profile.BirthDate);
        Assert.Null(typeof(UserProfileResponse).GetProperty("PasswordHash"));

        // PUT /api/users/me chỉ cập nhật FullName & AvatarUrl -> giữ nguyên Phone, BirthDate, Gender
        var putOk = Assert.IsType<OkObjectResult>(await ctrl.UpdateMe(new UpdateProfileRequest
        {
            FullName = "Phan Quốc Hùng Updated",
            AvatarUrl = "https://cdn.example.com/avatar.png"
        }));
        var updated = Assert.IsType<UserProfileResponse>(putOk.Value);
        Assert.Equal("Phan Quốc Hùng Updated", updated.FullName);
        Assert.Equal("https://cdn.example.com/avatar.png", updated.AvatarUrl);
        Assert.Equal("0909123456", updated.Phone);
        Assert.Equal("2003-05-10", updated.BirthDate);
        Assert.Equal("Nam", updated.Gender);

        // Từ chối đổi username hoặc email
        Assert.IsType<BadRequestObjectResult>(await ctrl.UpdateMe(new UpdateProfileRequest { Username = "other_name" }));
        Assert.IsType<BadRequestObjectResult>(await ctrl.UpdateMe(new UpdateProfileRequest { Email = "hack@example.com" }));
    }

    // ==================== JWT SECRET & SESSION POLICY TESTS ====================

    [Fact]
    public void JwtTokenService_ThrowsWhenSecretMissingOrTooShort()
    {
        var prevEnv = Environment.GetEnvironmentVariable(JwtOptions.SecretEnvVarName);
        try
        {
            Environment.SetEnvironmentVariable(JwtOptions.SecretEnvVarName, null);

            var emptyOpts = new JwtOptions { SecretKey = "" };
            Assert.False(JwtTokenService.HasValidSecret(emptyOpts));
            Assert.Throws<InvalidOperationException>(() =>
                new JwtTokenService(Options.Create(emptyOpts), new InMemoryAuthSecurityStateStore()));

            var shortOpts = new JwtOptions { SecretKey = "too-short-secret" };
            Assert.False(JwtTokenService.HasValidSecret(shortOpts));
            Assert.Throws<InvalidOperationException>(() =>
                new JwtTokenService(Options.Create(shortOpts), new InMemoryAuthSecurityStateStore()));
        }
        finally
        {
            Environment.SetEnvironmentVariable(JwtOptions.SecretEnvVarName, prevEnv);
        }
    }

    [Fact]
    public void Session_Enforces30MinuteIdleTimeout_SeparateFromAbsoluteJwtExpiry()
    {
        var fx = new TestFixture(new JwtOptions
        {
            SecretKey = TestJwtSecret,
            AccessTokenMinutes = 120,
            IdleTimeoutMinutes = 30
        });
        var user = new User { Id = 101, Username = "idle_player", Email = "idle@example.com", IsVerified = true };

        var issued = fx.JwtService.GenerateToken(user, rememberMe: false, fx.Clock.GetUtcNow());

        // Hoạt động sau 20 phút -> phiên vẫn hợp lệ và làm mới mốc hoạt động
        fx.Clock.Advance(TimeSpan.FromMinutes(20));
        Assert.NotNull(fx.JwtService.ValidateToken(issued.Token, fx.Clock.GetUtcNow()));

        // Hoạt động tiếp sau 25 phút nữa (tổng 45 phút < 120 phút tuyệt đối, idle 25 phút < 30 phút) -> vẫn hợp lệ
        fx.Clock.Advance(TimeSpan.FromMinutes(25));
        Assert.NotNull(fx.JwtService.ValidateToken(issued.Token, fx.Clock.GetUtcNow()));

        // Không hoạt động đúng 30 phút (tổng 75 phút < 120 phút tuyệt đối) -> hết phiên do idle timeout
        fx.Clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Null(fx.JwtService.ValidateToken(issued.Token, fx.Clock.GetUtcNow()));

        // Kiểm tra thời hạn tuyệt đối 120 phút ngay cả khi hoạt động liên tục mỗi 20 phút
        var issued2 = fx.JwtService.GenerateToken(user, rememberMe: false, fx.Clock.GetUtcNow());
        for (int i = 0; i < 5; i++)
        {
            fx.Clock.Advance(TimeSpan.FromMinutes(20));
            Assert.NotNull(fx.JwtService.ValidateToken(issued2.Token, fx.Clock.GetUtcNow()));
        }
        fx.Clock.Advance(TimeSpan.FromMinutes(20)); // đúng mốc 120 phút -> hết hạn tuyệt đối
        Assert.Null(fx.JwtService.ValidateToken(issued2.Token, fx.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task Session_DoesNotExpireOnIdleTimeout_WhenUserIsInActiveMatch()
    {
        var fx = new TestFixture(new JwtOptions
        {
            SecretKey = TestJwtSecret,
            AccessTokenMinutes = 120,
            IdleTimeoutMinutes = 30
        });
        var user = new User { Id = 202, Username = "match_player", Email = "match@example.com", IsVerified = true };

        var issued = fx.JwtService.GenerateToken(user, rememberMe: false, fx.Clock.GetUtcNow());

        // Đã qua 35 phút (> 30 phút idle), nhưng người dùng đang trong trận đấu -> KHÔNG hết phiên
        fx.Clock.Advance(TimeSpan.FromMinutes(35));
        var stillActive = await fx.JwtService.ValidateTokenAsync(
            issued.Token,
            fx.Clock.GetUtcNow(),
            (uid, _) => Task.FromResult(uid == user.Id));
        Assert.NotNull(stillActive);

        // Sau khi trận đấu kết thúc và không hoạt động thêm 30 phút -> hết phiên bình thường
        fx.Clock.Advance(TimeSpan.FromMinutes(30));
        var expiredAfterMatch = await fx.JwtService.ValidateTokenAsync(
            issued.Token,
            fx.Clock.GetUtcNow(),
            (_, _) => Task.FromResult(false));
        Assert.Null(expiredAfterMatch);
    }

    [Fact]
    public async Task Session_RememberMe_SupportsUpTo30Days_AndStillRespectsLogoutAndPasswordChange()
    {
        // Cấu hình vượt 30 ngày (90) vẫn phải bị giới hạn tối đa 30 ngày
        var fx = new TestFixture(new JwtOptions
        {
            SecretKey = TestJwtSecret,
            AccessTokenMinutes = 120,
            IdleTimeoutMinutes = 30,
            RememberMeDays = 90
        });
        var user = new User
        {
            Id = 303,
            Username = "remember_player",
            Email = "remember@example.com",
            FullName = "Remember Player",
            PasswordHash = fx.Hasher.HashPassword("Password@123"),
            IsVerified = true,
            CreatedAt = fx.Clock.GetUtcNow()
        };
        await fx.Users.AddAsync(user);

        var start = fx.Clock.GetUtcNow();
        var issued = fx.JwtService.GenerateToken(user, rememberMe: true, start);
        Assert.Equal(start.AddDays(30), issued.ExpiresAt);

        // Không hoạt động 15 ngày vẫn hợp lệ với Remember Me
        fx.Clock.Advance(TimeSpan.FromDays(15));
        Assert.NotNull(fx.JwtService.ValidateToken(issued.Token, fx.Clock.GetUtcNow()));

        // Hết đúng 30 ngày -> hết hạn
        fx.Clock.Advance(TimeSpan.FromDays(15));
        Assert.Null(fx.JwtService.ValidateToken(issued.Token, fx.Clock.GetUtcNow()));

        // Phiên Remember Me mới vẫn bị thu hồi ngay khi logout
        var issued2 = fx.JwtService.GenerateToken(user, rememberMe: true, fx.Clock.GetUtcNow());
        var principal2 = fx.JwtService.ValidateToken(issued2.Token, fx.Clock.GetUtcNow())!;
        var authedCtrl = fx.CreateAuthController(principal2);
        Assert.IsType<OkObjectResult>(authedCtrl.Logout());
        Assert.Null(fx.JwtService.ValidateToken(issued2.Token, fx.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task Heartbeat_UpdatesExactSessionLastActivity_AndPreventsFalseLogoutAfterLongMatch()
    {
        // Mặc định AccessTokenMinutes = 480 phút (8 giờ), IdleTimeoutMinutes = 30 phút
        var fx = new TestFixture();
        var user = new User { Id = 404, Username = "heartbeat_user", Email = "hb@example.com", IsVerified = true };

        var start = fx.Clock.GetUtcNow();
        var activeSession = fx.JwtService.GenerateToken(user, rememberMe: false, start);
        var otherSession = fx.JwtService.GenerateToken(user, rememberMe: false, start);
        Assert.Equal(start.AddMinutes(480), activeSession.ExpiresAt);

        // Mô phỏng trận đấu kéo dài 45 phút với heartbeat mỗi 5 phút
        for (int i = 1; i <= 9; i++)
        {
            fx.Clock.Advance(TimeSpan.FromMinutes(5));
            var principal = await fx.JwtService.ValidateTokenAsync(
                activeSession.Token,
                fx.Clock.GetUtcNow(),
                (uid, _) => Task.FromResult(uid == user.Id));
            Assert.NotNull(principal);

            var pingCtrl = fx.CreateAuthController(principal);
            Assert.IsType<OkObjectResult>(pingCtrl.Ping());
            Assert.Equal(fx.Clock.GetUtcNow(), fx.SecurityState.GetSessionLastActivity(activeSession.Jti));
        }

        // Phiên thứ 2 không có heartbeat đã không hoạt động 45 phút -> phải hết phiên
        Assert.Equal(start, fx.SecurityState.GetSessionLastActivity(otherSession.Jti));
        Assert.Null(fx.JwtService.ValidateToken(otherSession.Token, fx.Clock.GetUtcNow()));

        // Trận đấu kết thúc (isUserInActiveMatch = false), 5 phút sau gửi request đầu tiên -> vẫn thành công, không bị đăng xuất oan
        fx.Clock.Advance(TimeSpan.FromMinutes(5));
        var postMatchPrincipal = await fx.JwtService.ValidateTokenAsync(
            activeSession.Token,
            fx.Clock.GetUtcNow(),
            (_, _) => Task.FromResult(false));
        Assert.NotNull(postMatchPrincipal);

        // Sau khi trận kết thúc và không hoạt động đủ 30 phút -> hết phiên bình thường
        fx.Clock.Advance(TimeSpan.FromMinutes(30));
        var expiredPrincipal = await fx.JwtService.ValidateTokenAsync(
            activeSession.Token,
            fx.Clock.GetUtcNow(),
            (_, _) => Task.FromResult(false));
        Assert.Null(expiredPrincipal);
    }

    [Fact]
    public async Task Heartbeat_RejectsUnauthenticated_Revoked_AndAbsolutelyExpired480MinTokens()
    {
        var fx = new TestFixture();
        var user = new User
        {
            Id = 505,
            Username = "hb_sec_user",
            Email = "hbsec@example.com",
            FullName = "HB Security",
            PasswordHash = fx.Hasher.HashPassword("Current@123"),
            IsVerified = true,
            CreatedAt = fx.Clock.GetUtcNow()
        };
        await fx.Users.AddAsync(user);

        // Chưa xác thực -> 401
        var anonCtrl = fx.CreateAuthController();
        Assert.IsType<UnauthorizedObjectResult>(anonCtrl.Ping());

        // Sau logout -> Ping trả 401
        var session1 = fx.JwtService.GenerateToken(user, rememberMe: false, fx.Clock.GetUtcNow());
        var principal1 = fx.JwtService.ValidateToken(session1.Token, fx.Clock.GetUtcNow())!;
        var ctrl1 = fx.CreateAuthController(principal1);
        Assert.IsType<OkObjectResult>(ctrl1.Logout());
        Assert.IsType<UnauthorizedObjectResult>(ctrl1.Ping());

        // Sau change-password -> Ping với phiên cũ trả 401
        fx.Clock.Advance(TimeSpan.FromSeconds(2));
        var session2 = fx.JwtService.GenerateToken(user, rememberMe: false, fx.Clock.GetUtcNow());
        var principal2 = fx.JwtService.ValidateToken(session2.Token, fx.Clock.GetUtcNow())!;
        fx.Clock.Advance(TimeSpan.FromSeconds(2));
        var ctrl2 = fx.CreateAuthController(principal2);
        Assert.IsType<OkObjectResult>(await ctrl2.ChangePassword(new ChangePasswordRequest
        {
            CurrentPassword = "Current@123",
            NewPassword = "Changed@456",
            ConfirmPassword = "Changed@456"
        }));
        Assert.IsType<UnauthorizedObjectResult>(ctrl2.Ping());
        Assert.Null(fx.JwtService.ValidateToken(session2.Token, fx.Clock.GetUtcNow()));

        // Hết hạn tuyệt đối 480 phút -> kể cả đang PLAYING và heartbeat liên tục vẫn bị từ chối (không bỏ qua exp)
        fx.Clock.Advance(TimeSpan.FromSeconds(2));
        var session3 = fx.JwtService.GenerateToken(user, rememberMe: false, fx.Clock.GetUtcNow());
        var principal3 = fx.JwtService.ValidateToken(session3.Token, fx.Clock.GetUtcNow())!;
        fx.Clock.Advance(TimeSpan.FromMinutes(480));
        Assert.Null(await fx.JwtService.ValidateTokenAsync(
            session3.Token,
            fx.Clock.GetUtcNow(),
            (uid, _) => Task.FromResult(uid == user.Id)));
        Assert.IsType<UnauthorizedObjectResult>(fx.CreateAuthController(principal3).Ping());
    }
}
