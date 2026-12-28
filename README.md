# Hệ Thống Cờ Tướng Online (Co Tuong Online)

Dự án môn **MAN104 — Quản lý dự án CNTT** (SpaceX Team).

## Công nghệ (theo ADR-001 & CT-18)
- **Frontend (`CoTuong.Web`)**: React + Vite, Axios, `@microsoft/signalr`
- **Backend (`CoTuong.Api`)**: ASP.NET Core Web API (.NET 8), JWT Bearer, SignalR (`GameHub`, `ChatHub`)
- **Engine (`CoTuong.Engine`)**: C# Class Library (luật cờ tướng, FEN, AI Minimax + Alpha-Beta) + xUnit (`CoTuong.Engine.Tests`)
- **Database (`CoTuong.Data`)**: Entity Framework Core (Code-First) + SQL Server
- **Video call**: WebRTC P2P cô lập theo từng phòng (`room-{roomId}`), hỗ trợ 1 người dùng đăng nhập 2 thiết bị trong cùng phòng (chi tiết: [docs/VIDEO_CALL_ROOM_SPEC.md](./docs/VIDEO_CALL_ROOM_SPEC.md))

## Tài liệu dự án
- **Confluence**: https://cotuong-spacex.atlassian.net/wiki/spaces/CT/overview
- **Jira Board**: https://cotuong-spacex.atlassian.net/jira/software/projects/CT/boards/4
- **Quy ước Git / Branch / Commit / PR**: xem [CONTRIBUTING.md](./CONTRIBUTING.md)
## Chạy Backend (CoTuong.Api)

Yêu cầu: .NET 8 SDK, Docker Desktop.

1. Khởi động SQL Server (cổng 14330, tránh trùng SQL Server cài trên máy):
   docker run -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=SimplePass1" -p 14330:1433 --name cotuong-mssql -d mcr.microsoft.com/mssql/server:2022-latest
   (lần sau: docker start cotuong-mssql)

2. Tạo file CoTuong.Api/appsettings.Development.Local.json (đã gitignore):
   {
     "ConnectionStrings": {
       "DefaultConnection": "Server=127.0.0.1,14330;Database=CoTuongDb;User Id=sa;Password=SimplePass1;TrustServerCertificate=True"
     }
   }

3. Chạy migration:
   dotnet ef database update --project CoTuong.Data --startup-project CoTuong.Api

4. Chạy app:
   dotnet run --project CoTuong.Api

5. Test:
   curl http://localhost:5227/api/health   →  Healthy