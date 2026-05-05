using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;
using UpdateLogAuditTool.Modules.Support;

namespace UpdateLogAuditTool.Modules;

public sealed class MissingCheckModule : IMissingCheckModule
{
    private readonly IConfigHelper _configHelper;
    private readonly ISharePointHelper _sharePointHelper;
    private readonly ILogParserModule _logParserModule;
    private readonly ILogHelper _logHelper;
    private readonly IExceptionHelper _exceptionHelper;
    private readonly IEmailReminderModule _emailReminderModule;

    public MissingCheckModule(
        IConfigHelper configHelper,
        ISharePointHelper sharePointHelper,
        ILogParserModule logParserModule,
        ILogHelper logHelper,
        IExceptionHelper exceptionHelper,
        IEmailReminderModule emailReminderModule)
    {
        _configHelper = configHelper;
        _sharePointHelper = sharePointHelper;
        _logParserModule = logParserModule;
        _logHelper = logHelper;
        _exceptionHelper = exceptionHelper;
        _emailReminderModule = emailReminderModule;
    }

    public async Task<IReadOnlyList<MissingCheckResult>> CheckAllAsync(DateTime? referenceTime = null, CancellationToken cancellationToken = default)
    {
        var config = _configHelper.GetConfig();
        var cycle = CycleWindowHelper.GetCycleRange(referenceTime ?? DateTime.Now, config.UpdateCycleConfig.StartDay, config.UpdateCycleConfig.EndDay);
        var resultOwnerName = config.AuditOptions.ResultOwnerName;
        var results = new List<MissingCheckResult>();

        foreach (var location in config.SharePointLocations.Where(item => !string.Equals(item.OwnerName, resultOwnerName, StringComparison.OrdinalIgnoreCase)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var files = _sharePointHelper.GetLogFiles(location.OwnerName)
                    .Where(file => file.TimeLastModified >= cycle.Start && file.TimeLastModified <= cycle.End)
                    .ToList();

                var parsedEntries = await _logParserModule.ParseLocationAsync(location.OwnerName, cycle.Start, cycle.End, cancellationToken);
                var checkResult = new MissingCheckResult
                {
                    OwnerName = location.OwnerName,
                    CycleStart = cycle.Start,
                    CycleEnd = cycle.End
                };

                foreach (var linkName in config.UpdateCycleConfig.GetLinkNameList())
                {
                    var hasMatchingLog = files.Any(file => file.Name.Contains(linkName, StringComparison.OrdinalIgnoreCase))
                        || parsedEntries.Any(entry => entry.RawContent.Contains(linkName, StringComparison.OrdinalIgnoreCase));

                    if (!hasMatchingLog)
                    {
                        checkResult.MissingItems.Add(new MissingLogItem
                        {
                            OwnerName = location.OwnerName,
                            LinkName = linkName,
                            Reason = $"在周期 {cycle.Start:yyyy-MM-dd} ~ {cycle.End:yyyy-MM-dd} 内未发现对应日志。"
                        });
                    }
                }

                if (checkResult.MissingItems.Count > 0)
                {
                    await _emailReminderModule.SendEmailAsync(new EmailMessageModel
                    {
                        Category = "Missing",
                        Subject = $"【UpdateLogAuditTool】日志缺失提醒 - {location.OwnerName}",
                        Body = string.Join(Environment.NewLine, checkResult.MissingItems.Select(item => $"{item.LinkName}: {item.Reason}")),
                        Recipients = SplitRecipients(config.EmailConfig.MissingRecipients)
                    }, cancellationToken);
                }

                _logHelper.LogInformation($"缺失检查完成：Owner={location.OwnerName}; Missing={checkResult.MissingItems.Count}", nameof(MissingCheckModule));
                results.Add(checkResult);
            }
            catch (Exception exception)
            {
                _exceptionHelper.Handle(exception, $"缺失检查[{location.OwnerName}]");
                results.Add(new MissingCheckResult
                {
                    OwnerName = location.OwnerName,
                    CycleStart = cycle.Start,
                    CycleEnd = cycle.End,
                    MissingItems =
                    [
                        new MissingLogItem
                        {
                            OwnerName = location.OwnerName,
                            LinkName = "系统异常",
                            Reason = exception.Message
                        }
                    ]
                });
            }
        }

        return results;
    }

    private static IReadOnlyList<string> SplitRecipients(string recipients)
    {
        return recipients.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
