using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Abstractions;

public interface IEmailReminderModule
{
    Task<EmailSendResult> SendEmailAsync(EmailMessageModel message, CancellationToken cancellationToken = default);

    EmailSendResult? CheckEmailStatus(Guid messageId);

    Task<EmailSendResult> RetrySendEmailAsync(Guid messageId, CancellationToken cancellationToken = default);
}
