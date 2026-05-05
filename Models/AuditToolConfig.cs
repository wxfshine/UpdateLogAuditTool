using System.Net;

namespace UpdateLogAuditTool.Models;

public sealed class AuditToolConfig
{
    public List<SharePointLocationConfig> SharePointLocations { get; set; } = [];

    public WindowsCredentialOptions WindowsCredential { get; set; } = new();

    public LoggingOptions Logging { get; set; } = new();

    public EncryptionOptions Encryption { get; set; } = new();

    public HeartbeatOptions HeartbeatConfig { get; set; } = new();

    public UpdateCycleOptions UpdateCycleConfig { get; set; } = new();

    public EmailOptions EmailConfig { get; set; } = new();

    public LogFieldOptions LogFieldConfig { get; set; } = new();

    public AuditOptions AuditOptions { get; set; } = new();

    public ApplicationOptions ApplicationOptions { get; set; } = new();
}

public sealed class SharePointLocationConfig
{
    public string OwnerName { get; set; } = string.Empty;

    public string SiteUrl { get; set; } = string.Empty;

    public string LogFolderPath { get; set; } = string.Empty;
}

public sealed class WindowsCredentialOptions
{
    public bool UseWindowsCredential { get; set; } = true;

    public string WindowsCredentialName { get; set; } = string.Empty;
}

public sealed class LoggingOptions
{
    public string BasePath { get; set; } = @"C:\UpdateLogAudit\Logs";

    public string TempPath { get; set; } = @"C:\UpdateLogAudit\Temp";

    public int RetentionDays { get; set; } = 365;
}

public sealed class EncryptionOptions
{
    public string Key { get; set; } = string.Empty;

    public string IV { get; set; } = string.Empty;
}

public sealed class HeartbeatOptions
{
    public int PollingInterval { get; set; } = 60;

    public int RetryCount { get; set; } = 2;

    public int RetryInterval { get; set; } = 5;
}

public sealed class UpdateCycleOptions
{
    public int StartDay { get; set; } = 25;

    public int EndDay { get; set; } = 5;

    public string LinkNames { get; set; } = string.Empty;

    public IReadOnlyList<string> GetLinkNameList()
    {
        return LinkNames.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}

public sealed class EmailOptions
{
    public string SmtpServer { get; set; } = string.Empty;

    public int SmtpPort { get; set; } = 465;

    public string UserName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string FromAddress { get; set; } = string.Empty;

    public string HeartbeatRecipients { get; set; } = string.Empty;

    public string MissingRecipients { get; set; } = string.Empty;

    public string AuditRecipients { get; set; } = string.Empty;

    public bool EnableSsl { get; set; } = true;

    public bool UseDefaultCredentials { get; set; }

    public int RetryIntervalMinutes { get; set; } = 15;

    public int MaxRetryCount { get; set; } = 3;
}

public sealed class LogFieldOptions
{
    public string RequiredFields { get; set; } = string.Empty;

    public string TimeFormat { get; set; } = "yyyy-MM-dd HH:mm:ss";

    public string HashFieldName { get; set; } = "日志哈希值";

    public IReadOnlyList<string> GetRequiredFieldList()
    {
        return RequiredFields.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}

public sealed class AuditOptions
{
    public string ResultOwnerName { get; set; } = "AuditResult";

    public string AbnormalKeywords { get; set; } = "失败,异常,error,timeout,denied";

    public int UploadRetryMinutes { get; set; } = 30;

    public int UploadRetryCount { get; set; } = 3;

    public string DailyReportFileNamePattern { get; set; } = "AuditDailyReport_{0:yyyyMMdd}.txt";

    public string MonthlyReportFileNamePattern { get; set; } = "AuditMonthlyReport_{0:yyyyMM}.txt";

    public IReadOnlyList<string> GetAbnormalKeywordList()
    {
        return AbnormalKeywords.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}

public sealed class ApplicationOptions
{
    public bool ConfigAutoReload { get; set; } = true;

    public int LogParseIntervalMinutes { get; set; } = 30;

