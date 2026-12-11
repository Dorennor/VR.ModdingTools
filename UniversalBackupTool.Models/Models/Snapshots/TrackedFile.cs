namespace UniversalBackupTool.Model.Models.Snapshots
{
    /// <param name="RelativePath">Path relative to the game folder, '/' separated.</param>
    /// <param name="Length">Size when the plan was made; the purge skips a file whose size or time changed since.</param>
    /// <param name="LastWriteTimeUtc">Last write time when the plan was made.</param>
    public record TrackedFile(string RelativePath, TrackedFileStatus Status, long Length, DateTime LastWriteTimeUtc);
}