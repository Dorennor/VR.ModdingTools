using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.Service.Services.Backups
{
    internal record FailedArchiveGroup(string ArchivePath, List<FailedBackupFile> Files);
}