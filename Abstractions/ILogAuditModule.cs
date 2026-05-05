using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Abstractions;

public interface ILogAuditModule
{
    Task<IReadOnlyList<LogAuditResult>> AuditAllAsync(DateTime? referenceTime = null, CancellationToken cancellationToken = default);
}
