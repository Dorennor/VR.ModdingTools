using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.Model.Models.Snapshots
{
    /// <summary>
    /// The files of the newest complete Changed game files, New game files and Game configs backups that are still in the game folder,
    /// each with what the purge does with it, and the folders it removes when they end up empty.
    /// </summary>
    /// <param name="RootPath">The game folder.</param>
    /// <param name="Backups">The backups the files were taken from (newest complete Changed game files, New game files and Game configs).</param>
    /// <param name="Files">Tracked files that exist in the game folder, sorted by path.</param>
    /// <param name="Folders">Folders recorded in the backups that are not in the vanilla snapshot, deepest first; removed when empty.</param>
    /// <param name="FilesAlreadyGone">Tracked files that no longer exist in the game folder.</param>
    public record TrackedPurgePlan(
        string RootPath,
        IReadOnlyList<LocatedBackupManifest> Backups,
        IReadOnlyList<TrackedFile> Files,
        IReadOnlyList<string> Folders,
        int FilesAlreadyGone)
    {
        public IEnumerable<TrackedFile> ToRemove => this.Files.Where(file => file.Status == TrackedFileStatus.Remove);

        public int Count(TrackedFileStatus status) => this.Files.Count(file => file.Status == status);

        public bool HasBackups => this.Backups.Count > 0;
    }
}