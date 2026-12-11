namespace UniversalBackupTool.Service.Services.Backups
{
    internal enum FileOutcome
    {
        Written,

        /// <summary>
        /// An empty folder entry: part of the archive, but not a file.
        /// </summary>
        Folder,

        Missing,

        /// <summary>
        /// The file could not be opened, so the archive has no entry for it yet.
        /// </summary>
        Locked,

        /// <summary>
        /// Reading stopped halfway, so the archive holds a partial entry that only Continue Backup can replace.
        /// </summary>
        Failed
    }
}