using System;

namespace CoTuong.Data;

public class User
{
    public long Id { get; set; }
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public DateOnly? BirthDate { get; set; }
    public string? Gender { get; set; }
    public string? AvatarUrl { get; set; }
    public bool IsVerified { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class Room
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsPrivate { get; set; }
    public string? PasswordHash { get; set; }
    public int? TimeControlMinutes { get; set; }
    public string ColorMode { get; set; } = "RANDOM";
    public bool AllowChat { get; set; } = true;
    public bool AllowVideoChat { get; set; } = false;
    public bool HostReady { get; set; }
    public bool GuestReady { get; set; }
    public DateTimeOffset LastActivityAt { get; set; }
    public long HostId { get; set; }
    public long? GuestId { get; set; }
    public string Status { get; set; } = "WAITING";
    public DateTimeOffset CreatedAt { get; set; }
    public User? Host { get; set; }
    public User? Guest { get; set; }
}

public class RoomInvite
{
    public long Id { get; set; }
    public long RoomId { get; set; }
    public long InviteeId { get; set; }
    public string Status { get; set; } = "PENDING";
    public DateTimeOffset CreatedAt { get; set; }
    public Room? Room { get; set; }
    public User? Invitee { get; set; }
}

/// <summary>Ván đã lưu hoặc ván đã kết thúc của một người chơi (SPAC-44).</summary>
public class SavedGame
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string Name { get; set; } = "";

    /// <summary>Thế cờ hiện tại.</summary>
    public string Fen { get; set; } = "";

    /// <summary>Thế cờ trước nước đi đầu tiên trong danh sách, dùng để replay.</summary>
    public string? InitialFen { get; set; }

    public string? MovesJson { get; set; }
    public int? RedTimeRemainingMs { get; set; }
    public int? BlackTimeRemainingMs { get; set; }

    /// <summary>SAVED hoặc COMPLETED.</summary>
    public string Status { get; set; } = "SAVED";

    /// <summary>WIN, LOSS, DRAW theo góc nhìn của UserId; null khi ván chưa kết thúc.</summary>
    public string? Result { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
