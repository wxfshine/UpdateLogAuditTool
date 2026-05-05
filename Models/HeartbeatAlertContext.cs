namespace UpdateLogAuditTool.Models;

public sealed class HeartbeatAlertContext
{
    public string OwnerName { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    public int ConsecutiveFailureCount { get; init; }

    public DateTime OccurredAt { get; init; } = DateTime.Now;
}

public sealed class LogReadParseResult
{
    public string OwnerName { get; set; } = string.Empty;

    public int TotalFileCount { get; set; }

    public int ValidFileCount { get; set; }

    public int ParseSuccessCount { get; set; }

    public int ParseFailedCount { get; set; }

    public string TempFilePath { get; set; } = string.Empty;

    public List<ParsedLogEntry> Entries { get; set; } = [];
}
