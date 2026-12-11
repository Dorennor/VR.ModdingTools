namespace UniversalBackupTool.Model.Models.Snapshots
{
    /// <summary>
    /// What the tracked-files purge does with one file listed in the game's backups.
    /// </summary>
    public enum TrackedFileStatus
    {
        /// <summary>
        /// Still exactly the file from the backup (same SHA-256): it is ours and is removed.
        /// </summary>
        Remove,

        /// <summary>
        /// Its content differs from the backup (most likely a game update replaced it): kept.
        /// </summary>
        ChangedSinceBackup,

        /// <summary>
        /// Part of the vanilla snapshot: an original game file a mod had overwritten. Kept; a game update or a file
        /// verification restores it.
        /// </summary>
        OriginalGameFile,

        /// <summary>
        /// A hardlink, symlink or folder link: a Vortex deployment. Kept; Vortex's own Purge removes it.
        /// </summary>
        VortexLink,

        /// <summary>
        /// The backup has no content hash for it, or it cannot be read now (in use, access denied): kept.
        /// </summary>
        CannotVerify
    }
}