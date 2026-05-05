using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Abstractions;

public interface IAuditResultModule
{
    Task<IReadOnlyList<AuditUploadResult>> GenerateAndUploadDailyReportAsync(IReadOnlyList<MissingCheckResult> missingResults, IReadOnlyList<LogAuditResult> auditResults, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AuditUploadResult>> GenerateAndUploadMonthlyReportAsync(IReadOnlyList<MissingCheckResult> missingResults, IReadOnlyList<LogAuditResult> auditResults, CancellationToken cancellationToken = default);
}
