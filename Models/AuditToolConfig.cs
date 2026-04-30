using System.Net;

namespace UpdateLogAuditTool.Models;

public sealed class AuditToolConfig
{
    public List<SharePointLocationConfig> SharePointLocations { get; set; } = [];

    public WindowsCredentialOptions WindowsCredential { get; set; } = new();

    public LoggingOptions Logging { get; set; } = new();

    public EncryptionOptions Encryption { get; set; } = new();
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

    public int RetentionDays { get; set; } = 365;
}

public sealed class EncryptionOptions
{
    public string Key { get; set; } = string.Empty;

    public string IV { get; set; } = string.Empty;
}

public sealed class SharePointLogFileInfo
{
    public string Name { get; set; } = string.Empty;

    public string ServerRelativeUrl { get; set; } = string.Empty;

    public long Length { get; set; }

    public DateTime TimeLastModified { get; set; }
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
