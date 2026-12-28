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

// SPAC-31: quản lý tạo, chỉnh sửa và đóng phòng + thông báo SignalR realtime
builder.Services.AddScoped<IRoomRepository, EfRoomRepository>();
builder.Services.AddSingleton<IRoomRealtimeNotifier, SignalRRoomRealtimeNotifier>();
builder.Services.AddScoped<RoomManagementService>();

var app = builder.Build();

app.MapControllers();
app.MapHub<RoomHub>("/hubs/room");
app.MapGet("/", () => "Co Tuong API is running");
app.MapHealthChecks("/api/health");

app.Run();