using CoTuong.Api.Hubs;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Development.Local.json", optional: true);
builder.Services.AddControllers();
builder.Services.AddSignalR();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>();

// Background job: đóng phòng idle 30p + hủy lời mời hết hạn 60s
builder.Services.AddHostedService<RoomCleanupService>();

// SPAC-31 & SPAC-32: quản lý phòng, tìm kiếm, vào/rời phòng, mời bạn + thông báo SignalR realtime
builder.Services.AddScoped<EfRoomRepository>();
builder.Services.AddScoped<IRoomRepository>(sp => sp.GetRequiredService<EfRoomRepository>());
builder.Services.AddScoped<IRoomLobbyRepository>(sp => sp.GetRequiredService<EfRoomRepository>());
builder.Services.AddSingleton<IOnlinePresenceTracker, InMemoryOnlinePresenceTracker>();
builder.Services.AddSingleton<SignalRRoomRealtimeNotifier>();
builder.Services.AddSingleton<IRoomRealtimeNotifier>(sp => sp.GetRequiredService<SignalRRoomRealtimeNotifier>());
builder.Services.AddSingleton<IRoomLobbyRealtimeNotifier>(sp => sp.GetRequiredService<SignalRRoomRealtimeNotifier>());
builder.Services.AddScoped<RoomManagementService>();
builder.Services.AddScoped<RoomLobbyService>();

// SPAC-22: lưu trữ bàn cờ theo phòng trong vùng nhớ đệm + sao lưu FEN khôi phục sự cố
builder.Services.AddSingleton<IRoomBoardSnapshotStore>(
    new FileRoomBoardSnapshotStore(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "room-boards")));
builder.Services.AddSingleton<IRoomBoardCache, InMemoryRoomBoardCache>();
builder.Services.AddHostedService<RoomBoardCacheCleanupService>();

// SPAC-17: schedule quét theo lô và xóa tài khoản chưa kích hoạt sau 24h + dọn phiên OTP
builder.Services.Configure<UnverifiedAccountCleanupOptions>(
    builder.Configuration.GetSection(UnverifiedAccountCleanupOptions.SectionName));
builder.Services.AddSingleton<IOtpSessionStore>(InMemoryOtpSessionStore.Shared);
builder.Services.AddScoped<IUnverifiedAccountRepository, EfUnverifiedAccountRepository>();
builder.Services.AddSingleton<IActivationReminderSender, LoggingActivationReminderSender>();
builder.Services.AddHostedService<UnverifiedAccountCleanupHostedService>();

// SPAC-25, SPAC-20: ván cờ theo phòng, bàn cờ giữ trong IRoomBoardCache của SPAC-22
builder.Services.AddScoped<IGameRoomReader, GameRoomReader>();
builder.Services.AddScoped<GameService>();

// SPAC-15, SPAC-16, SPAC-28, SPAC-30: đăng ký, OTP, đăng nhập JWT, quên/đổi mật khẩu và hồ sơ cá nhân
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.SectionName));
builder.Services
    .AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .Validate(
        JwtTokenService.HasValidSecret,
        $"Thiếu cấu hình bảo mật JWT: vui lòng thiết lập 'Jwt:SecretKey' (hoặc biến môi trường 'Jwt__SecretKey' / '{JwtOptions.SecretEnvVarName}') với độ dài tối thiểu {JwtOptions.MinSecretByteLength} byte.")
    .ValidateOnStart();
builder.Services.AddScoped<IAuthUserRepository, EfAuthUserRepository>();
builder.Services.AddScoped<IActiveMatchChecker, EfActiveMatchChecker>();
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<IAuthEmailSender, SmtpAuthEmailSender>();
builder.Services.AddSingleton<IAuthSecurityStateStore, InMemoryAuthSecurityStateStore>();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services
    .AddAuthentication(JwtBearerAuthHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, JwtBearerAuthHandler>(JwtBearerAuthHandler.SchemeName, null);
builder.Services.AddAuthorization();

var app = builder.Build();

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<RoomHub>("/hubs/room");
app.MapHub<GameHub>("/hubs/game");
app.MapGet("/", () => "Co Tuong API is running");
app.MapHealthChecks("/api/health");

app.Run();