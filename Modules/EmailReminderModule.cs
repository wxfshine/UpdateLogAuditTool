using System.Collections.Concurrent;
using System.Net;
using System.Net.Mail;
using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Modules;

public sealed class EmailReminderModule : IEmailReminderModule
{
    private readonly IConfigHelper _configHelper;
    private readonly ILogHelper _logHelper;
    private readonly IExceptionHelper _exceptionHelper;
    private readonly ConcurrentDictionary<Guid, (EmailMessageModel Message, EmailSendResult Result)> _sendHistory = new();

    public EmailReminderModule(IConfigHelper configHelper, ILogHelper logHelper, IExceptionHelper exceptionHelper)
    {
        _configHelper = configHelper;
        _logHelper = logHelper;
        _exceptionHelper = exceptionHelper;
    }

    public async Task<EmailSendResult> SendEmailAsync(EmailMessageModel message, CancellationToken cancellationToken = default)
    {
        var result = new EmailSendResult();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var config = _configHelper.GetConfig().EmailConfig;
            ValidateEmailConfiguration(config, message);

            using var mailMessage = new MailMessage
            {
                Subject = message.Subject,
                Body = message.Body,
                IsBodyHtml = message.IsBodyHtml,
                From = new MailAddress(string.IsNullOrWhiteSpace(config.FromAddress) ? config.UserName : config.FromAddress)
            };

            foreach (var recipient in message.Recipients.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                mailMessage.To.Add(recipient);
            }

            using var smtpClient = new SmtpClient(config.SmtpServer, config.SmtpPort)
            {
                EnableSsl = config.EnableSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                UseDefaultCredentials = config.UseDefaultCredentials
            };

            if (!config.UseDefaultCredentials)
            {
                smtpClient.Credentials = new NetworkCredential(config.UserName, config.Password);
            }

            await smtpClient.SendMailAsync(mailMessage, cancellationToken);
            result.IsSuccess = true;
            result.AttemptCount = 1;
            result.StatusMessage = "发送成功。";
            result.LastAttemptAt = DateTime.Now;
            _logHelper.LogInformation($"邮件发送成功：Category={message.Category}; MessageId={result.MessageId}", nameof(EmailReminderModule));
        }
        catch (Exception exception)
        {
            _exceptionHelper.Handle(exception, $"发送邮件[{message.Category}]");
            result.IsSuccess = false;
            result.AttemptCount = 1;
            result.StatusMessage = exception.Message;
            result.LastAttemptAt = DateTime.Now;
        }

        _sendHistory[result.MessageId] = (message, result);
        return result;
    }

    public EmailSendResult? CheckEmailStatus(Guid messageId)
    {
        return _sendHistory.TryGetValue(messageId, out var record) ? record.Result : null;
    }

    public async Task<EmailSendResult> RetrySendEmailAsync(Guid messageId, CancellationToken cancellationToken = default)
    {
        if (!_sendHistory.TryGetValue(messageId, out var record))
        {
            return new EmailSendResult
            {
                MessageId = messageId,
                IsSuccess = false,
                StatusMessage = "未找到待重试邮件。",
                LastAttemptAt = DateTime.Now
            };
        }

        var emailConfig = _configHelper.GetConfig().EmailConfig;
        var result = record.Result;
        while (!result.IsSuccess && result.AttemptCount < Math.Max(1, emailConfig.MaxRetryCount))
        {
            await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, emailConfig.RetryIntervalMinutes)), cancellationToken);
            result = await SendEmailAsync(record.Message, cancellationToken);
            result.AttemptCount = record.Result.AttemptCount + 1;
            _sendHistory[messageId] = (record.Message, result);
        }

        return result;
    }

    private static void ValidateEmailConfiguration(EmailOptions config, EmailMessageModel message)
    {
        if (message.Recipients.Count == 0)
        {
            throw new InvalidOperationException("邮件接收人不能为空。");
        }

        if (string.IsNullOrWhiteSpace(config.SmtpServer))
        {
            throw new InvalidOperationException("SMTP 服务器未配置。");
        }

        if (!config.UseDefaultCredentials && (string.IsNullOrWhiteSpace(config.UserName) || string.IsNullOrWhiteSpace(config.Password)))
        {
            throw new InvalidOperationException("SMTP 账号或密码未配置。");
        }
    }
}
