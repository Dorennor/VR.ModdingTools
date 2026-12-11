namespace UniversalBackupTool.Model.Models.Backups
{
    /// <param name="ArchivePath">The new zip when <paramref name="Outcome"/> is Created.</param>
    /// <param name="RemovedArchives">Old zips deleted to keep the configured number of backups.</param>
    public record AppDataBackupResult(AppDataBackupOutcome Outcome, string? ArchivePath, IReadOnlyList<string> RemovedArchives, DateTime? LastBackupAt);
}