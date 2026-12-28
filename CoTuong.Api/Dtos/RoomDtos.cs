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

public class ReadyRequest
{
    public long UserId { get; set; }
    public bool Ready { get; set; }
}

public class StartRequest
{
    public long HostUserId { get; set; }
}

public class LeaveRequest
{
    public long UserId { get; set; }
}

public class CloseRequest
{
    public long HostUserId { get; set; }
}

public class KickGuestRequest
{
    public long HostUserId { get; set; }
}

public class UpdateRoomRequest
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
    public bool HostReady { get; set; }
    public bool GuestReady { get; set; }
    public long HostId { get; set; }
    public long? GuestId { get; set; }
    public string? HostUsername { get; set; }
    public string? GuestUsername { get; set; }
    public string Status { get; set; } = "";
    public string ShareLink { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public class InviteRequest
{
    public long HostUserId { get; set; }
    public long InviteeUserId { get; set; }
    public string? InviteeUsername { get; set; }
}

public class PlayerSummaryDto
{
    public long Id { get; set; }
    public string Username { get; set; } = "";
    public bool IsOnline { get; set; }
    public bool IsInActiveRoom { get; set; }
}

public class InviteActionRequest
{
    public long UserId { get; set; }
}

public class InviteResponse
{
    public long Id { get; set; }
    public long RoomId { get; set; }
    public string RoomCode { get; set; } = "";
    public string RoomName { get; set; } = "";
    public long InviteeId { get; set; }
    public string? InviteeUsername { get; set; }
    public long HostId { get; set; }
    public string? HostUsername { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

public class RoomShareResponse
{
    public long RoomId { get; set; }
    public string RoomCode { get; set; } = "";
    public string RoomName { get; set; } = "";
    public bool IsPrivate { get; set; }
    public string ShareLink { get; set; } = "";
}