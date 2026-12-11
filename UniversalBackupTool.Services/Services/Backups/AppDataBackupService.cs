using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using UniversalBackupTool.Interface.Interfaces.Backups;
using UniversalBackupTool.Interface.Interfaces.Storage;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Model.Models.Storage;

namespace UniversalBackupTool.Service.Services.Backups
{
    public class AppDataBackupService : IAppDataBackupService
    {
        public const string ArchivePrefix = "UniversalBackupTool-data-";
        public const string InfoEntryName = "backup-info.json";
        public const string ApplicationName = "Universal Backup Tool";

        private const string SettingsEntryName = "settings.json";
        private const string ProfilesEntryName = "profiles.json";
        private const string SnapshotsEntryFolder = "Snapshots/";

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private readonly IAppStoragePathsProvider storagePathsProvider;
        private readonly ISafetyBackupService safetyBackupService;
        private readonly TimeProvider timeProvider;

        public AppDataBackupService(IAppStoragePathsProvider storagePathsProvider, ISafetyBackupService safetyBackupService, TimeProvider timeProvider)
        {
            this.storagePathsProvider = storagePathsProvider ?? throw new ArgumentNullException(nameof(storagePathsProvider));
            this.safetyBackupService = safetyBackupService ?? throw new ArgumentNullException(nameof(safetyBackupService));
            this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        }

        public async Task<AppDataBackupState> LoadStateAsync(CancellationToken cancellationToken = default)
        {
            var path = this.storagePathsProvider.GetPaths().AppDataBackupStateFilePath;

            if (!File.Exists(path))
                return AppDataBackupState.Empty;

            try
            {
                await using var stream = File.OpenRead(path);

                return await JsonSerializer.DeserializeAsync<AppDataBackupState>(stream, JsonOptions, cancellationToken) ?? AppDataBackupState.Empty;
            }
            catch (JsonException)
            {
                return AppDataBackupState.Empty;
            }
        }

        public async Task<AppDataBackupResult> BackupNowAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(settings);

            var files = this.GetDataFiles();
            var fingerprint = await Task.Run(() => ComputeFingerprint(files, cancellationToken), cancellationToken);

            return await this.CreateBackupAsync(settings, files, fingerprint, cancellationToken);
        }

        public async Task<AppDataBackupResult> BackupIfDueAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(settings);

            var state = await this.LoadStateAsync(cancellationToken);

            if (!settings.AutoAppDataBackup)
                return new(AppDataBackupOutcome.Disabled, null, [], state.LastBackupAt);

            if (string.IsNullOrWhiteSpace(settings.EffectiveAppDataBackupPath))
                return new(AppDataBackupOutcome.NoFolder, null, [], state.LastBackupAt);

            var interval = TimeSpan.FromDays(Math.Max(1, settings.AppDataBackupIntervalDays));

            if (state.LastBackupAt is DateTime last && this.Now - last < interval)
                return new(AppDataBackupOutcome.NotDue, null, [], last);

            var files = this.GetDataFiles();
            var fingerprint = await Task.Run(() => ComputeFingerprint(files, cancellationToken), cancellationToken);

            if (state.LastBackupAt is not null && string.Equals(fingerprint, state.LastFingerprint, StringComparison.Ordinal))
                return new(AppDataBackupOutcome.Unchanged, null, [], state.LastBackupAt);

