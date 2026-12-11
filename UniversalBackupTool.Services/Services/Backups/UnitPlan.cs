using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.Service.Services.Backups
{
    internal record UnitPlan(BackupManifestUnit Manifest, List<ArchiveFileItem> Files);
}