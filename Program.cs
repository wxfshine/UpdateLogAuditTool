using UpdateLogAuditTool.DataAccess;
using UpdateLogAuditTool.Helpers;

var configHelper = new ConfigHelper();
var logHelper = new LogHelper(configHelper);
var exceptionHelper = new ExceptionHelper(logHelper);
var encryptionHelper = new EncryptionHelper(configHelper);
var sharePointHelper = new SharePointHelper(configHelper, logHelper, exceptionHelper);

try
{
    var config = configHelper.GetConfig();
    logHelper.LogInformation("UpdateLogAuditTool 启动完成。", nameof(Program));

    Console.WriteLine("UpdateLogAuditTool 基础支撑层与数据访问层已初始化。");
    Console.WriteLine($"已加载 SharePoint 地址数量：{config.SharePointLocations.Count}");
    Console.WriteLine($"Windows 凭据名称：{configHelper.GetWindowsCredentialName()}");
    Console.WriteLine($"日志 SHA256 示例：{encryptionHelper.ComputeSha256Hash("startup")}");
}
catch (Exception exception)
{
    exceptionHelper.Handle(exception, "程序初始化");
    Console.Error.WriteLine(exception.Message);
}
