using CoTuong.Api.Hubs;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Development.Local.json", optional: true);
builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddSingleton<OnlineUserTracker>();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>();

// Background job: đóng phòng idle 30p + hủy lời mời hết hạn 60s + xóa tài khoản chưa kích hoạt 24h
builder.Services.AddHostedService<RoomCleanupService>();

var app = builder.Build();

app.UseCors();
app.MapControllers();
app.MapHub<RoomHub>("/hubs/room");
app.MapGet("/", () => "Co Tuong API is running");
app.MapHealthChecks("/api/health");

app.Run();
