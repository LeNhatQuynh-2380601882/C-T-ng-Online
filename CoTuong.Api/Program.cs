using CoTuong.Api.Hubs;
using CoTuong.Api.Services;
using CoTuong.Data;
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

// SPAC-17: schedule quét theo lô và xóa tài khoản chưa kích hoạt sau 24h + dọn phiên OTP
builder.Services.Configure<UnverifiedAccountCleanupOptions>(
    builder.Configuration.GetSection(UnverifiedAccountCleanupOptions.SectionName));
builder.Services.AddSingleton<IOtpSessionStore>(InMemoryOtpSessionStore.Shared);
builder.Services.AddScoped<IUnverifiedAccountRepository, EfUnverifiedAccountRepository>();
builder.Services.AddSingleton<IActivationReminderSender, LoggingActivationReminderSender>();
builder.Services.AddHostedService<UnverifiedAccountCleanupHostedService>();

// SPAC-25: ván cờ theo phòng. Ván sống qua nhiều kết nối nên nơi giữ ván là singleton
builder.Services.AddSingleton<IGameSessionStore, InMemoryGameSessionStore>();
builder.Services.AddScoped<IGameRoomReader, GameRoomReader>();
builder.Services.AddScoped<GameService>();

var app = builder.Build();

app.MapControllers();
app.MapHub<RoomHub>("/hubs/room");
app.MapHub<GameHub>("/hubs/game");
app.MapGet("/", () => "Co Tuong API is running");
app.MapHealthChecks("/api/health");

app.Run();