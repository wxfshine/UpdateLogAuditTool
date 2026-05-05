using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Abstractions;

public interface IExceptionHelper
{
    ExceptionHandlingResult Handle(Exception exception, string context);

    Exception CreateWrappedException(Exception exception, string context);
}
