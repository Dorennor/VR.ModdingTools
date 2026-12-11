using UniversalBackupTool.Interface.Interfaces.Backups;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Settings;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeSafetyBackupService : ISafetyBackupService
    {
        public int CallCount { get; private set; }

        public List<ArchiveFileItem> LastFiles { get; } = [];

        public string? LastCategory { get; private set; }

        public Task<string> CreateSafetyBackupAsync(string sourceRootPath, string? archiveNamePrefix = null, CancellationToken cancellationToken = default)
        {
            this.CallCount++;

            var archivePath = Path.Combine(sourceRootPath, "safety_backup.zip");
            Directory.CreateDirectory(Path.GetDirectoryName(archivePath)!);

            return Task.FromResult(archivePath);
        }

        public Task<string?> CreateSafetyBackupAsync(IReadOnlyList<ArchiveFileItem> files, string archiveNamePrefix, string category, CancellationToken cancellationToken = default)
        {
            this.CallCount++;
            this.LastFiles.Clear();
            this.LastFiles.AddRange(files);
            this.LastCategory = category;

            var first = files.FirstOrDefault()?.SourcePath ?? Path.GetTempPath();
            var archivePath = Path.Combine(Path.GetDirectoryName(first) ?? Path.GetTempPath(), "safety_backup.zip");
            Directory.CreateDirectory(Path.GetDirectoryName(archivePath)!);

            return Task.FromResult<string?>(archivePath);
        }

        public Task CleanupExpiredAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }
}