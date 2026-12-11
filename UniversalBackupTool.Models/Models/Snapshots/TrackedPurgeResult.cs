namespace UniversalBackupTool.Model.Models.Snapshots
{
    /// <param name="FilesDeleted">Files removed from the game folder.</param>
    /// <param name="SafetyBackupPath">Archive with the removed files, or null when nothing was removed.</param>
    /// <param name="FoldersRemoved">Folders that were empty afterwards and were removed.</param>
    /// <param name="FoldersKept">Folders that still hold something (or could not be removed) and were kept.</param>
    /// <param name="FilesKept">Files planned for removal that were kept: changed since the preview, in use or access denied.</param>
    public record TrackedPurgeResult(TrackedPurgePlan Plan, int FilesDeleted, string? SafetyBackupPath, int FoldersRemoved, int FoldersKept, IReadOnlyList<string> FilesKept);
}