    public int MissingCheckIntervalMinutes { get; set; } = 60;

    public int AuditIntervalMinutes { get; set; } = 60;

    public int ReportIntervalMinutes { get; set; } = 120;
}

public sealed class SharePointLogFileInfo
{
    public string Name { get; set; } = string.Empty;

    public string ServerRelativeUrl { get; set; } = string.Empty;

    public long Length { get; set; }

    public DateTime TimeLastModified { get; set; }
}

public sealed class ParsedLogEntry
{
    public string OwnerName { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string FilePath { get; set; } = string.Empty;

    public DateTime TimeLastModified { get; set; }

    public string RawContent { get; set; } = string.Empty;

    public Dictionary<string, string> Fields { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string? HashValue { get; set; }

    public bool IsParseSuccess { get; set; }

    public List<string> MissingFields { get; set; } = [];

    public string StepName { get; set; } = string.Empty;

    public string OperatorName { get; set; } = string.Empty;

    public DateTime? OperationTime { get; set; }

    public string OperationResult { get; set; } = string.Empty;

    public string PackageIdentifier { get; set; } = string.Empty;

    public string MachineEnvironmentInfo { get; set; } = string.Empty;

    public string ExceptionMessage { get; set; } = string.Empty;

    public string TempFilePath { get; set; } = string.Empty;
}

public sealed class HeartbeatCheckResult
{
    public string OwnerName { get; set; } = string.Empty;

    public bool IsHealthy { get; set; }

    public string Message { get; set; } = string.Empty;

    public DateTime CheckedAt { get; set; } = DateTime.Now;

    public bool IsRecovered { get; set; }

    public int ConsecutiveFailureCount { get; set; }
}

public sealed class MissingLogItem
{
    public string OwnerName { get; set; } = string.Empty;

    public string LinkName { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;
}

public sealed class MissingCheckResult
{
    public string OwnerName { get; set; } = string.Empty;

    public DateTime CycleStart { get; set; }

    public DateTime CycleEnd { get; set; }

    public List<MissingLogItem> MissingItems { get; set; } = [];
}

public sealed class LogAuditIssue
{
    public string OwnerName { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string FilePath { get; set; } = string.Empty;

    public string IssueType { get; set; } = string.Empty;

    public string Detail { get; set; } = string.Empty;
}

public sealed class LogAuditResult
{
    public string OwnerName { get; set; } = string.Empty;

    public DateTime AuditedAt { get; set; } = DateTime.Now;

    public List<LogAuditIssue> Issues { get; set; } = [];
}

public sealed class AuditUploadResult
{
    public string OwnerName { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public bool IsSuccess { get; set; }

    public int AttemptCount { get; set; }

    public string Message { get; set; } = string.Empty;
}

public enum ExceptionSeverity
{
    Recoverable,
    NonRecoverable
}

public sealed class ExceptionHandlingResult
{
    public ExceptionSeverity Severity { get; init; }

    public string Context { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    public Exception Exception { get; init; } = null!;

    public DateTime OccurredAt { get; init; } = DateTime.Now;
}

public sealed class EmailMessageModel
{
    public string Subject { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public IReadOnlyList<string> Recipients { get; set; } = [];

    public bool IsBodyHtml { get; set; }

    public string Category { get; set; } = string.Empty;
}

public sealed class EmailSendResult
{
    public Guid MessageId { get; set; } = Guid.NewGuid();

    public bool IsSuccess { get; set; }

    public int AttemptCount { get; set; }

    public string StatusMessage { get; set; } = string.Empty;

    public DateTime LastAttemptAt { get; set; } = DateTime.Now;
}

internal sealed class WindowsCredentialInfo
{
    public string UserName { get; init; } = string.Empty;

    public string Password { get; init; } = string.Empty;

    public string? Domain { get; init; }

    public NetworkCredential ToNetworkCredential()
    {
        return string.IsNullOrWhiteSpace(Domain)
            ? new NetworkCredential(UserName, Password)
            : new NetworkCredential(UserName, Password, Domain);
    }
}
