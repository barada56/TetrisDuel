using System.Net;
using System.Net.Mail;
using System.Text;

namespace Tetris.LogWatcher;

public interface IMailSender
{
    Task SendAsync(AlertMail mail);
}

/// <summary>
/// Отправка через SMTP стандартным SmtpClient. Для учебного проекта достаточно;
/// в серьёзной системе обычно берут MailKit (поддерживает современные способы защиты соединения).
/// </summary>
public sealed class SmtpMailSender : IMailSender
{
    private readonly SmtpOptions _options;

    public SmtpMailSender(SmtpOptions options) => _options = options;

    public async Task SendAsync(AlertMail mail)
    {
        using var client = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = _options.EnableSsl,
            Timeout = 15_000,
        };

        if (!string.IsNullOrEmpty(_options.User))
            client.Credentials = new NetworkCredential(_options.User, _options.Password);

        using var message = new MailMessage
        {
            From = new MailAddress(_options.From),
            Subject = mail.Subject,
            Body = mail.Body,
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
        };
        foreach (string to in _options.To) message.To.Add(to);

        await client.SendMailAsync(message);
    }
}
