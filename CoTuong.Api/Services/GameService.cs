using CoTuong.Api.Dtos;
using CoTuong.Engine;

namespace CoTuong.Api.Services;

/// <summary>
/// Người chơi đã được xác nhận là thành viên của phòng. Không kèm phe: phe luôn hỏi lại ván đang giữ,
/// vì phòng có thể đã sang ván mới và đổi màu trong khi kết nối cũ vẫn còn.
/// </summary>
public record GamePlayer(string RoomCode, long UserId);

/// <summary>
/// Nghiệp vụ ván cờ theo phòng (SPAC-25). Hub và Controller chỉ gọi lớp này, không tự xử lý luật.
/// Bàn cờ nằm trong bộ nhớ đệm SPAC-22 (có hết hạn và sao lưu), luật đi lấy từ MoveRules của Engine.
/// </summary>
public class GameService
{
    private readonly IGameRoomReader _rooms;
    private readonly IRoomBoardCache _boards;

    public GameService(IGameRoomReader rooms, IRoomBoardCache boards)
    {
        _rooms = rooms;
        _boards = boards;
    }

    /// <summary>
    /// Vào ván hoặc vào lại sau khi mất kết nối. Chỉ chủ phòng và khách của phòng đang đấu mới vào được.
    /// </summary>
    public async Task<GamePlayer> JoinAsync(string roomCode, long userId)
    {
        var room = string.IsNullOrWhiteSpace(roomCode) ? null : await _rooms.FindAsync(roomCode.Trim());
        if (room is null)
            throw new GameException("Phòng không tồn tại");
        if (userId != room.HostId && userId != room.GuestId)
            throw new GameException("Bạn không phải thành viên của phòng này");
        if (room.Status != "PLAYING" || room.GuestId is not long guestId)
            throw new GameException("Ván đấu chưa bắt đầu");

        // Cùng phòng, cùng hai người thì bộ nhớ đệm trả lại bàn cờ đang có. Vì vậy khi phòng được chơi ván thứ hai,
        // nơi chuyển phòng sang PLAYING phải gọi IRoomBoardCache.Remove(mã phòng) trước, nếu không sẽ gặp lại bàn cờ cũ.
        // Dùng mã phòng lấy từ CSDL: SQL Server không phân biệt hoa thường, còn group của SignalR thì có
        _boards.GetOrCreateForPlayers(room.Code, room.HostId, guestId, () => CreateSession(room, guestId));
        return new GamePlayer(room.Code, userId);
    }

    /// <summary>Phe và bàn cờ của người chơi, lấy từ cùng một ván.</summary>
    public JoinGameResponse GetSeat(GamePlayer player)
    {
        var (session, color) = FindSeat(player);
        return new JoinGameResponse
        {
            Color = GameStateMapper.ColorCode(color),
            State = GameStateMapper.ToGameState(session.GetState())
        };
    }

    public GameStateResponse Play(GamePlayer player, MoveRequest? req)
    {
        if (req is null)
            throw new GameException("Thiếu thông tin nước đi");

        var (session, color) = FindSeat(player);
        try
        {
            return GameStateMapper.ToGameState(
                session.ApplyMove(color, req.FromRow, req.FromCol, req.ToRow, req.ToCol, CheckRules));
        }
        catch (InvalidOperationException ex)
        {
            // RoomBoardSession báo nước đi sai bằng InvalidOperationException, kèm lý do bằng tiếng Việt
            throw new GameException(ex.Message);
        }
    }

    public GameStateResponse GetState(GamePlayer player)
        => GameStateMapper.ToGameState(FindSeat(player).Session.GetState());

    /// <summary>
    /// Bàn cờ theo mã phòng (SPAC-20). Không có mã phòng thì trả bàn cờ ban đầu; không có phòng đó thì trả null.
    /// Chỉ đọc, không tạo ván: ván được tạo khi người chơi vào qua GameHub.
    /// </summary>
    public async Task<BoardResponse?> GetBoardAsync(string? roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            return InitialBoard();

        var room = await _rooms.FindAsync(roomCode.Trim());
        if (room is null)
            return null;
        if (room.Status == "CLOSED")
            throw new GameException("Phòng đã đóng");

        // Chưa có ván (chưa bắt đầu, hoặc chưa ai vào ván) thì bàn cờ của phòng vẫn là thế ban đầu
        var board = _boards.Find(room.Code) is RoomBoardSession session
            ? GameStateMapper.ToBoard(session.GetState())
            : InitialBoard();
        board.RoomCode = room.Code;
        board.RoomStatus = room.Status;
        return board;
    }

    // Dùng một ván tạm không đưa vào bộ nhớ đệm, để thế ban đầu ở đây luôn giống thế khi vào ván thật
    private static BoardResponse InitialBoard()
    {
        var board = GameStateMapper.ToBoard(new RoomBoardSession("INITIAL", 1, 2).GetState());
        board.RoomCode = null;
        return board;
    }

    private (RoomBoardSession Session, PieceColor Color) FindSeat(GamePlayer player)
    {
        var session = _boards.Find(player.RoomCode)
            ?? throw new GameException("Không tìm thấy ván đấu, hãy vào lại phòng");
        var color = session.ColorOf(player.UserId)
            ?? throw new GameException("Bạn không phải thành viên của phòng này");
        return (session, color);
    }

    // Báo riêng quân chưa có luật, để người chơi không tưởng mình đi sai
    private static bool CheckRules(Board board, int fromRow, int fromCol, int toRow, int toCol)
    {
        if (board.GetPiece(fromRow, fromCol) is Piece piece && !MoveRules.HasRulesFor(piece.Type))
            throw new GameException($"Chưa hỗ trợ luật đi của quân {PieceNotation.Name(piece.Type)}");
        return MoveRules.IsValidMove(board, fromRow, fromCol, toRow, toCol);
    }

    // ColorMode là màu quân của chủ phòng; RANDOM thì bốc thăm một lần khi tạo ván
    private static RoomBoardSession CreateSession(GameRoom room, long guestId)
    {
        bool hostIsRed = room.ColorMode switch
        {
            "RED" => true,
            "BLACK" => false,
            _ => Random.Shared.Next(2) == 0
        };
        return hostIsRed
            ? new RoomBoardSession(room.Code, room.HostId, guestId)
            : new RoomBoardSession(room.Code, guestId, room.HostId);
    }
}
