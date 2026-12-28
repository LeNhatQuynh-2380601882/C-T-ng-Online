using CoTuong.Api.Dtos;
using CoTuong.Engine;

namespace CoTuong.Api.Services;

/// <summary>Người chơi đã được xác nhận là thành viên của phòng.</summary>
public record GamePlayer(string RoomCode, long UserId, PieceColor Color);

/// <summary>Nghiệp vụ ván cờ theo phòng (SPAC-25). Hub và Controller chỉ gọi lớp này, không tự xử lý luật.</summary>
public class GameService
{
    private readonly IGameRoomReader _rooms;
    private readonly IGameSessionStore _sessions;

    public GameService(IGameRoomReader rooms, IGameSessionStore sessions)
    {
        _rooms = rooms;
        _sessions = sessions;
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

        // Dùng mã phòng lấy từ CSDL: SQL Server không phân biệt hoa thường, còn khóa ván và group thì có
        var session = _sessions.GetOrCreate(room.Code, () => CreateSession(room, guestId));
        var color = session.ColorOf(userId)
            ?? throw new GameException("Bạn không phải thành viên của phòng này");
        return new GamePlayer(room.Code, userId, color);
    }

    public GameStateResponse Play(GamePlayer player, MoveRequest? req)
        => FindSession(player).Play(player.Color, req ?? throw new GameException("Thiếu thông tin nước đi"));

    public GameStateResponse GetState(GamePlayer player)
        => FindSession(player).GetState();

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
        var board = _sessions.Find(room.Code)?.GetBoard() ?? InitialBoard();
        board.RoomCode = room.Code;
        board.RoomStatus = room.Status;
        return board;
    }

    // Dùng một ván tạm không lưu lại, để thế ban đầu ở đây luôn giống thế khi vào ván thật
    private static BoardResponse InitialBoard()
    {
        var board = new GameSession("", 0, 0).GetBoard();
        board.RoomCode = null;
        return board;
    }

    private GameSession FindSession(GamePlayer player)
        => _sessions.Find(player.RoomCode)
            ?? throw new GameException("Không tìm thấy ván đấu, hãy vào lại phòng");

    // ColorMode là màu quân của chủ phòng; RANDOM thì bốc thăm một lần khi tạo ván
    private static GameSession CreateSession(GameRoom room, long guestId)
    {
        bool hostIsRed = room.ColorMode switch
        {
            "RED" => true,
            "BLACK" => false,
            _ => Random.Shared.Next(2) == 0
        };
        return hostIsRed
            ? new GameSession(room.Code, room.HostId, guestId)
            : new GameSession(room.Code, guestId, room.HostId);
    }
}
