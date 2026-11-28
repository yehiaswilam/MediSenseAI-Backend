using System.Net;
using System.Net.Mail;
using System.Text;
using MediSenseAPIa.Options;
using Microsoft.Extensions.Options;

namespace MediSenseAPIa.Services
{
    public interface IEmailSender
    {
        Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken);
    }

    // بيبعت الإيميل فعلاً عن طريق SMTP (زي Gmail)
    public class SmtpEmailSender : IEmailSender
    {
        private readonly SmtpOptions _options;

        public SmtpEmailSender(IOptions<SmtpOptions> options)
        {
            _options = options.Value;
        }

        public async Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken)
        {
            using var client = new SmtpClient(_options.Host, _options.Port)
            {
                EnableSsl = _options.EnableSsl,
                Credentials = new NetworkCredential(_options.Username, _options.Password),
            };

            using var message = new MailMessage(
                new MailAddress(_options.FromEmail, _options.FromName),
                new MailAddress(toEmail))
            {
                Subject = subject,
                Body = body,
                SubjectEncoding = Encoding.UTF8,
                BodyEncoding = Encoding.UTF8,
            };

            await client.SendMailAsync(message, cancellationToken);
        }
    }

    // لما SMTP مش متظبط (وإنت بتطوّر): الإيميل بيتكتب في الـ console بدل ما يتبعت،
    // فتقدر تشوف كود الـ OTP في شبّاك التشغيل وتجرّب بيه
    public class ConsoleEmailSender : IEmailSender
    {
        private readonly ILogger<ConsoleEmailSender> _logger;

        public ConsoleEmailSender(ILogger<ConsoleEmailSender> logger)
        {
            _logger = logger;
        }

        public Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken)
        {
            _logger.LogWarning("SMTP is not configured, so the email was not sent. To: {To} | Subject: {Subject}\n{Body}",
                toEmail, subject, body);
            return Task.CompletedTask;
        }
    }
}
