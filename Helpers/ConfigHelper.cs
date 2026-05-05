using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Helpers;

public sealed class ConfigHelper : IConfigHelper
{
    private const string ConfigFileName = "AuditToolConfig.config.json";
    private const string ResourceFolderName = "resources";

    private readonly string _configPath;
    private AuditToolConfig? _config;
    private JObject? _configRoot;

    public ConfigHelper(string? configPath = null)
    {
        _configPath = ResolveConfigPath(configPath);
    }

    public string ConfigPath => _configPath;

    public AuditToolConfig GetConfig()
    {
        return LoadConfiguration();
    }

    public AuditToolConfig LoadConfiguration(bool forceReload = false)
    {
        if (!forceReload && ShouldReloadConfiguration())
        {
            forceReload = true;
        }

        if (!forceReload && _config is not null)
        {
            return _config;
        }

        if (!File.Exists(_configPath))
        {
            throw new FileNotFoundException($"未找到配置文件：{_configPath}");
        }

        var json = File.ReadAllText(_configPath);
        var config = JsonConvert.DeserializeObject<AuditToolConfig>(json);

        if (config is null)
        {
            throw new InvalidOperationException("配置文件内容无效，无法反序列化为 AuditToolConfig。");
        }

        _config = config;
        _configRoot = JObject.Parse(json);
        _lastWriteTime = File.GetLastWriteTimeUtc(_configPath);
        return _config;
    }

    public T? GetValue<T>(string key, T? defaultValue = default)
    {
        LoadConfiguration();
        var token = FindToken(key);
        return token is null ? defaultValue : token.ToObject<T>();
    }

    public IReadOnlyList<SharePointLocationConfig> GetSharePointLocations()
    {
        return GetConfig().SharePointLocations;
    }

    public SharePointLocationConfig? GetSharePointLocation(string ownerName)
    {
        return GetSharePointLocations()
            .FirstOrDefault(item => string.Equals(item.OwnerName, ownerName, StringComparison.OrdinalIgnoreCase));
    }

    public bool UseWindowsCredential()
    {
        return GetConfig().WindowsCredential.UseWindowsCredential;
    }

    public string GetWindowsCredentialName()
    {
        return GetConfig().WindowsCredential.WindowsCredentialName;
    }

    private DateTime _lastWriteTime;

    private bool ShouldReloadConfiguration()
    {
        if (_config is null || !File.Exists(_configPath))
        {
            return true;
        }

        var config = _config;
        if (!config.ApplicationOptions.ConfigAutoReload)
        {
            return false;
        }

        return File.GetLastWriteTimeUtc(_configPath) > _lastWriteTime;
    }

    private JToken? FindToken(string key)
    {
        if (_configRoot is null)
        {
            return null;
        }

        JToken? current = _configRoot;
        foreach (var segment in key.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (current is not JObject currentObject)
            {
                return null;
            }

            current = currentObject.Properties()
                .FirstOrDefault(property => string.Equals(property.Name, segment, StringComparison.OrdinalIgnoreCase))
                ?.Value;

            if (current is null)
            {
                return null;
            }
        }

        return current;
    }

    private static string ResolveConfigPath(string? configPath)
    {
        if (!string.IsNullOrWhiteSpace(configPath))
        {
            return Path.GetFullPath(configPath);
        }

        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, ResourceFolderName, ConfigFileName),
            Path.Combine(Directory.GetCurrentDirectory(), ResourceFolderName, ConfigFileName),
            Path.Combine(Environment.CurrentDirectory, ResourceFolderName, ConfigFileName)
        };

        var resolvedPath = candidates.FirstOrDefault(File.Exists);
        return resolvedPath ?? candidates[0];
    }
}
