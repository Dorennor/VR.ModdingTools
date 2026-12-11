using UniversalBackupTool.Model.Models.Snapshots;

namespace UniversalBackupTool.ViewModel.ViewModels.VanillaPurge
{
    /// <summary>
    /// Entries not in the baseline snapshot, and the folders not in it (removed by Purge once they are empty).
    /// </summary>
    /// <param name="Relocated">Files among <paramref name="Files"/> with the content of a vanilla file, keyed by path.</param>
    internal record PurgePlan(List<FileMetadata> Files, List<string> Folders, Dictionary<string, RelocatedFile> Relocated)
    {
        public bool IsEmpty => this.Files.Count == 0 && this.Folders.Count == 0;

        /// <summary>
        /// Vanilla files at another path, which Purge moves back instead of deleting.
        /// </summary>
        public int MovedCount => this.Relocated.Values.Count(file => file.OriginalMissing);
    }
}