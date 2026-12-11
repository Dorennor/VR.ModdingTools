namespace UniversalBackupTool.Model.Models.Backups
{
    /// <summary>
    /// backup-info.json inside an app data backup; Restore accepts only zips that have it.
    /// </summary>
    public record AppDataBackupInfo(string Application, string? Version, DateTime CreatedAt, string Machine);
}