            return await this.CreateBackupAsync(settings, files, fingerprint, cancellationToken);
        }

        public string GetDefaultArchiveName() => GetDefaultArchiveName(this.Now);

        public async Task ExportAsync(string archivePath, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);

            var directory = Path.GetDirectoryName(Path.GetFullPath(archivePath));

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            await WriteArchiveFileAsync(this.GetDataFiles(), archivePath, this.Now, cancellationToken);
        }

        public async Task<string?> ImportAsync(string archivePath, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);

            if (!File.Exists(archivePath))
                throw new FileNotFoundException("The app data backup does not exist.", archivePath);

            var paths = this.storagePathsProvider.GetPaths();
            var extractDirectory = Path.Combine(paths.TempDirectory, $"AppDataRestore_{Guid.NewGuid():N}");

            try
            {
                // Unpack completely before touching the current data, so a damaged zip changes nothing.
                await Task.Run(() => ExtractBackup(archivePath, extractDirectory, cancellationToken), cancellationToken);

                var safetyBackupPath = await this.safetyBackupService.CreateSafetyBackupAsync(this.GetDataFiles(), "AppData", "App data", cancellationToken);

                ReplaceData(paths, extractDirectory);

                return safetyBackupPath;
            }
            finally
            {
                if (Directory.Exists(extractDirectory))
                    Directory.Delete(extractDirectory, recursive: true);
            }
        }

        private DateTime Now => this.timeProvider.GetLocalNow().DateTime;

        private static string GetDefaultArchiveName(DateTime time) => $"{ArchivePrefix}{time:yyyy-MM-dd_HH-mm-ss}.zip";

        private async Task<AppDataBackupResult> CreateBackupAsync(AppSettings settings, IReadOnlyList<ArchiveFileItem> files, string fingerprint, CancellationToken cancellationToken)
        {
            var now = this.Now;
            var directory = settings.EffectiveAppDataBackupPath;

            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException("There is no folder for app data backups: choose the backup destination or an app data backup folder in Settings.");

            Directory.CreateDirectory(directory);

            var archivePath = Path.Combine(directory, GetDefaultArchiveName(now));

            await WriteArchiveFileAsync(files, archivePath, now, cancellationToken);

            var removed = PruneBackups(directory, settings.AppDataBackupKeepCount);

            await this.SaveStateAsync(new(now, fingerprint), cancellationToken);

            return new(AppDataBackupOutcome.Created, archivePath, removed, now);
        }

        /// <summary>
        /// The zip is written under a temporary name and renamed when complete: a cloud drive client never uploads half a
        /// zip, and pruning never counts one.
        /// </summary>
        private static async Task WriteArchiveFileAsync(IReadOnlyList<ArchiveFileItem> files, string archivePath, DateTime createdAt, CancellationToken cancellationToken)
        {
            var pendingPath = $"{archivePath}.{Guid.NewGuid():N}.pending";

            try
            {
                await Task.Run(() => WriteArchive(files, pendingPath, createdAt, cancellationToken), cancellationToken);
                File.Move(pendingPath, archivePath, overwrite: true);
            }
            finally
            {
                if (File.Exists(pendingPath))
                    File.Delete(pendingPath);
            }
        }

        private async Task SaveStateAsync(AppDataBackupState state, CancellationToken cancellationToken)
        {
            var path = this.storagePathsProvider.GetPaths().AppDataBackupStateFilePath;
            var tempPath = path + ".tmp";

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            await using (var stream = File.Create(tempPath))
                await JsonSerializer.SerializeAsync(stream, state, JsonOptions, cancellationToken);

            File.Move(tempPath, path, overwrite: true);
        }

        /// <summary>
        /// settings.json, profiles.json and every snapshot, sorted by entry name so the fingerprint does not depend on the
        /// order the file system lists them in.
        /// </summary>
        private List<ArchiveFileItem> GetDataFiles()
        {
            var paths = this.storagePathsProvider.GetPaths();
            List<ArchiveFileItem> files = [];

            if (File.Exists(paths.SettingsFilePath))
                files.Add(new(paths.SettingsFilePath, SettingsEntryName));

            if (File.Exists(paths.ProfilesFilePath))
                files.Add(new(paths.ProfilesFilePath, ProfilesEntryName));

            if (Directory.Exists(paths.SnapshotsDirectory))
            {
                var snapshots = Directory.EnumerateFiles(paths.SnapshotsDirectory, "*", SearchOption.AllDirectories)
                    .Where(path => !path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                    .Select(path => new ArchiveFileItem(path, SnapshotsEntryFolder + Path.GetRelativePath(paths.SnapshotsDirectory, path).Replace('\\', '/')));

                files.AddRange(snapshots);
            }

            files.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.EntryName, right.EntryName));

            return files;
        }

        private static string ComputeFingerprint(IReadOnlyList<ArchiveFileItem> files, CancellationToken cancellationToken)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];

            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // The name is part of the fingerprint, so a renamed file counts as a change; the 0 byte separates it from the content.
                hash.AppendData(Encoding.UTF8.GetBytes(file.EntryName.ToLowerInvariant() + "\0"));

                using var stream = OpenShared(file.SourcePath);
                int read;

                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    hash.AppendData(buffer, 0, read);
            }

            return Convert.ToHexString(hash.GetHashAndReset());
        }

        private static void WriteArchive(IReadOnlyList<ArchiveFileItem> files, string archivePath, DateTime createdAt, CancellationToken cancellationToken)
        {
            using var archiveStream = File.Create(archivePath);
            using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Create);

            var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3);
            var info = new AppDataBackupInfo(ApplicationName, version, createdAt, Environment.MachineName);

            using (var infoStream = archive.CreateEntry(InfoEntryName).Open())
                JsonSerializer.Serialize(infoStream, info, JsonOptions);

            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();

                using var input = OpenShared(file.SourcePath);
                using var output = archive.CreateEntry(file.EntryName, CompressionLevel.Optimal).Open();

                input.CopyTo(output);
            }
        }

        private static FileStream OpenShared(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        /// <summary>
        /// Deletes the oldest backups beyond <paramref name="keep"/> (0 keeps all). The names sort by time. A file that
        /// cannot be deleted now is left for the next backup.
        /// </summary>
        private static List<string> PruneBackups(string directory, int keep)
        {
            if (keep <= 0)
                return [];

            var expired = new DirectoryInfo(directory)
                .EnumerateFiles(ArchivePrefix + "*")
                .Where(file => file.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(file => file.Name, StringComparer.OrdinalIgnoreCase)
                .Skip(keep);

            List<string> removed = [];

            foreach (var file in expired)
            {
                try
                {
                    file.Delete();
                    removed.Add(file.FullName);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                }
            }

            return removed;
        }

        private static void ExtractBackup(string archivePath, string extractDirectory, CancellationToken cancellationToken)
        {
            using var archive = ZipFile.OpenRead(archivePath);

            if (!IsAppDataBackup(archive))
                throw new InvalidDataException($"{Path.GetFileName(archivePath)} is not a backup of the {ApplicationName} data.");

            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(extractDirectory)) + Path.DirectorySeparatorChar;

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (entry.FullName == InfoEntryName || entry.FullName.EndsWith('/'))
                    continue;

                if (!IsDataEntry(entry.FullName))
                    throw new InvalidDataException($"Unexpected file in the app data backup: {entry.FullName}");

                var target = Path.GetFullPath(Path.Combine(root, entry.FullName));

                // A crafted entry name such as "Snapshots/../../x" must not write outside the folder.
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Unsafe path in the app data backup: {entry.FullName}");

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: true);
            }
        }

        private static bool IsAppDataBackup(ZipArchive archive)
        {
            var infoEntry = archive.GetEntry(InfoEntryName);

            if (infoEntry is null)
                return false;

            try
            {
                using var stream = infoEntry.Open();
                var info = JsonSerializer.Deserialize<AppDataBackupInfo>(stream, JsonOptions);

                return string.Equals(info?.Application, ApplicationName, StringComparison.Ordinal);
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private static bool IsDataEntry(string entryName)
        {
            return entryName == SettingsEntryName || entryName == ProfilesEntryName || entryName.StartsWith(SnapshotsEntryFolder, StringComparison.Ordinal);
        }

        /// <summary>
        /// The restored data replaces the current data completely: settings, profiles or snapshots that the backup does not
        /// have are removed too (the safety backup keeps them).
        /// </summary>
        private static void ReplaceData(AppStoragePaths paths, string extractDirectory)
        {
            Directory.CreateDirectory(paths.BaseDirectory);

            ReplaceFile(Path.Combine(extractDirectory, SettingsEntryName), paths.SettingsFilePath);
            ReplaceFile(Path.Combine(extractDirectory, ProfilesEntryName), paths.ProfilesFilePath);

            if (Directory.Exists(paths.SnapshotsDirectory))
                Directory.Delete(paths.SnapshotsDirectory, recursive: true);

            var restoredSnapshots = Path.Combine(extractDirectory, SnapshotsEntryFolder.TrimEnd('/'));

            if (Directory.Exists(restoredSnapshots))
                Directory.Move(restoredSnapshots, paths.SnapshotsDirectory);
        }

        private static void ReplaceFile(string restoredPath, string targetPath)
        {
            if (File.Exists(restoredPath))
                File.Move(restoredPath, targetPath, overwrite: true);
            else if (File.Exists(targetPath))
                File.Delete(targetPath);
        }
    }
}