using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;
using UpdateLogAuditTool.Modules.Support;

namespace UpdateLogAuditTool.Modules;

public sealed class LogAuditModule : ILogAuditModule
{
    private readonly IConfigHelper _configHelper;
    private readonly ILogParserModule _logParserModule;
    private readonly IEncryptionHelper _encryptionHelper;
    private readonly ILogHelper _logHelper;
    private readonly IExceptionHelper _exceptionHelper;

    public LogAuditModule(
        IConfigHelper configHelper,
        ILogParserModule logParserModule,
        IEncryptionHelper encryptionHelper,
        ILogHelper logHelper,
        IExceptionHelper exceptionHelper)
    {
        _configHelper = configHelper;
        _logParserModule = logParserModule;
        _encryptionHelper = encryptionHelper;
        _logHelper = logHelper;
        _exceptionHelper = exceptionHelper;
    }

    public async Task<IReadOnlyList<LogAuditResult>> AuditAllAsync(DateTime? referenceTime = null, CancellationToken cancellationToken = default)
    {
        var config = _configHelper.GetConfig();
        var cycle = CycleWindowHelper.GetCycleRange(referenceTime ?? DateTime.Now, config.UpdateCycleConfig.StartDay, config.UpdateCycleConfig.EndDay);
        var resultOwnerName = config.AuditOptions.ResultOwnerName;
        var requiredFields = config.LogFieldConfig.GetRequiredFieldList();
        var abnormalKeywords = config.AuditOptions.GetAbnormalKeywordList();
        var results = new List<LogAuditResult>();

        foreach (var location in config.SharePointLocations.Where(item => !string.Equals(item.OwnerName, resultOwnerName, StringComparison.OrdinalIgnoreCase)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var entries = await _logParserModule.ParseLocationAsync(location.OwnerName, cycle.Start, cycle.End, cancellationToken);
                var auditResult = new LogAuditResult
                {
                    OwnerName = location.OwnerName,
                    AuditedAt = DateTime.Now
                };

                foreach (var entry in entries)
                {
                    AppendFormatIssues(location.OwnerName, entry, requiredFields, auditResult);
                    AppendHashIssues(config.LogFieldConfig.HashFieldName, location.OwnerName, entry, auditResult);
                    AppendKeywordIssues(location.OwnerName, entry, abnormalKeywords, auditResult);
                }

                _logHelper.LogAudit("LogAudit", $"Owner={location.OwnerName}; Issues={auditResult.Issues.Count}", source: nameof(LogAuditModule));
                results.Add(auditResult);
            }
            catch (Exception exception)
            {
                _exceptionHelper.Handle(exception, $"日志审查[{location.OwnerName}]");
                results.Add(new LogAuditResult
                {
                    OwnerName = location.OwnerName,
                    Issues =
                    [
                        new LogAuditIssue
                        {
                            OwnerName = location.OwnerName,
                            IssueType = "System",
                            Detail = exception.Message
                        }
                    ]
                });
            }
        }

        return results;
    }

    private void AppendFormatIssues(string ownerName, ParsedLogEntry entry, IReadOnlyList<string> requiredFields, LogAuditResult auditResult)
    {
        foreach (var field in requiredFields)
        {
            if (!entry.Fields.TryGetValue(field, out var value) || string.IsNullOrWhiteSpace(value))
            {
                auditResult.Issues.Add(new LogAuditIssue
                {
                    OwnerName = ownerName,
                    FileName = entry.FileName,
                    FilePath = entry.FilePath,
                    IssueType = "Format",
                    Detail = $"缺少核心字段：{field}"
                });
            }
        }
    }

    private void AppendHashIssues(string hashFieldName, string ownerName, ParsedLogEntry entry, LogAuditResult auditResult)
    {
        if (string.IsNullOrWhiteSpace(entry.HashValue))
        {
            auditResult.Issues.Add(new LogAuditIssue
            {
                OwnerName = ownerName,
                FileName = entry.FileName,
                FilePath = entry.FilePath,
                IssueType = "Tamper",
                Detail = $"缺少哈希字段：{hashFieldName}"
            });
            return;
        }

        var normalizedContent = string.Join(
            Environment.NewLine,
            entry.RawContent
                .Split(Environment.NewLine, StringSplitOptions.None)
                .Where(line => !line.Contains(hashFieldName, StringComparison.OrdinalIgnoreCase)));
        var currentHash = _encryptionHelper.ComputeSha256Hash(normalizedContent);
        if (!string.Equals(currentHash, entry.HashValue, StringComparison.OrdinalIgnoreCase))
        {
            auditResult.Issues.Add(new LogAuditIssue
            {
                OwnerName = ownerName,
                FileName = entry.FileName,
                FilePath = entry.FilePath,
                IssueType = "Tamper",
                Detail = "日志哈希值比对失败，疑似存在篡改。"
            });
        }
    }

    private static void AppendKeywordIssues(string ownerName, ParsedLogEntry entry, IReadOnlyList<string> abnormalKeywords, LogAuditResult auditResult)
    {
        foreach (var keyword in abnormalKeywords)
        {
            if (entry.RawContent.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                auditResult.Issues.Add(new LogAuditIssue
                {
                    OwnerName = ownerName,
                    FileName = entry.FileName,
                    FilePath = entry.FilePath,
                    IssueType = "Keyword",
                    Detail = $"发现异常关键词：{keyword}"
                });
            }
        }
    }
}
