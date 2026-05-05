namespace UpdateLogAuditTool.Abstractions;

public interface IEncryptionHelper
{
    string EncryptEmailPassword(string plainText);

    string DecryptEmailPassword(string cipherText);

    string ComputeSha256Hash(string content);
}
