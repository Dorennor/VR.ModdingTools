namespace UniversalBackupTool.Model.Models.Backups
{
    public enum AppDataBackupOutcome
    {
        Disabled,

        /// <summary>
        /// Neither a backup destination nor an app data backup folder is set (a fresh install).
        /// </summary>
        NoFolder,

        NotDue,
        Unchanged,
        Created
    }
}