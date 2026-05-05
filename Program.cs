using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.DataAccess;
using UpdateLogAuditTool.Helpers;
using UpdateLogAuditTool.Modules;

var configHelper = new ConfigHelper();
ILogHelper logHelper = new LogHelper(configHelper);
IExceptionHelper exceptionHelper = new ExceptionHelper(logHelper);
IEncryptionHelper encryptionHelper = new EncryptionHelper(configHelper);
ISharePointHelper sharePointHelper = new SharePointHelper(configHelper, logHelper, exceptionHelper);
IEmailReminderModule emailReminderModule = new EmailReminderModule(configHelper, logHelper, exceptionHelper);
ILogParserModule logParserModule = new LogParserModule(configHelper, sharePointHelper, logHelper, exceptionHelper);
IHeartbeatModule heartbeatModule = new HeartbeatModule(configHelper, sharePointHelper, logHelper, exceptionHelper, emailReminderModule);
IMissingCheckModule missingCheckModule = new MissingCheckModule(configHelper, sharePointHelper, logParserModule, logHelper, exceptionHelper, emailReminderModule);
ILogAuditModule logAuditModule = new LogAuditModule(configHelper, logParserModule, encryptionHelper, logHelper, exceptionHelper);
IAuditResultModule auditResultModule = new AuditResultModule(configHelper, sharePointHelper, logHelper, exceptionHelper);

using var shutdownTokenSource = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdownTokenSource.Cancel();
};

AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
{
    if (eventArgs.ExceptionObject is Exception exception)
    {
        exceptionHelper.Handle(exception, "未捕获异常");
    }
};

try
{
    ValidateStartup(configHelper, sharePointHelper);
    var config = configHelper.GetConfig();

    logHelper.LogInformation("UpdateLogAuditTool 启动完成。", nameof(Program));
    Console.WriteLine("UpdateLogAuditTool 已启动，按 Ctrl+C 可终止程序。\n");
    Console.WriteLine($"已加载 SharePoint 地址数量：{config.SharePointLocations.Count}");
    Console.WriteLine($"Windows 凭据名称：{configHelper.GetWindowsCredentialName()}");

    var backgroundTasks = new List<Task>
    {
        RunScheduledAsync("Heartbeat", TimeSpan.FromMinutes(Math.Max(1, config.HeartbeatConfig.PollingInterval)), async token =>
        {
            await heartbeatModule.CheckAllAsync(token);
        }, logHelper, exceptionHelper, shutdownTokenSource.Token),
        RunScheduledAsync("LogParse", TimeSpan.FromMinutes(Math.Max(1, config.ApplicationOptions.LogParseIntervalMinutes)), async token =>
        {
            await logParserModule.ParseAllAsync(cancellationToken: token);
        }, logHelper, exceptionHelper, shutdownTokenSource.Token),
        RunScheduledAsync("MissingCheck", TimeSpan.FromMinutes(Math.Max(1, config.ApplicationOptions.MissingCheckIntervalMinutes)), async token =>
        {
            await missingCheckModule.CheckAllAsync(cancellationToken: token);
        }, logHelper, exceptionHelper, shutdownTokenSource.Token),
        RunScheduledAsync("LogAudit", TimeSpan.FromMinutes(Math.Max(1, config.ApplicationOptions.AuditIntervalMinutes)), async token =>
        {
            await logAuditModule.AuditAllAsync(cancellationToken: token);
        }, logHelper, exceptionHelper, shutdownTokenSource.Token),
        RunScheduledAsync("AuditResult", TimeSpan.FromMinutes(Math.Max(1, config.ApplicationOptions.ReportIntervalMinutes)), async token =>
        {
            var missingResults = await missingCheckModule.CheckAllAsync(cancellationToken: token);
            var auditResults = await logAuditModule.AuditAllAsync(cancellationToken: token);
            await auditResultModule.GenerateAndUploadDailyReportAsync(missingResults, auditResults, token);
            await auditResultModule.GenerateAndUploadMonthlyReportAsync(missingResults, auditResults, token);
        }, logHelper, exceptionHelper, shutdownTokenSource.Token)
    };

    await Task.WhenAll(backgroundTasks);
}
catch (OperationCanceledException)
{
    logHelper.LogInformation("收到停止指令，程序开始退出。", nameof(Program));
}
catch (Exception exception)
{
    exceptionHelper.Handle(exception, "程序初始化");
    Console.Error.WriteLine(exception.Message);
}
finally
{
    logHelper.LogInformation("UpdateLogAuditTool 已停止。", nameof(Program));
}

static void ValidateStartup(IConfigHelper configHelper, ISharePointHelper sharePointHelper)
{
    var config = configHelper.LoadConfiguration(forceReload: true);
    if (config.SharePointLocations.Count == 0)
    {
        throw new InvalidOperationException("未配置任何 SharePoint 地址。请检查 AuditToolConfig.config.json。");
    }

    if (config.WindowsCredential.UseWindowsCredential && !string.Equals(config.WindowsCredential.WindowsCredentialName, "sp.cmgos.com", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException("WindowsCredentialName 配置必须为 sp.cmgos.com。");
    }

    sharePointHelper.ValidateWindowsCredential();
}

static async Task RunScheduledAsync(
    string taskName,
    TimeSpan interval,
    Func<CancellationToken, Task> action,
    ILogHelper logHelper,
    IExceptionHelper exceptionHelper,
    CancellationToken cancellationToken)
{
    while (!cancellationToken.IsCancellationRequested)
    {
        try
        {
            logHelper.LogInformation($"开始执行任务：{taskName}", nameof(Program));
            await action(cancellationToken);
            logHelper.LogInformation($"任务执行完成：{taskName}", nameof(Program));
        }
        catch (OperationCanceledException)
        {
            break;
        }
        catch (Exception exception)
        {
            exceptionHelper.Handle(exception, $"定时任务[{taskName}]");
        }

        await Task.Delay(interval, cancellationToken);
    }
}
