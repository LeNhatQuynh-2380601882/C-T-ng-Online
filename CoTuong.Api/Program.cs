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

// SPAC-22: lưu trữ bàn cờ theo phòng trong vùng nhớ đệm + sao lưu FEN khôi phục sự cố
builder.Services.AddSingleton<IRoomBoardSnapshotStore>(
    new FileRoomBoardSnapshotStore(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "room-boards")));
builder.Services.AddSingleton<IRoomBoardCache, InMemoryRoomBoardCache>();
builder.Services.AddHostedService<RoomBoardCacheCleanupService>();

var app = builder.Build();

app.MapControllers();
app.MapHub<RoomHub>("/hubs/room");
app.MapGet("/", () => "Co Tuong API is running");
app.MapHealthChecks("/api/health");

app.Run();