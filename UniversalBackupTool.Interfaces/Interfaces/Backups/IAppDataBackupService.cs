using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Settings;

namespace UniversalBackupTool.Interface.Interfaces.Backups
{
    /// <summary>
    /// Zip backups of the tool's own data: settings.json, profiles.json and the vanilla snapshots. Logs, safety backups and
    /// the paused backup job are left out.
    /// </summary>
    public interface IAppDataBackupService
    {
        Task<AppDataBackupState> LoadStateAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Writes a new backup into <see cref="AppSettings.EffectiveAppDataBackupPath"/>, deletes the oldest ones beyond
        /// <see cref="AppSettings.AppDataBackupKeepCount"/> and remembers when and what was backed up.
        /// </summary>
        Task<AppDataBackupResult> BackupNowAsync(AppSettings settings, CancellationToken cancellationToken = default);

        /// <summary>
        /// The startup backup: only when it is switched on, the last backup is at least
        /// <see cref="AppSettings.AppDataBackupIntervalDays"/> old and the data changed since then.
        /// </summary>
        Task<AppDataBackupResult> BackupIfDueAsync(AppSettings settings, CancellationToken cancellationToken = default);

        /// <summary>
        /// A file name such as UniversalBackupTool-data-2026-12-11_14-30-00.zip for the current time.
        /// </summary>
        string GetDefaultArchiveName();

        /// <summary>
        /// Writes the data as one zip to a file the user chose, to move it to another PC or keep it apart. Unlike
        /// <see cref="BackupNowAsync"/> it neither prunes nor changes the automatic backup schedule.
        /// </summary>
        Task ExportAsync(string archivePath, CancellationToken cancellationToken = default);

        /// <summary>
        /// Replaces the current data with that of a backup or export zip. The current data is first saved as a safety backup, whose path is
        /// returned. The application must restart afterwards, as the pages keep the data they loaded.
        /// </summary>
        Task<string?> ImportAsync(string archivePath, CancellationToken cancellationToken = default);
    }
}