using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.SharePoint.Client;
using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Helpers;
using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.DataAccess;

public sealed class SharePointHelper : ISharePointHelper
{
    private readonly IConfigHelper _configHelper;
    private readonly ILogHelper _logHelper;
    private readonly IExceptionHelper _exceptionHelper;
    private ICredentials? _cachedCredentials;

    public SharePointHelper(IConfigHelper configHelper, ILogHelper logHelper, IExceptionHelper exceptionHelper)
    {
        _configHelper = configHelper;
        _logHelper = logHelper;
        _exceptionHelper = exceptionHelper;
    }

    public IReadOnlyList<SharePointLogFileInfo> GetLogFiles(string folderPath)
    {
        try
        {
            var target = ResolveTarget(folderPath);
            using var context = CreateClientContext(target.Location.SiteUrl);
            var folder = context.Web.GetFolderByServerRelativeUrl(target.ServerRelativePath);
            context.Load(folder);
            context.Load(folder.Files, files => files.Include(
                file => file.Name,
                file => file.ServerRelativeUrl,
                file => file.Length,
                file => file.TimeLastModified));
            context.ExecuteQuery();

            var result = folder.Files
                .Select(file => new SharePointLogFileInfo
                {
                    Name = file.Name,
                    ServerRelativeUrl = file.ServerRelativeUrl,
                    Length = file.Length,
                    TimeLastModified = file.TimeLastModified
                })
                .OrderByDescending(file => file.TimeLastModified)
                .ToList();

            _logHelper.LogAudit("GetLogFiles", $"Folder={target.ServerRelativePath}; Count={result.Count}", source: nameof(SharePointHelper));
            return result;
        }
        catch (Exception exception)
        {
            throw _exceptionHelper.CreateWrappedException(exception, $"获取 SharePoint 日志文件列表[{folderPath}]");
        }
    }

    public void UploadFile(string folderPath, string fileName, Stream contentStream, bool overwrite = true)
    {
        try
        {
            var target = ResolveTarget(folderPath);
            using var context = CreateClientContext(target.Location.SiteUrl);
            var folder = context.Web.GetFolderByServerRelativeUrl(target.ServerRelativePath);
            context.Load(folder);
            context.ExecuteQuery();

            using var memoryStream = new MemoryStream();
            contentStream.CopyTo(memoryStream);

            var creationInfo = new FileCreationInformation
            {
                Content = memoryStream.ToArray(),
                Overwrite = overwrite,
                Url = fileName
            };

            folder.Files.Add(creationInfo);
            context.ExecuteQuery();

            _logHelper.LogAudit("UploadFile", $"Folder={target.ServerRelativePath}; FileName={fileName}", source: nameof(SharePointHelper));
        }
        catch (Exception exception)
        {
            throw _exceptionHelper.CreateWrappedException(exception, $"上传 SharePoint 审计结果[{folderPath}/{fileName}]");
        }
    }

    public void ValidateWindowsCredential()
    {
        try
        {
            _ = ResolveCredentials();
        }
        catch (Exception exception)
        {
            throw _exceptionHelper.CreateWrappedException(exception, "校验 Windows 凭据");
        }
    }

    public string ReadLogContent(string filePath)
    {
        try
        {
            var target = ResolveTarget(filePath);
            using var context = CreateClientContext(target.Location.SiteUrl);
            var file = context.Web.GetFileByServerRelativeUrl(target.ServerRelativePath);
            var streamResult = file.OpenBinaryStream();
            context.Load(file, currentFile => currentFile.Name, currentFile => currentFile.ServerRelativeUrl);
            context.ExecuteQuery();

            using var reader = new StreamReader(streamResult.Value, Encoding.UTF8, true);
            var content = reader.ReadToEnd();

            _logHelper.LogAudit("ReadLogContent", $"File={target.ServerRelativePath}", source: nameof(SharePointHelper));
            return content;
        }
        catch (Exception exception)
        {
            throw _exceptionHelper.CreateWrappedException(exception, $"读取 SharePoint 日志内容[{filePath}]");
        }
    }

