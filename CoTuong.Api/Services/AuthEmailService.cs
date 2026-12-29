using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CoTuong.Api.Services;

public class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromEmail { get; set; } = "";
    public string FromName { get; set; } = "Co Tuong Online";
}

public class EmailDeliveryException : Exception
{
    public EmailDeliveryException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public interface IAuthEmailSender
{
    Task SendRegistrationOtpAsync(string toEmail, string username, string otp, TimeSpan expiresIn, CancellationToken ct = default);
    Task SendPasswordResetOtpAsync(string toEmail, string username, string otp, TimeSpan expiresIn, CancellationToken ct = default);
    Task SendPasswordChangedNotificationAsync(string toEmail, string username, DateTimeOffset changedAt, CancellationToken ct = default);
}

public class SmtpAuthEmailSender : IAuthEmailSender
{
    private readonly SmtpOptions _options;
    private readonly ILogger<SmtpAuthEmailSender> _logger;

    public SmtpAuthEmailSender(IOptions<SmtpOptions> options, ILogger<SmtpAuthEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public Task SendRegistrationOtpAsync(string toEmail, string username, string otp, TimeSpan expiresIn, CancellationToken ct = default)
    {
        var subject = "[Cờ Tướng Online] Mã OTP kích hoạt tài khoản";
        var body =
            $"Xin chào {username},\n\n" +
            $"Mã OTP kích hoạt tài khoản của bạn là: {otp}\n" +
            $"Mã có hiệu lực trong {(int)Math.Ceiling(expiresIn.TotalMinutes)} phút và chỉ sử dụng một lần.\n" +
            "Nếu bạn không thực hiện đăng ký, vui lòng bỏ qua email này.";

        return SendAsync(toEmail, subject, body, ct);
    }

    public Task SendPasswordResetOtpAsync(string toEmail, string username, string otp, TimeSpan expiresIn, CancellationToken ct = default)
    {
        var subject = "[Cờ Tướng Online] Mã OTP đặt lại mật khẩu";
        var body =
            $"Xin chào {username},\n\n" +
            $"Mã OTP đặt lại mật khẩu của bạn là: {otp}\n" +
            $"Mã có hiệu lực trong {(int)Math.Ceiling(expiresIn.TotalMinutes)} phút và chỉ sử dụng một lần.\n" +
            "Nếu bạn không yêu cầu đặt lại mật khẩu, vui lòng bỏ qua email này.";

        return SendAsync(toEmail, subject, body, ct);
    }

    public Task SendPasswordChangedNotificationAsync(string toEmail, string username, DateTimeOffset changedAt, CancellationToken ct = default)
    {
        var subject = "[Cờ Tướng Online] Thông báo thay đổi mật khẩu";
        var body =
            $"Xin chào {username},\n\n" +
            $"Mật khẩu tài khoản của bạn vừa được thay đổi lúc {changedAt:yyyy-MM-dd HH:mm:ss} UTC.\n" +
            "Tất cả phiên đăng nhập trước đó đã bị đăng xuất để đảm bảo an toàn.\n" +
            "Nếu không phải bạn thực hiện, vui lòng đặt lại mật khẩu ngay lập tức.";

        return SendAsync(toEmail, subject, body, ct);
    }

    private async Task SendAsync(string toEmail, string subject, string body, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_options.Host) || string.IsNullOrWhiteSpace(_options.FromEmail))
        {
            _logger.LogError("Cấu hình SMTP chưa đầy đủ (thiếu Host hoặc FromEmail).");
            throw new EmailDeliveryException("Hệ thống gửi email chưa được cấu hình. Vui lòng liên hệ quản trị viên.");
        }

        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(_options.FromEmail, _options.FromName),
                Subject = subject,
                Body = body,
                IsBodyHtml = false
            };
            message.To.Add(new MailAddress(toEmail));

            using var client = new SmtpClient(_options.Host, _options.Port)
            {
                EnableSsl = _options.EnableSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                UseDefaultCredentials = false
            };

            if (!string.IsNullOrWhiteSpace(_options.Username))
            {
                client.Credentials = new NetworkCredential(_options.Username, _options.Password);
            }

            await client.SendMailAsync(message, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Không ghi OTP hay thông tin nhạy cảm vào log
            _logger.LogError(ex, "Gửi email thất bại qua SMTP host {Host}:{Port}.", _options.Host, _options.Port);
            throw new EmailDeliveryException("Không thể gửi email xác thực vào lúc này. Vui lòng thử lại sau.", ex);
        }
    }
}
