using System.Security.Cryptography;
using System.Text;
using UpdateLogAuditTool.Abstractions;
using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Helpers;

public sealed class EncryptionHelper : IEncryptionHelper
{
    private readonly EncryptionOptions _encryptionOptions;

    public EncryptionHelper(ConfigHelper configHelper)
    {
        _encryptionOptions = configHelper.GetConfig().Encryption;
    }

    public string EncryptEmailPassword(string plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
        {
            return string.Empty;
        }

        using var aes = CreateAes();
        using var encryptor = aes.CreateEncryptor();
        var inputBytes = Encoding.UTF8.GetBytes(plainText);
        var encryptedBytes = encryptor.TransformFinalBlock(inputBytes, 0, inputBytes.Length);
        return Convert.ToBase64String(encryptedBytes);
    }

    public string DecryptEmailPassword(string cipherText)
    {
        if (string.IsNullOrWhiteSpace(cipherText))
        {
            return string.Empty;
        }

        using var aes = CreateAes();
        using var decryptor = aes.CreateDecryptor();
        var encryptedBytes = Convert.FromBase64String(cipherText);
        var plainBytes = decryptor.TransformFinalBlock(encryptedBytes, 0, encryptedBytes.Length);
        return Encoding.UTF8.GetString(plainBytes);
    }

    public string ComputeSha256Hash(string content)
    {
        var input = content ?? string.Empty;
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hashBytes);
    }

    private Aes CreateAes()
    {
        if (string.IsNullOrWhiteSpace(_encryptionOptions.Key) || string.IsNullOrWhiteSpace(_encryptionOptions.IV))
        {
            throw new InvalidOperationException("AES 密钥或 IV 未在配置文件中设置。");
        }

        var aes = Aes.Create();
        aes.Key = SHA256.HashData(Encoding.UTF8.GetBytes(_encryptionOptions.Key));
        aes.IV = SHA256.HashData(Encoding.UTF8.GetBytes(_encryptionOptions.IV))[..16];
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        return aes;
    }
}
