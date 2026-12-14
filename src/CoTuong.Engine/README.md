# CoTuong.Engine (MAN104 – SpaceX Team, Gói 1B)

Thư viện luật Cờ tướng C# .NET 8 **độc lập** (không tham chiếu Web hay CSDL) theo CT-18 Mục 4 và Mục 5,
kèm AI Minimax + Alpha-Beta 3 cấp độ và bộ unit test xUnit.

Người phụ trách: Phạm Mạnh Trí Huy (2280601221).

## Chạy nhanh

Từ thư mục gốc của repo (cần .NET 8 SDK):

```bash
dotnet test CoTuong.Engine.sln
```

## Cấu trúc

```
CoTuong.Engine.sln
src/CoTuong.Engine/
  Board/      Square, Side, PieceType, Piece, Move, GameStatus, BotLevel (Types.cs), MoveCheck, Board
  Notation/   FenParser (FromFen / ToFen / TryFromFen, validate FEN lỗi)
  Rules/      IRuleEngine, RuleEngine (7 quân, tự chiếu, lộ mặt Tướng, chiếu / chiếu bí / hết nước)
  Ai/         IBot, AlphaBetaBot, BotSettings, SearchResult, Evaluation (giá trị quân theo AC CT-56: Xe 900, Pháo 450, Mã 400, Tượng 200, Sĩ 200, Tốt 100 / qua sông 200 + Piece-Square Tables)
tests/CoTuong.Engine.Tests/
  FenParserTests, PieceMoveTests, RuleEngineTests, AlphaBetaBotTests
```

## Giao diện công khai (khớp CT-18 Mục 5)

```csharp
public readonly record struct Square(int X, int Y);   // X cột 0..8, Y hàng 0..9, hàng 0 phía Đỏ
public enum Side { Red, Black }
public enum PieceType { General, Advisor, Elephant, Horse, Chariot, Cannon, Soldier }
public record Piece(PieceType Type, Side Side);
public record Move(Square From, Square To);

public interface IRuleEngine
{
    Board FromFen(string fen);
    string ToFen(Board board);
    IReadOnlyList<Square> GetLegalMoves(Board board, Square from);
    MoveCheck Validate(Board board, Move move);   // Ok, Reason
    Board Apply(Board board, Move move);
    GameStatus GetStatus(Board board);            // Ongoing, Check, Checkmate, NoLegalMoves
}

public interface IBot
{
    Move FindBestMove(Board board, BotLevel level, CancellationToken ct);
}
```

Phần bổ sung (không đổi tên nào của Mục 5):

- `MoveCheck(bool Ok, MoveRejectReason Reason)`; `Reason` là `None`, `OutOfBoard`, `NoPieceAtSource`,
  `NotYourTurn`, `IllegalPieceMove`, `LeavesGeneralInCheck`, `GeneralsFacing` (dùng cho event `MoveRejected`).
- `BotLevel { Easy, Medium, Hard }` – Mục 5 dùng nhưng chưa khai báo.
- `Apply` ném `InvalidMoveException` (kèm `Check.Reason`) khi nước sai; bàn cũ không bị đổi.
- `RuleEngine.GetAllLegalMoves`, `RuleEngine.IsInCheck`, `Board.Initial()`, `Board.WithPiece(...)`.
- `AlphaBetaBot.Search(...)` trả `SearchResult` (nước, điểm, độ sâu đạt, số nút, thời gian, có hết giờ không) để log `ILogger`.

## Quy ước luật

- FEN: hàng đầu chuỗi là hàng 9 (Đen), chữ hoa là Đỏ; `K A B N R C P` (chấp nhận thêm `E` = Tượng, `H` = Mã). Lượt `w` = Đỏ, `b` = Đen.
- Hết nước đi hợp lệ mà không bị chiếu trả về `GameStatus.NoLegalMoves`; theo luật Cờ tướng bên đó thua
  (map sang reason `Stalemate` của hub; Quỳnh xác nhận trên CT-18 ngày 12/12/2026).
- Lặp nước, chiếu dai: ngoài phạm vi (CT-18 Mục 5).

## AI

| Cấp độ | Độ sâu | Thời gian tối đa | Ghi chú |
| --- | --- | --- | --- |
| Easy | 2 | 0,5 s | chọn ngẫu nhiên trong các nước kém nước tốt nhất ≤ 50 điểm |
| Medium | 3 | 1,5 s | |
| Hard | 4, tăng dần nếu còn thời gian (tối đa 8) | 3 s | iterative deepening |

Negamax + Alpha-Beta, sắp xếp nước (ăn quân MVV-LVA, nước chiếu, nước tốt của tầng trước), tìm kiếm tĩnh cho chuỗi ăn quân.
Hết giờ hoặc `CancellationToken` bị huỷ thì trả về nước tốt nhất của độ sâu đã xong; không còn nước hợp lệ thì ném `InvalidOperationException`.
`AlphaBetaBot` không giữ trạng thái giữa các lần gọi nên `BotService` có thể dùng chung một instance trong `Task.Run`.

## Kiểm chứng

- Perft từ thế ban đầu khớp giá trị chuẩn: 44 / 1.920 / 79.666 (độ sâu 1 / 2 / 3).
- Chạy thử: Hard ở thế ban đầu đạt độ sâu 5 trong khoảng 2,6 s.
