namespace UpdateLogAuditTool.Models;

public sealed class WindowsCredentialNotFoundException : Exception
{
    public WindowsCredentialNotFoundException(string credentialName)
        : base($"未找到名称为 {credentialName} 的 Windows 凭据。")
    {
        CredentialName = credentialName;
    }

    public string CredentialName { get; }
}

public sealed class WindowsCredentialInvalidException : Exception
{
    public WindowsCredentialInvalidException(string credentialName)
        : base($"Windows 凭据 {credentialName} 无效，用户名或密码为空。")
    {
        CredentialName = credentialName;
    }

    public string CredentialName { get; }
}
