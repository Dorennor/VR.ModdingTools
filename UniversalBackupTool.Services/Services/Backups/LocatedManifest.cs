using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.Service.Services.Backups
{
    internal record LocatedManifest(string Directory, BackupManifest Manifest);
}