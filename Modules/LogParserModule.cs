using System.Collections.Concurrent;
using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Modules;

public sealed class LogParserModule : ILogParserModule
{
    private readonly IConfigHelper _configHelper;
    private readonly ISharePointHelper _sharePointHelper;
    private readonly ILogHelper _logHelper;
    private readonly IExceptionHelper _exceptionHelper;
    private readonly ConcurrentDictionary<string, IReadOnlyList<ParsedLogEntry>> _cache = new(StringComparer.OrdinalIgnoreCase);

    public LogParserModule(IConfigHelper configHelper, ISharePointHelper sharePointHelper, ILogHelper logHelper, IExceptionHelper exceptionHelper)
    {
        _configHelper = configHelper;
        _sharePointHelper = sharePointHelper;
        _logHelper = logHelper;
        _exceptionHelper = exceptionHelper;
    }

    public async Task<IReadOnlyList<ParsedLogEntry>> ParseLocationAsync(string ownerName, DateTime? startTime = null, DateTime? endTime = null, CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                var location = _configHelper.GetSharePointLocation(ownerName)
                    ?? throw new InvalidOperationException($"未找到名称为 {ownerName} 的 SharePoint 配置。");

                var files = _sharePointHelper.GetLogFiles(ownerName)
                    .Where(file => (!startTime.HasValue || file.TimeLastModified >= startTime.Value)
                        && (!endTime.HasValue || file.TimeLastModified <= endTime.Value))
                    .ToList();

                var hashFieldName = _configHelper.GetConfig().LogFieldConfig.HashFieldName;
                var entries = new List<ParsedLogEntry>();
                foreach (var file in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var content = _sharePointHelper.ReadLogContent(file.ServerRelativeUrl);
                    entries.Add(ParseSingleLog(location.OwnerName, file, content, hashFieldName));
                }

                _cache[ownerName] = entries;
                _logHelper.LogInformation($"日志解析完成：Owner={ownerName}; Count={entries.Count}", nameof(LogParserModule));
                return (IReadOnlyList<ParsedLogEntry>)entries;
            }
            catch (Exception exception)
            {
                throw _exceptionHelper.CreateWrappedException(exception, $"解析日志[{ownerName}]");
            }
        }, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<ParsedLogEntry>>> ParseAllAsync(DateTime? startTime = null, DateTime? endTime = null, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, IReadOnlyList<ParsedLogEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var location in GetBusinessLocations())
        {
            cancellationToken.ThrowIfCancellationRequested();
            result[location.OwnerName] = await ParseLocationAsync(location.OwnerName, startTime, endTime, cancellationToken);
        }

        return result;
    }

    public IReadOnlyList<ParsedLogEntry> GetCachedEntries(string ownerName)
    {
        return _cache.TryGetValue(ownerName, out var entries) ? entries : [];
    }

    private IEnumerable<SharePointLocationConfig> GetBusinessLocations()
    {
        var resultOwnerName = _configHelper.GetConfig().AuditOptions.ResultOwnerName;
        return _configHelper.GetSharePointLocations()
            .Where(location => !string.Equals(location.OwnerName, resultOwnerName, StringComparison.OrdinalIgnoreCase));
    }

    private static ParsedLogEntry ParseSingleLog(string ownerName, SharePointLogFileInfo file, string content, string hashFieldName)
    {
        var entry = new ParsedLogEntry
        {
            OwnerName = ownerName,
            FileName = file.Name,
            FilePath = file.ServerRelativeUrl,
            TimeLastModified = file.TimeLastModified,
            RawContent = content
        };

        foreach (var line in content.Split(Environment.NewLine, StringSplitOptions.None))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var separatorIndex = FindSeparatorIndex(line);
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim();
            entry.Fields[key] = value;

            if (string.Equals(key, hashFieldName, StringComparison.OrdinalIgnoreCase))
            {
                entry.HashValue = value;
            }
        }

        return entry;
    }

    private static int FindSeparatorIndex(string line)
    {
        var separators = new[] { '：', ':', '=' };
        return line.IndexOfAny(separators);
    }
}
