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

var app = builder.Build();

app.MapControllers();
app.MapHub<RoomHub>("/hubs/room");
app.MapGet("/", () => "Co Tuong API is running");
app.MapHealthChecks("/api/health");

app.Run();