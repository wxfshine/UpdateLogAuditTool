using System.Net;
using Microsoft.SharePoint.Client;
using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Helpers;

public sealed class ExceptionHelper : IExceptionHelper
{
    private readonly ILogHelper _logHelper;

    public ExceptionHelper(ILogHelper logHelper)
    {
        _logHelper = logHelper;
    }

    public ExceptionHandlingResult Handle(Exception exception, string context)
    {
        var severity = Classify(exception);
        var message = severity == ExceptionSeverity.Recoverable
            ? $"检测到可恢复异常：{exception.Message}"
            : $"检测到不可恢复异常：{exception.Message}";

        _logHelper.LogError($"{context} 失败。{message}", exception, nameof(ExceptionHelper));

        return new ExceptionHandlingResult
        {
            Severity = severity,
            Context = context,
            Message = message,
            Exception = exception,
            OccurredAt = DateTime.Now
        };
    }

    public Exception CreateWrappedException(Exception exception, string context)
    {
        var result = Handle(exception, context);
        return result.Severity == ExceptionSeverity.Recoverable
            ? new InvalidOperationException($"{context} 发生可恢复异常，请稍后重试。", exception)
            : new UnauthorizedAccessException($"{context} 失败，当前账号权限不足或访问被拒绝。", exception);
    }

    private static ExceptionSeverity Classify(Exception exception)
    {
        if (IsPermissionException(exception))
        {
            return ExceptionSeverity.NonRecoverable;
        }

        if (exception is WebException or HttpRequestException or TimeoutException or TaskCanceledException)
        {
            return ExceptionSeverity.Recoverable;
        }

        if (exception is WindowsCredentialNotFoundException or WindowsCredentialInvalidException)
        {
            return ExceptionSeverity.Recoverable;
        }

        if (exception is ClientRequestException && ContainsAny(exception.Message, "credential", "credentials", "凭据", "network", "timeout", "远程服务器"))
        {
            return ExceptionSeverity.Recoverable;
        }

        if (ContainsAny(exception.Message, "401", "invalid credential", "credentials", "凭据无效", "网络", "network", "timeout", "temporarily", "暂时"))
        {
            return ExceptionSeverity.Recoverable;
        }

        return ExceptionSeverity.NonRecoverable;
    }

    private static bool IsPermissionException(Exception exception)
    {
        return exception is UnauthorizedAccessException
            || exception is ServerUnauthorizedAccessException
            || ContainsAny(exception.Message, "403", "forbidden", "access denied", "权限不足", "拒绝访问");
    }

    private static bool ContainsAny(string input, params string[] keywords)
    {
        return keywords.Any(keyword => input.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }
}
