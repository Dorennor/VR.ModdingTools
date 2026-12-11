namespace UniversalBackupTool.Service.Services.Backups
{
    /// <summary>
    /// Which differences from the vanilla snapshot a game folder component takes.
    /// </summary>
    internal enum GameFolderScope
    {
        /// <summary>
        /// Real files the snapshot does not list (the purge preview's list). Links are left out.
        /// </summary>
        Configs,

        /// <summary>
        /// Configs plus every linked entry (Vortex deployments, also links placed over vanilla files), archived with
        /// their real content. Judged by metadata only: no file is read, so a reinstall that gives every vanilla file
        /// a new timestamp costs nothing.
        /// </summary>
        Additions,

        /// <summary>
        /// Additions plus vanilla files whose content differs from the snapshot. Vanilla files with a new timestamp but
        /// the same size are hashed once; identical ones get their new timestamp recorded in the snapshot.
        /// </summary>
        Changes
    }
}