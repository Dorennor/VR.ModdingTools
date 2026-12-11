using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.Service.Services.Backups
{
    internal record ArchivePlan(
        UnitPlan Unit,
        List<FileFingerprint> Files,
        List<DirectoryFingerprint> Directories,
        BackupManifestUnit? PreviousUnit,
        string ArchiveRelativePath,
        string FinalArchivePath,
        string ArchiveRootRelativePath,
        bool IsPreviousReuse);
}