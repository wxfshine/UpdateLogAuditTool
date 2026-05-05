namespace UpdateLogAuditTool.Abstractions;

public interface ILogHelper
{
    void LogInformation(string message, string? source = null);

    void LogError(string message, Exception? exception = null, string? source = null);

    void LogAudit(string action, string detail, string? hash = null, string? source = null);
}
