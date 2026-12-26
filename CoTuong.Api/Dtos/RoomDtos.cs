namespace CoTuong.Api.Dtos;

public class CreateRoomRequest
{
    public long HostUserId { get; set; }
    public string Name { get; set; } = "";
    public bool IsPrivate { get; set; }
    public string? Password { get; set; }
    public int? TimeControlMinutes { get; set; }
    public string ColorMode { get; set; } = "RANDOM";
    public bool AllowChat { get; set; } = true;
    public bool AllowVideoChat { get; set; } = false;
}

public class JoinRoomRequest
{
    public long GuestUserId { get; set; }
    public string? Password { get; set; }
}

public class RoomResponse
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsPrivate { get; set; }
    public int? TimeControlMinutes { get; set; }
    public string ColorMode { get; set; } = "";
    public bool AllowChat { get; set; }
    public bool AllowVideoChat { get; set; }
    public string? HostUsername { get; set; }
    public string? GuestUsername { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}