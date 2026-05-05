using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Abstractions;

public interface IHeartbeatModule
{
    event Func<HeartbeatAlertContext, Task>? HeartbeatAlertRaised;

    event Func<HeartbeatCheckResult, Task>? HeartbeatRecovered;

    void Start();

    void Stop();

    Task<IReadOnlyList<HeartbeatCheckResult>> CheckAllAsync(CancellationToken cancellationToken = default);
}
