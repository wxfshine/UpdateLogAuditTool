using System.Collections.Concurrent;
using System.Timers;
using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;
using Timer = System.Timers.Timer;

namespace UpdateLogAuditTool.Modules;

public sealed class HeartbeatModule : IHeartbeatModule, IDisposable
{
    private readonly IConfigHelper _configHelper;
    private readonly ISharePointHelper _sharePointHelper;
    private readonly ILogHelper _logHelper;
    private readonly IExceptionHelper _exceptionHelper;
    private readonly ConcurrentDictionary<string, HeartbeatState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _timerLock = new();
    private Timer? _timer;
    private int _isRunning;

    public HeartbeatModule(IConfigHelper configHelper, ISharePointHelper sharePointHelper, ILogHelper logHelper, IExceptionHelper exceptionHelper)
    {
        _configHelper = configHelper;
        _sharePointHelper = sharePointHelper;
        _logHelper = logHelper;
        _exceptionHelper = exceptionHelper;
    }

    public HeartbeatModule(IConfigHelper configHelper, ISharePointHelper sharePointHelper, ILogHelper logHelper, IExceptionHelper exceptionHelper, IEmailReminderModule _)
        : this(configHelper, sharePointHelper, logHelper, exceptionHelper)
    {
    }

    public event Func<HeartbeatAlertContext, Task>? HeartbeatAlertRaised;

    public event Func<HeartbeatCheckResult, Task>? HeartbeatRecovered;

    public void Start()
    {
        lock (_timerLock)
        {
            if (_timer is not null)
            {
                return;
            }

            var config = _configHelper.GetConfig().HeartbeatConfig;
            _timer = new Timer(TimeSpan.FromMinutes(Math.Max(1, config.PollingInterval)).TotalMilliseconds)
            {
                AutoReset = true,
                Enabled = true
            };
            _timer.Elapsed += OnTimerElapsed;
        }

        _logHelper.LogInformation("心跳检测模块已启动。访问 SharePoint 时将使用 Windows 凭据 sp.cmgos.com。", nameof(HeartbeatModule));
        _ = CheckAllAsync();
    }

    public void Stop()
    {
        lock (_timerLock)
        {
            if (_timer is null)
            {
                return;
            }

            _timer.Stop();
            _timer.Elapsed -= OnTimerElapsed;
            _timer.Dispose();
            _timer = null;
        }

        _logHelper.LogInformation("心跳检测模块已停止。", nameof(HeartbeatModule));
    }