    public bool CheckPermission(string folderPath, string permissionType)
    {
        try
        {
            var target = ResolveTarget(folderPath);
            using var context = CreateClientContext(target.Location.SiteUrl);
            var folder = context.Web.GetFolderByServerRelativeUrl(target.ServerRelativePath);
            var listItem = folder.ListItemAllFields;
            context.Load(listItem, item => item.EffectiveBasePermissions);
            context.ExecuteQuery();

            var permissionKind = MapPermission(permissionType);
            var hasPermission = listItem.EffectiveBasePermissions.Has(permissionKind);

            _logHelper.LogAudit(
                "CheckPermission",
                $"Folder={target.ServerRelativePath}; Permission={permissionType}; Result={hasPermission}",
                source: nameof(SharePointHelper));

            return hasPermission;
        }
        catch (Exception exception)
        {
            throw _exceptionHelper.CreateWrappedException(exception, $"校验 SharePoint 权限[{folderPath}]");
        }
    }

    private ClientContext CreateClientContext(string siteUrl)
    {
        ValidateHttps(siteUrl);

        var context = new ClientContext(siteUrl)
        {
            Credentials = ResolveCredentials()
        };

        context.ExecutingWebRequest += (_, args) =>
        {
            args.WebRequestExecutor.WebRequest.PreAuthenticate = true;
            args.WebRequestExecutor.WebRequest.Credentials = ResolveCredentials();
        };

        return context;
    }

    private ICredentials ResolveCredentials()
    {
        var config = _configHelper.GetConfig();

        if (_cachedCredentials is not null)
        {
            return _cachedCredentials;
        }

        if (!config.WindowsCredential.UseWindowsCredential)
        {
            _cachedCredentials = CredentialCache.DefaultNetworkCredentials;
            return _cachedCredentials;
        }

        var credentialName = config.WindowsCredential.WindowsCredentialName;
        if (string.IsNullOrWhiteSpace(credentialName))
        {
            throw new WindowsCredentialNotFoundException("<empty>");
        }

        var credential = WindowsCredentialReader.Read(credentialName);
        if (string.IsNullOrWhiteSpace(credential.UserName) || string.IsNullOrWhiteSpace(credential.Password))
        {
            throw new WindowsCredentialInvalidException(credentialName);
        }

        _cachedCredentials = credential.ToNetworkCredential();
        return _cachedCredentials;
    }

    private ResolvedSharePointTarget ResolveTarget(string inputPath)
    {
        var config = _configHelper.GetConfig();

        if (string.IsNullOrWhiteSpace(inputPath))
        {
            throw new ArgumentException("SharePoint 路径不能为空。", nameof(inputPath));
        }

        var matchedByOwner = config.SharePointLocations.FirstOrDefault(location =>
            string.Equals(location.OwnerName, inputPath, StringComparison.OrdinalIgnoreCase));

        if (matchedByOwner is not null)
        {
            return new ResolvedSharePointTarget(matchedByOwner, NormalizeServerRelativePath(matchedByOwner.SiteUrl, matchedByOwner.LogFolderPath));
        }

        if (Uri.TryCreate(inputPath, UriKind.Absolute, out var absoluteUri))
        {
            ValidateHttps(absoluteUri.ToString());
            var matchedLocation = config.SharePointLocations.FirstOrDefault(location =>
                inputPath.StartsWith(location.SiteUrl, StringComparison.OrdinalIgnoreCase))
                ?? config.SharePointLocations.FirstOrDefault(location =>
                    Uri.TryCreate(location.SiteUrl, UriKind.Absolute, out var siteUri)
                    && string.Equals(siteUri.Host, absoluteUri.Host, StringComparison.OrdinalIgnoreCase));

            if (matchedLocation is null)
            {
                throw new InvalidOperationException($"未在配置中找到与路径匹配的 SharePoint 站点：{inputPath}");
            }

            return new ResolvedSharePointTarget(matchedLocation, absoluteUri.AbsolutePath);
        }

        var relativeMatch = config.SharePointLocations.FirstOrDefault(location =>
            string.Equals(NormalizeServerRelativePath(location.SiteUrl, location.LogFolderPath), NormalizeServerRelativePath(location.SiteUrl, inputPath), StringComparison.OrdinalIgnoreCase)
            || NormalizeServerRelativePath(location.SiteUrl, inputPath).StartsWith(NormalizeServerRelativePath(location.SiteUrl, location.LogFolderPath), StringComparison.OrdinalIgnoreCase));

        if (relativeMatch is null)
        {
            throw new InvalidOperationException($"未在配置中找到与路径匹配的 SharePoint 目录：{inputPath}");
        }

        return new ResolvedSharePointTarget(relativeMatch, NormalizeServerRelativePath(relativeMatch.SiteUrl, inputPath));
    }

