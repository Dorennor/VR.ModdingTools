namespace UniversalBackupTool.Model.Models.Storage
{
    public class AppStoragePaths
    {
        public AppStoragePaths(string baseDirectory)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

            this.BaseDirectory = baseDirectory;
        }

        public string BaseDirectory { get; }

        public string SettingsFilePath => Path.Combine(this.BaseDirectory, "settings.json");

        public string ProfilesFilePath => Path.Combine(this.BaseDirectory, "profiles.json");

        public string LogsDirectory => Path.Combine(this.BaseDirectory, "Logs");

        public string TempDirectory => Path.Combine(this.BaseDirectory, "Temp");

        public string SafetyBackupsDirectory => Path.Combine(this.BaseDirectory, "SafetyBackups");

        public string SnapshotsDirectory => Path.Combine(this.BaseDirectory, "Snapshots");

        public string ActiveBackupJobFilePath => Path.Combine(this.TempDirectory, "active_backup_job.json");

        /// <summary>
        /// When the tool's own data was last backed up and its fingerprint. Kept apart from settings.json, which is part of
        /// that data: storing the time there would change the fingerprint on every backup.
        /// </summary>
        public string AppDataBackupStateFilePath => Path.Combine(this.BaseDirectory, "app_data_backup.json");
    }
}