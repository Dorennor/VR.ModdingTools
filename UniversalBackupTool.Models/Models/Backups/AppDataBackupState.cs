namespace UniversalBackupTool.Model.Models.Backups
{
    /// <param name="LastBackupAt">Local time of the last successful app data backup, manual or automatic.</param>
    /// <param name="LastFingerprint">SHA-256 of the data that backup contained.</param>
    public record AppDataBackupState(DateTime? LastBackupAt, string? LastFingerprint)
    {
        public static AppDataBackupState Empty { get; } = new(null, null);
    }
}