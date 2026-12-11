using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.ViewModel.ViewModels.Restore
{
    /// <summary>
    /// One dated backup folder in the Restore page's list.
    /// </summary>
    public record RestoreBackupItem(string Folder, BackupManifest Manifest)
    {
        public string CreatedText => $"{this.Manifest.CreatedAt:g}";

        public string PartsText
        {
            get
            {
                if (this.Manifest.Units.Count == 1)
                    return "1 part";

                return $"{this.Manifest.Units.Count:N0} parts";
            }
        }
    }
}