    public async Task<IReadOnlyList<HeartbeatCheckResult>> CheckAllAsync(CancellationToken cancellationToken = default)
    {
        var results = new List<HeartbeatCheckResult>();
        var config = _configHelper.GetConfig();
        var resultOwnerName = config.AuditOptions.ResultOwnerName;
        foreach (var location in _configHelper.GetSharePointLocations().Where(item => !string.Equals(item.OwnerName, resultOwnerName, StringComparison.OrdinalIgnoreCase)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await CheckSingleAsync(location.OwnerName, config.HeartbeatConfig, cancellationToken);
            results.Add(result);
        }

        return results;
    }

    public void Dispose()
    {
        Stop();
    }

    private async void OnTimerElapsed(object? sender, ElapsedEventArgs e)
    {
        if (Interlocked.Exchange(ref _isRunning, 1) == 1)
        {
            return;
        }

        try
        {
            await CheckAllAsync();
        }
        catch (Exception exception)
        {
            _exceptionHelper.Handle(exception, "心跳定时任务");
        }
        finally
        {
            Interlocked.Exchange(ref _isRunning, 0);
        }
    }

    private async Task<HeartbeatCheckResult> CheckSingleAsync(string ownerName, HeartbeatOptions heartbeatOptions, CancellationToken cancellationToken)
    {
        Exception? lastException = null;
        for (var attempt = 1; attempt <= Math.Max(1, heartbeatOptions.RetryCount); attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var files = _sharePointHelper.GetLogFiles(ownerName);
                var hasPermission = _sharePointHelper.CheckPermission(ownerName, "read");
                if (!hasPermission)
                {
                    throw new UnauthorizedAccessException("SharePoint 读取权限无效。请检查 Windows 凭据 sp.cmgos.com。 ");
                }

                var result = BuildHealthyResult(ownerName, files.Count);
                await HandleRecoveryIfNeededAsync(result);
                _logHelper.LogInformation($"心跳检测完成：Owner={ownerName}; Healthy=True", nameof(HeartbeatModule));
                return result;
            }
            catch (Exception exception)
            {
                lastException = exception;
                _exceptionHelper.Handle(exception, $"心跳检测[{ownerName}] 第 {attempt} 次尝试");

                if (attempt < Math.Max(1, heartbeatOptions.RetryCount))
                {
                    await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, heartbeatOptions.RetryInterval)), cancellationToken);
                }
            }
        }

        return await BuildFailureResultAsync(ownerName, lastException);
    }

    private HeartbeatCheckResult BuildHealthyResult(string ownerName, int fileCount)
    {
        var state = _states.GetOrAdd(ownerName, _ => new HeartbeatState());
        var wasInError = state.ConsecutiveFailureCount >= 2;
        state.ConsecutiveFailureCount = 0;
        state.LastHealthy = true;

        return new HeartbeatCheckResult
        {
            OwnerName = ownerName,
            IsHealthy = true,
            IsRecovered = wasInError,
            ConsecutiveFailureCount = 0,
            Message = $"目录可访问、网络连通、权限有效，日志文件数：{fileCount}。",
            CheckedAt = DateTime.Now
        };
    }

    private async Task<HeartbeatCheckResult> BuildFailureResultAsync(string ownerName, Exception? exception)
    {
        var state = _states.GetOrAdd(ownerName, _ => new HeartbeatState());
        var previousFailureCount = state.ConsecutiveFailureCount;
        state.ConsecutiveFailureCount++;
        var isHeartbeatAbnormal = state.ConsecutiveFailureCount >= 2;
        state.LastHealthy = false;

        var message = isHeartbeatAbnormal
            ? $"连续 {state.ConsecutiveFailureCount} 次轮询失败，判定为心跳异常。{exception?.Message}"
            : $"本次轮询失败，等待下一次确认。{exception?.Message}";

        var result = new HeartbeatCheckResult
        {
            OwnerName = ownerName,
            IsHealthy = false,
            IsRecovered = false,
            ConsecutiveFailureCount = state.ConsecutiveFailureCount,
            Message = message,
            CheckedAt = DateTime.Now
        };

        _logHelper.LogError($"心跳检测失败：Owner={ownerName}; FailureCount={state.ConsecutiveFailureCount}; Message={message}", exception, nameof(HeartbeatModule));

        if (isHeartbeatAbnormal && previousFailureCount < 2 && HeartbeatAlertRaised is not null)
        {
            await HeartbeatAlertRaised.Invoke(new HeartbeatAlertContext
            {
                OwnerName = ownerName,
                Message = message,
                ConsecutiveFailureCount = state.ConsecutiveFailureCount,
                OccurredAt = DateTime.Now
            });
        }

        return result;
    }

    private async Task HandleRecoveryIfNeededAsync(HeartbeatCheckResult result)
    {
        if (!result.IsRecovered)
        {
            return;
        }

        _logHelper.LogInformation($"心跳恢复：Owner={result.OwnerName}; Message={result.Message}", nameof(HeartbeatModule));
        if (HeartbeatRecovered is not null)
        {
            await HeartbeatRecovered.Invoke(result);
        }
    }

    private sealed class HeartbeatState
    {
        public int ConsecutiveFailureCount { get; set; }

        public bool LastHealthy { get; set; } = true;
    }
}
