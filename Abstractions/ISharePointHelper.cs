using UpdateLogAuditTool.Models;

namespace UpdateLogAuditTool.Abstractions;

public interface ISharePointHelper
{
    IReadOnlyList<SharePointLogFileInfo> GetLogFiles(string folderPath);

    string ReadLogContent(string filePath);

    bool CheckPermission(string folderPath, string permissionType);

    void UploadFile(string folderPath, string fileName, Stream contentStream, bool overwrite = true);

    void ValidateWindowsCredential();
}
