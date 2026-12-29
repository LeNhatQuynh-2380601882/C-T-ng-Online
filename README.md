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

## SignalR: nước đi theo phòng (GameHub, SPAC-25)

Địa chỉ: `/hubs/game`. Phòng phải ở trạng thái `PLAYING` (đã gọi `POST /api/rooms/{code}/start`).

| Client gọi | Tham số | Kết quả |
|---|---|---|
| `JoinGame` | `roomCode`, `userId` | `{ color, state }` |
| `MakeMove` | `{ fromRow, fromCol, toRow, toCol }` | cả phòng nhận sự kiện `MoveMade` kèm `state` |
| `GetState` | | `state` hiện tại |
| `LeaveGame` | | ngừng nhận nước đi của phòng |

- `state` gồm `roomCode`, `board[row][col]`, `turn`, `moveNumber`, `isCheck`, `lastMove`. Row 0..9 (Đỏ ở row 0), col 0..8; chữ hoa là Đỏ, chữ thường là Đen, `.` là ô trống.
- Kết nối lại: SignalR cấp `connectionId` mới nên client phải gọi lại `JoinGame` trong `onreconnected`, rồi vẽ bàn cờ theo `state` trả về.
- Bỏ qua gói `MoveMade` có `moveNumber` nhỏ hơn hoặc bằng số đang có.
- Yêu cầu sai (chưa đến lượt, sai luật, không phải thành viên) trả lỗi cho riêng người gọi, bàn cờ giữ nguyên.
- Quân chưa có luật trong Engine (hiện là Sĩ và Tốt) thì chưa đi được, client nhận lỗi "Chưa hỗ trợ luật đi của quân ...".

### Server giữ ván ở đâu (SPAC-22)

- Bàn cờ của mỗi phòng nằm trong RAM (`IRoomBoardCache`), sau mỗi nước đi được sao lưu ra `App_Data/room-boards/{mã phòng}.json`. Khởi động lại server thì người chơi gọi lại `JoinGame` là chơi tiếp ván cũ.
- Hai giờ không ai đi hoặc đọc bàn cờ thì ván bị bỏ; vào lại sẽ là ván mới từ thế ban đầu.
- Cùng phòng, cùng hai người chơi thì `JoinGame` trả lại ván đang có. Khi làm chức năng chơi ván thứ hai, phải gọi `IRoomBoardCache.Remove(mã phòng)` ngay trước khi chuyển phòng sang `PLAYING`.

## API bàn cờ theo phòng (SPAC-20)

`GET /api/board?roomCode={mã phòng}`

| Trường hợp | Kết quả |
|---|---|
| Không gửi `roomCode` (hoặc để trống) | 200, bàn cờ ban đầu đủ 32 quân, `roomCode` và `roomStatus` là `null` |
| Phòng đang có ván | 200, bàn cờ hiện tại của phòng |
| Phòng chưa có ván (đang chờ, hoặc chưa ai vào ván) | 200, bàn cờ ban đầu |
| Phòng không tồn tại | 404 `{ error }` |
| Phòng đã đóng | 409 `{ error }` |

- Kết quả gồm `roomCode`, `roomStatus`, `board[row][col]`, `pieces`, `turn`, `moveNumber`, `isCheck`, `lastMove`; `board` và tọa độ theo quy ước của GameHub ở trên.
- `pieces` là danh sách quân đang có trên bàn: `{ row, col, color, letter, name, symbol }`, ví dụ `{ 0, 4, "RED", "K", "Tướng", "帥" }`.
- Muốn nhận nước đi ngay khi có thì dùng GameHub; API này để tải bàn cờ một lần.
