using System.Text;
using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Helpers;

public sealed class LogHelper : ILogHelper
{
    private const string DefaultLogRootPath = @"C:\UpdateLogAudit\Logs";
    private static readonly object SyncRoot = new();

    private readonly string _logRootPath;
    private readonly int _retentionDays;

    public LogHelper(ConfigHelper? configHelper = null)
    {
        var loggingOptions = configHelper?.GetConfig().Logging ?? new LoggingOptions();
        _logRootPath = string.IsNullOrWhiteSpace(loggingOptions.BasePath) ? DefaultLogRootPath : loggingOptions.BasePath;
        _retentionDays = loggingOptions.RetentionDays <= 0 ? 365 : loggingOptions.RetentionDays;
        Directory.CreateDirectory(_logRootPath);
    }

    public void LogInformation(string message, string? source = null)
    {
        WriteLog("info", message, source);
    }

    public void LogError(string message, Exception? exception = null, string? source = null)
    {
        WriteLog("error", message, source, exception);
    }

    public void LogAudit(string action, string detail, string? hash = null, string? source = null)
    {
        var auditContent = string.IsNullOrWhiteSpace(hash)
            ? $"Action={action}; Detail={detail}"
            : $"Action={action}; Detail={detail}; Hash={hash}";

        WriteLog("audit", auditContent, source);
    }

    private void WriteLog(string logType, string message, string? source = null, Exception? exception = null)
    {
        var logFilePath = GetLogFilePath(logType);
        var builder = new StringBuilder();
        builder.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
        builder.Append(" | ");
        builder.Append(logType.ToUpperInvariant());
        builder.Append(" | ");
        builder.Append(string.IsNullOrWhiteSpace(source) ? "System" : source);
        builder.Append(" | ");
        builder.Append(message);

        if (exception is not null)
        {
            builder.Append(" | Exception=");
            builder.Append(exception.GetType().FullName);
            builder.Append(" | Detail=");
            builder.Append(exception);
        }

        lock (SyncRoot)
        {
            Directory.CreateDirectory(_logRootPath);
            File.AppendAllText(logFilePath, builder.AppendLine().ToString(), Encoding.UTF8);
            CleanupExpiredLogs();
        }
    }

    private string GetLogFilePath(string logType)
    {
        var fileName = $"{logType}-{DateTime.Now:yyyyMMdd}.log";
        return Path.Combine(_logRootPath, fileName);
    }

    private void CleanupExpiredLogs()
    {
        if (!Directory.Exists(_logRootPath))
        {
            return;
        }

        var expirationDate = DateTime.Now.AddDays(-_retentionDays);
        foreach (var filePath in Directory.EnumerateFiles(_logRootPath, "*.log", SearchOption.TopDirectoryOnly))
        {
            var lastWriteTime = File.GetLastWriteTime(filePath);
            if (lastWriteTime < expirationDate)
            {
                File.Delete(filePath);
            }
        }
    }
}
