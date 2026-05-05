using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Abstractions;

public interface ILogParserModule
{
    Task<IReadOnlyList<ParsedLogEntry>> ParseLocationAsync(string ownerName, DateTime? startTime = null, DateTime? endTime = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, IReadOnlyList<ParsedLogEntry>>> ParseAllAsync(DateTime? startTime = null, DateTime? endTime = null, CancellationToken cancellationToken = default);

    IReadOnlyList<ParsedLogEntry> GetCachedEntries(string ownerName);
}