    private static string NormalizeServerRelativePath(string siteUrl, string path)
    {
        if (Uri.TryCreate(path, UriKind.Absolute, out var absoluteUri))
        {
            return absoluteUri.AbsolutePath;
        }

        var siteUri = new Uri(siteUrl);
        var siteBasePath = siteUri.AbsolutePath.TrimEnd('/');
        var trimmedPath = path.Trim();

        if (trimmedPath.StartsWith('/'))
        {
            return trimmedPath;
        }

        return string.IsNullOrWhiteSpace(siteBasePath)
            ? $"/{trimmedPath.TrimStart('/')}"
            : $"{siteBasePath}/{trimmedPath.TrimStart('/')}";
    }

    private static PermissionKind MapPermission(string permissionType)
    {
        return permissionType.Trim().ToLowerInvariant() switch
        {
            "read" or "view" => PermissionKind.ViewListItems,
            "open" => PermissionKind.Open,
            "add" or "create" => PermissionKind.AddListItems,
            "edit" or "update" or "write" => PermissionKind.EditListItems,
            "delete" => PermissionKind.DeleteListItems,
            "approve" => PermissionKind.ApproveItems,
            "fullcontrol" or "fullmask" or "admin" => PermissionKind.FullMask,
            _ => throw new ArgumentOutOfRangeException(nameof(permissionType), $"不支持的权限类型：{permissionType}")
        };
    }

    private static void ValidateHttps(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"SharePoint 地址必须使用 HTTPS：{url}");
        }
    }

    private sealed record ResolvedSharePointTarget(SharePointLocationConfig Location, string ServerRelativePath);
}

internal static class WindowsCredentialReader
{
    private const int GenericCredentialType = 1;
    private const int DomainPasswordCredentialType = 2;

    public static WindowsCredentialInfo Read(string targetName)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows 凭据读取仅支持 Windows 平台。");
        }

        IntPtr credentialPointer = IntPtr.Zero;
        try
        {
            if (!CredRead(targetName, GenericCredentialType, 0, out credentialPointer)
                && !CredRead(targetName, DomainPasswordCredentialType, 0, out credentialPointer))
            {
                throw new WindowsCredentialNotFoundException(targetName);
            }

            var nativeCredential = Marshal.PtrToStructure<NativeCredential>(credentialPointer);
            var password = nativeCredential.CredentialBlobSize > 0
                ? Marshal.PtrToStringUni(nativeCredential.CredentialBlob, (int)nativeCredential.CredentialBlobSize / 2) ?? string.Empty
                : string.Empty;

            var userName = nativeCredential.UserName ?? string.Empty;
            var domain = default(string);
            if (userName.Contains('\\'))
            {
                var parts = userName.Split('\\', 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2)
                {
                    domain = parts[0];
                    userName = parts[1];
                }
            }

            return new WindowsCredentialInfo
            {
                UserName = userName,
                Password = password,
                Domain = domain
            };
        }
        finally
        {
            if (credentialPointer != IntPtr.Zero)
            {
                CredFree(credentialPointer);
            }
        }
    }

    [DllImport("advapi32", CharSet = CharSet.Unicode, EntryPoint = "CredReadW", SetLastError = true)]
    private static extern bool CredRead(string target, int type, int reservedFlag, out IntPtr credentialPtr);

    [DllImport("advapi32", SetLastError = true)]
    private static extern void CredFree(IntPtr credentialPtr);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public int Flags;
        public int Type;
        public string? TargetName;
        public string? Comment;
        public long LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }
}
