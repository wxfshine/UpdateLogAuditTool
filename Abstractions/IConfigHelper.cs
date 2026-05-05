using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Abstractions;

public interface IConfigHelper
{
    string ConfigPath { get; }

    AuditToolConfig GetConfig();

    AuditToolConfig LoadConfiguration(bool forceReload = false);

    T? GetValue<T>(string key, T? defaultValue = default);

    IReadOnlyList<SharePointLocationConfig> GetSharePointLocations();

    SharePointLocationConfig? GetSharePointLocation(string ownerName);

    bool UseWindowsCredential();

    string GetWindowsCredentialName();
}
