using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Abstractions;

public interface IMissingCheckModule
{
    Task<IReadOnlyList<MissingCheckResult>> CheckAllAsync(DateTime? referenceTime = null, CancellationToken cancellationToken = default);
}
