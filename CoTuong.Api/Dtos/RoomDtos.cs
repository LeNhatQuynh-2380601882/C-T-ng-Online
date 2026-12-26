namespace CoTuong.Api.Dtos;

public class CreateRoomRequest
{
    public long HostUserId { get; set; }
}

public class JoinRoomRequest
{
    public long GuestUserId { get; set; }
}

public class RoomResponse
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string? HostUsername { get; set; }
    public string? GuestUsername { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}