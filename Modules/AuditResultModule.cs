using System.Text;
using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Modules;

public sealed class AuditResultModule : IAuditResultModule
{
    private readonly IConfigHelper _configHelper;
    private readonly ISharePointHelper _sharePointHelper;
    private readonly ILogHelper _logHelper;
    private readonly IExceptionHelper _exceptionHelper;

    public AuditResultModule(IConfigHelper configHelper, ISharePointHelper sharePointHelper, ILogHelper logHelper, IExceptionHelper exceptionHelper)
    {
        _configHelper = configHelper;
        _sharePointHelper = sharePointHelper;
        _logHelper = logHelper;
        _exceptionHelper = exceptionHelper;
    }

    public Task<IReadOnlyList<AuditUploadResult>> GenerateAndUploadDailyReportAsync(IReadOnlyList<MissingCheckResult> missingResults, IReadOnlyList<LogAuditResult> auditResults, CancellationToken cancellationToken = default)
    {
        var config = _configHelper.GetConfig();
        return GenerateAndUploadAsync(
            string.Format(config.AuditOptions.DailyReportFileNamePattern, DateTime.Now),
            "日报",
            missingResults,
            auditResults,
            cancellationToken);
    }

    public Task<IReadOnlyList<AuditUploadResult>> GenerateAndUploadMonthlyReportAsync(IReadOnlyList<MissingCheckResult> missingResults, IReadOnlyList<LogAuditResult> auditResults, CancellationToken cancellationToken = default)
    {
        var config = _configHelper.GetConfig();
        return GenerateAndUploadAsync(
            string.Format(config.AuditOptions.MonthlyReportFileNamePattern, DateTime.Now),
            "月报",
            missingResults,
            auditResults,
            cancellationToken);
    }

    private async Task<IReadOnlyList<AuditUploadResult>> GenerateAndUploadAsync(
        string fileNamePattern,
        string reportType,
        IReadOnlyList<MissingCheckResult> missingResults,
        IReadOnlyList<LogAuditResult> auditResults,
        CancellationToken cancellationToken)
    {
        var config = _configHelper.GetConfig();
        var uploadFolder = config.AuditOptions.ResultOwnerName;
        var owners = missingResults.Select(item => item.OwnerName)
            .Concat(auditResults.Select(item => item.OwnerName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var results = new List<AuditUploadResult>();

        foreach (var owner in owners)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = BuildReportContent(reportType, owner, missingResults.FirstOrDefault(item => item.OwnerName == owner), auditResults.FirstOrDefault(item => item.OwnerName == owner));
            var fileName = $"{owner}_{fileNamePattern}";
            var uploadResult = await UploadWithRetryAsync(uploadFolder, fileName, content, config.AuditOptions.UploadRetryCount, config.AuditOptions.UploadRetryMinutes, cancellationToken);
            uploadResult.OwnerName = owner;
            results.Add(uploadResult);
        }

        return results;
    }

    private async Task<AuditUploadResult> UploadWithRetryAsync(string folderPath, string fileName, string content, int retryCount, int retryMinutes, CancellationToken cancellationToken)
    {
        var attempt = 0;
        while (attempt < Math.Max(1, retryCount))
        {
            attempt++;
            try
            {
                using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
                _sharePointHelper.UploadFile(folderPath, fileName, stream);
                _logHelper.LogInformation($"审计结果上传成功：FileName={fileName}; Attempt={attempt}", nameof(AuditResultModule));
                return new AuditUploadResult
                {
                    FileName = fileName,
                    IsSuccess = true,
                    AttemptCount = attempt,
                    Message = "上传成功。"
                };
            }
            catch (Exception exception)
            {
                _exceptionHelper.Handle(exception, $"上传审计结果[{fileName}]");
                if (attempt >= Math.Max(1, retryCount))
                {
                    return new AuditUploadResult
                    {
                        FileName = fileName,
                        IsSuccess = false,
                        AttemptCount = attempt,
                        Message = exception.Message
                    };
                }

                await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, retryMinutes)), cancellationToken);
            }
        }

        return new AuditUploadResult
        {
            FileName = fileName,
            IsSuccess = false,
            AttemptCount = attempt,
            Message = "未执行上传。"
        };
    }

    private static string BuildReportContent(string reportType, string owner, MissingCheckResult? missingResult, LogAuditResult? auditResult)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"UpdateLogAuditTool 审计{reportType}");
        builder.AppendLine($"人员：{owner}");
        builder.AppendLine($"生成时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        builder.AppendLine();
        builder.AppendLine("[缺失检查]");
        if (missingResult is null || missingResult.MissingItems.Count == 0)
        {
            builder.AppendLine("无缺失项。");
        }
        else
        {
            foreach (var item in missingResult.MissingItems)
            {
                builder.AppendLine($"- {item.LinkName}: {item.Reason}");
            }
        }

        builder.AppendLine();
        builder.AppendLine("[日志审查]");
        if (auditResult is null || auditResult.Issues.Count == 0)
        {
            builder.AppendLine("无审查异常。");
        }
        else
        {
            foreach (var issue in auditResult.Issues)
            {
                builder.AppendLine($"- {issue.IssueType}: {issue.FileName} | {issue.Detail}");
            }
        }

        return builder.ToString();
    }
}
