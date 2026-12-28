using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using Microsoft.AspNetCore.SignalR;

namespace CoTuong.Api.Hubs;

/// <summary>
/// Hub lan truyền nước đi theo phòng (SPAC-25), địa chỉ /hubs/game.
/// Client: gọi JoinGame khi vào ván VÀ mỗi lần kết nối lại (SignalR cấp ConnectionId mới nên phải vào lại group),
/// vẽ bàn cờ theo kết quả trả về, rồi nghe sự kiện "MoveMade" để cập nhật sau mỗi lượt.
/// Một người mở nhiều thiết bị thì mỗi thiết bị tự gọi JoinGame và đều nhận đủ nước đi.
/// </summary>
public class GameHub : Hub
{
    public const string MoveMadeEvent = "MoveMade";
    private const string PlayerKey = "game-player";

    private readonly GameService _games;

    public GameHub(GameService games) => _games = games;

    // TODO: khi API phát JWT thì lấy userId từ token thay vì nhận từ client
    public async Task<JoinGameResponse> JoinGame(string roomCode, long userId)
    {
        try
        {
            var player = await _games.JoinAsync(roomCode, userId);

            // Mỗi kết nối chỉ ở một phòng, vào phòng khác thì rời phòng cũ
            if (CurrentPlayer is GamePlayer old && old.RoomCode != player.RoomCode)
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(old.RoomCode));

            // Vào group trước rồi mới đọc trạng thái, để không lọt nước đi xảy ra ở giữa
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(player.RoomCode));
            Context.Items[PlayerKey] = player;

            return new JoinGameResponse
            {
                Color = GameSession.ColorCode(player.Color),
                State = _games.GetState(player)
            };
        }
        catch (GameException ex)
        {
            throw new HubException(ex.Message);
        }
    }

    /// <summary>Đi một nước. Hợp lệ thì cả phòng nhận "MoveMade"; sai thì chỉ người gọi nhận lỗi.</summary>
    public async Task MakeMove(MoveRequest req)
    {
        GameStateResponse state;
        var player = RequirePlayer();
        try
        {
            state = _games.Play(player, req);
        }
        catch (GameException ex)
        {
            throw new HubException(ex.Message);
        }
        await Clients.Group(GroupName(player.RoomCode)).SendAsync(MoveMadeEvent, state);
    }

    /// <summary>Lấy lại trạng thái hiện tại, dùng khi client thấy MoveNumber bị nhảy cóc.</summary>
    public GameStateResponse GetState()
    {
        var player = RequirePlayer();
        try
        {
            return _games.GetState(player);
        }
        catch (GameException ex)
        {
            throw new HubException(ex.Message);
        }
    }

    public async Task LeaveGame()
    {
        if (CurrentPlayer is not GamePlayer player) return;
        Context.Items.Remove(PlayerKey);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(player.RoomCode));
    }

    // Phòng và phe lấy từ lúc JoinGame, không nhận lại từ client nên không đi hộ phòng khác hoặc phe kia được
    private GamePlayer? CurrentPlayer
        => Context.Items.TryGetValue(PlayerKey, out var value) ? value as GamePlayer : null;

    private GamePlayer RequirePlayer()
        => CurrentPlayer ?? throw new HubException("Bạn chưa vào ván đấu");

    public static string GroupName(string roomCode) => $"room-{roomCode}";
}
