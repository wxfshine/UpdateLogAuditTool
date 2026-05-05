using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Modules;

public sealed class LogReadParseModule : ILogReadParseModule
{
    private static readonly Regex FileNamePattern = new(
        @"^更新日志[_\-\s]+(?<step>.+?)[_\-\s]+(?<operator>.+?)[_\-\s]+(?<date>\d{8})[_\-\s]+(?<time>\d{4})\.log$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, string[]> FieldAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["操作环节"] = ["操作环节", "环节名称", "环节", "更新模块", "操作步骤"],
        ["操作人"] = ["操作人", "更新人", "执行人", "责任人"],
        ["操作时间"] = ["操作时间", "更新时间", "执行时间", "时间"],
        ["操作结果"] = ["操作结果", "执行结果", "处理结果", "成功/失败信息"],
        ["更新包标识"] = ["更新包标识", "新版包标识", "包标识", "更新包"],
        ["机器/环境信息"] = ["机器/环境信息", "机器环境信息", "环境信息", "机器信息"],
        ["异常说明"] = ["异常说明", "异常信息", "失败原因", "错误说明"]
    };

    private readonly ISharePointHelper _sharePointHelper;
    private readonly ILogHelper _logHelper;
    private readonly IConfigHelper _configHelper;
    private readonly IExceptionHelper _exceptionHelper;

    public LogReadParseModule(ISharePointHelper sharePointHelper, ILogHelper logHelper, IConfigHelper configHelper, IExceptionHelper exceptionHelper)
    {
        _sharePointHelper = sharePointHelper;
        _logHelper = logHelper;
        _configHelper = configHelper;
        _exceptionHelper = exceptionHelper;
    }

    public async Task<LogReadParseResult> ReadAndParseAsync(string ownerName, CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                var config = _configHelper.GetConfig();
                var location = _configHelper.GetSharePointLocation(ownerName)
                    ?? throw new InvalidOperationException($"未找到同事 {ownerName} 对应的 SharePoint 配置。");

                _logHelper.LogInformation($"开始读取并解析日志：Owner={ownerName}; Credential={config.WindowsCredential.WindowsCredentialName}", nameof(LogReadParseModule));
                var allFiles = _sharePointHelper.GetLogFiles(location.OwnerName);
                var validFiles = allFiles.Where(file => IsValidLogFile(file.Name)).OrderByDescending(file => file.TimeLastModified).ToList();
                var entries = new List<ParsedLogEntry>();

                foreach (var file in validFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var content = _sharePointHelper.ReadLogContent(file.ServerRelativeUrl);
                    var entry = ParseEntry(ownerName, file, content, config.LogFieldConfig.TimeFormat);
                    entries.Add(entry);
                }

                var tempFilePath = SaveToTempFile(ownerName, entries, config.Logging.TempPath, config.Logging.BasePath);
                foreach (var entry in entries)
                {
                    entry.TempFilePath = tempFilePath;
                }

                var result = new LogReadParseResult
                {
                    OwnerName = ownerName,
                    TotalFileCount = allFiles.Count,
                    ValidFileCount = validFiles.Count,
                    ParseSuccessCount = entries.Count(item => item.IsParseSuccess),
                    ParseFailedCount = entries.Count(item => !item.IsParseSuccess),
                    TempFilePath = tempFilePath,
                    Entries = entries
                };

                _logHelper.LogInformation($"日志读取解析完成：Owner={ownerName}; Valid={result.ValidFileCount}; Success={result.ParseSuccessCount}; Failed={result.ParseFailedCount}", nameof(LogReadParseModule));
                return result;
            }
            catch (Exception exception)
            {
                throw _exceptionHelper.CreateWrappedException(exception, $"日志读取与解析[{ownerName}]");
            }
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<LogReadParseResult>> ReadAndParseAllAsync(CancellationToken cancellationToken = default)
    {
        var config = _configHelper.GetConfig();
        var results = new List<LogReadParseResult>();
        foreach (var location in config.SharePointLocations.Where(item => !string.Equals(item.OwnerName, config.AuditOptions.ResultOwnerName, StringComparison.OrdinalIgnoreCase)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await ReadAndParseAsync(location.OwnerName, cancellationToken));
        }

        return results;
    }

