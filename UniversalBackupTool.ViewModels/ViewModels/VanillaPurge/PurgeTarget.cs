using UniversalBackupTool.Model.Models.Profiles;
using UniversalBackupTool.Model.Models.Snapshots;

namespace UniversalBackupTool.ViewModel.ViewModels.VanillaPurge
{
    internal record PurgeTarget(BackupProfile Profile, string RootPath, SnapshotData Snapshot);
}