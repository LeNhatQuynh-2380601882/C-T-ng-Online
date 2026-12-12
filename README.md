# Hệ Thống Cờ Tướng Online (Co Tuong Online)

Dự án môn **MAN104 — Quản lý dự án CNTT** (SpaceX Team).

## Công nghệ (theo ADR-001 & CT-18)
- **Frontend (`CoTuong.Web`)**: React + Vite, Axios, `@microsoft/signalr`
- **Backend (`CoTuong.Api`)**: ASP.NET Core Web API (.NET 8), JWT Bearer, SignalR (`GameHub`, `ChatHub`)
- **Engine (`CoTuong.Engine`)**: C# Class Library (luật cờ tướng, FEN, AI Minimax + Alpha-Beta) + xUnit (`CoTuong.Engine.Tests`)
- **Database (`CoTuong.Data`)**: Entity Framework Core (Code-First) + SQL Server
- **Video call**: WebRTC P2P (signaling qua `ChatHub`, STUN công cộng)

## Tài liệu dự án
- **Confluence**: https://cotuong-spacex.atlassian.net/wiki/spaces/CT/overview
- **Jira Board**: https://cotuong-spacex.atlassian.net/jira/software/projects/CT/boards/4
- **Quy ước Git / Branch / Commit / PR**: xem [CONTRIBUTING.md](./CONTRIBUTING.md)