    private static bool IsValidLogFile(string fileName)
    {
        return FileNamePattern.IsMatch(fileName)
            || (fileName.EndsWith(".log", StringComparison.OrdinalIgnoreCase) && fileName.Contains("更新日志", StringComparison.OrdinalIgnoreCase));
    }

    private ParsedLogEntry ParseEntry(string ownerName, SharePointLogFileInfo file, string content, string timeFormat)
    {
        var entry = new ParsedLogEntry
        {
            OwnerName = ownerName,
            FileName = file.Name,
            FilePath = file.ServerRelativeUrl,
            TimeLastModified = file.TimeLastModified,
            RawContent = content
        };

        var fileMetadata = ParseFileNameMetadata(file.Name);
        entry.StepName = fileMetadata.StepName;
        entry.OperatorName = fileMetadata.OperatorName;
        entry.OperationTime = fileMetadata.OperationTime;

        foreach (var line in SplitLines(content))
        {
            var separatorIndex = FindSeparatorIndex(line);
            if (separatorIndex <= 0)
            {
                continue;
            }

            var rawKey = line[..separatorIndex].Trim();
            var rawValue = line[(separatorIndex + 1)..].Trim();
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                continue;
            }

            entry.Fields[rawKey] = rawValue;
            var canonicalField = FindCanonicalField(rawKey);
            if (string.IsNullOrWhiteSpace(canonicalField))
            {
                continue;
            }

            entry.Fields[canonicalField] = rawValue;
            ApplyCanonicalValue(entry, canonicalField, rawValue, timeFormat);
        }

