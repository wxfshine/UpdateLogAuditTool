using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Abstractions;

public interface ILogReadParseModule
{
    Task<LogReadParseResult> ReadAndParseAsync(string ownerName, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LogReadParseResult>> ReadAndParseAllAsync(CancellationToken cancellationToken = default);
}
