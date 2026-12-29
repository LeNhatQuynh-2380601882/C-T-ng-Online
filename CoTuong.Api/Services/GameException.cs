namespace CoTuong.Api.Services;

/// <summary>Yêu cầu bị từ chối vì sai nghiệp vụ; nội dung được phép gửi về client.</summary>
public class GameException : Exception
{
    public GameException(string message) : base(message) { }
}