        ApplyFallbackValues(entry, fileMetadata);
        CompleteMissingFields(entry);
        return entry;
    }

    private static IEnumerable<string> SplitLines(string content)
    {
        return content.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static int FindSeparatorIndex(string line)
    {
        return line.IndexOfAny(['：', ':', '=']);
    }

    private static string FindCanonicalField(string rawKey)
    {
        var normalizedKey = Normalize(rawKey);
        foreach (var pair in FieldAliases)
        {
            if (pair.Value.Any(alias => normalizedKey.Contains(Normalize(alias), StringComparison.OrdinalIgnoreCase)))
            {
                return pair.Key;
            }
        }

        return string.Empty;
    }

    private static void ApplyCanonicalValue(ParsedLogEntry entry, string canonicalField, string value, string timeFormat)
    {
        switch (canonicalField)
        {
            case "操作环节" when string.IsNullOrWhiteSpace(entry.StepName):
                entry.StepName = value;
                break;
            case "操作人" when string.IsNullOrWhiteSpace(entry.OperatorName):
                entry.OperatorName = value;
                break;
            case "操作时间" when entry.OperationTime is null:
                entry.OperationTime = ParseOperationTime(value, timeFormat);
                break;
            case "操作结果":
                entry.OperationResult = value;
                break;
            case "更新包标识":
                entry.PackageIdentifier = value;
                break;
            case "机器/环境信息":
                entry.MachineEnvironmentInfo = value;
                break;
            case "异常说明":
                entry.ExceptionMessage = value;
                break;
        }
    }

    private static void ApplyFallbackValues(ParsedLogEntry entry, FileMetadata fileMetadata)
    {
        entry.StepName = string.IsNullOrWhiteSpace(entry.StepName) ? fileMetadata.StepName : entry.StepName;
        entry.OperatorName = string.IsNullOrWhiteSpace(entry.OperatorName) ? fileMetadata.OperatorName : entry.OperatorName;
        entry.OperationTime ??= fileMetadata.OperationTime;

        if (string.IsNullOrWhiteSpace(entry.OperationResult))
        {
            entry.OperationResult = entry.RawContent.Contains("成功", StringComparison.OrdinalIgnoreCase)
                ? "成功"
                : entry.RawContent.Contains("失败", StringComparison.OrdinalIgnoreCase) || entry.RawContent.Contains("异常", StringComparison.OrdinalIgnoreCase)
                    ? "失败"
                    : string.Empty;
        }
    }

    private static void CompleteMissingFields(ParsedLogEntry entry)
    {
        entry.MissingFields.Clear();
        AddMissingFieldIfNeeded(entry.MissingFields, "操作环节", entry.StepName);
        AddMissingFieldIfNeeded(entry.MissingFields, "操作人", entry.OperatorName);
        if (!entry.OperationTime.HasValue)
        {
            entry.MissingFields.Add("操作时间");
        }

        AddMissingFieldIfNeeded(entry.MissingFields, "操作结果", entry.OperationResult);
        AddMissingFieldIfNeeded(entry.MissingFields, "更新包标识", entry.PackageIdentifier);
        AddMissingFieldIfNeeded(entry.MissingFields, "机器/环境信息", entry.MachineEnvironmentInfo);
        AddMissingFieldIfNeeded(entry.MissingFields, "异常说明", entry.ExceptionMessage);

        entry.IsParseSuccess = entry.MissingFields.Count == 0;
    }

    private static void AddMissingFieldIfNeeded(ICollection<string> missingFields, string fieldName, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            missingFields.Add(fieldName);
        }
    }

    private static DateTime? ParseOperationTime(string value, string timeFormat)
    {
        if (DateTime.TryParseExact(value, timeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exactTime))
        {
            return exactTime;
        }

        if (DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out var parsedTime))
        {
            return parsedTime;
        }

        return null;
    }

    private static FileMetadata ParseFileNameMetadata(string fileName)
    {
        var match = FileNamePattern.Match(fileName);
        if (match.Success)
        {
            return new FileMetadata
            {
                StepName = match.Groups["step"].Value.Trim(),
                OperatorName = match.Groups["operator"].Value.Trim(),
                OperationTime = ParseOperationTime($"{match.Groups["date"].Value}{match.Groups["time"].Value}", "yyyyMMddHHmm")
            };
        }

        var normalizedName = Path.GetFileNameWithoutExtension(fileName)
            .Replace('-', '_')
            .Replace(' ', '_');
        var parts = normalizedName.Split('_', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length >= 5 && string.Equals(parts[0], "更新日志", StringComparison.OrdinalIgnoreCase))
        {
            return new FileMetadata
            {
                StepName = parts[1],
                OperatorName = parts[2],
                OperationTime = ParseOperationTime($"{parts[3]}{parts[4]}", "yyyyMMddHHmm")
            };
        }

        return FileMetadata.Empty;
    }

    private static string SaveToTempFile(string ownerName, IReadOnlyList<ParsedLogEntry> entries, string tempPath, string fallbackBasePath)
    {
        var resolvedPath = string.IsNullOrWhiteSpace(tempPath)
            ? Path.Combine(fallbackBasePath, "Temp")
            : tempPath;
        Directory.CreateDirectory(resolvedPath);
        var filePath = Path.Combine(resolvedPath, $"{ownerName}_{DateTime.Now:yyyyMMddHHmmss}.json");
        File.WriteAllText(filePath, JsonConvert.SerializeObject(entries, Formatting.Indented));
        return filePath;
    }

    private static string Normalize(string value)
    {
        return value.Replace("/", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Trim();
    }

    private sealed class FileMetadata
    {
        public static FileMetadata Empty { get; } = new();

        public string StepName { get; init; } = string.Empty;

        public string OperatorName { get; init; } = string.Empty;

        public DateTime? OperationTime { get; init; }
    }
}
