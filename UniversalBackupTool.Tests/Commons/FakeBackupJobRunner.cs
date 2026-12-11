using UniversalBackupTool.Interface.Interfaces.Backups;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Jobs;
using UniversalBackupTool.Model.Models.Profiles;
using UniversalBackupTool.Model.Models.Settings;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeBackupJobRunner : IBackupJobRunner
    {
        public Func<IReadOnlyList<BackupProfile>, BackupOptions, BackupBatchResult> OnRun { get; set; } =
            (profiles, _) => new BackupBatchResult(
                [.. profiles.Select(profile => new BackupResult(profile.GameName, "dir", 1, [], []))],
                [],
                profiles.Count);

        public int RunCount { get; private set; }

        public BackupOptions? LastOptions { get; private set; }

        public Task<BackupBatchResult> RunBackupAsync(IReadOnlyList<BackupProfile> profiles, BackupOptions options, AppSettings settings, IProgress<BackupProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            this.RunCount++;
            this.LastOptions = options;

            return Task.FromResult(this.OnRun(profiles, options));
        }

        public IReadOnlyList<ExistingFullGameArchive> ExistingFullGameArchives { get; set; } = [];

        public Action<IReadOnlyList<BackupProfile>>? OnFindArchives { get; set; }

        public IReadOnlyList<ExistingFullGameArchive> FindExistingFullGameArchives(IReadOnlyList<BackupProfile> profiles)
        {
            this.OnFindArchives?.Invoke(profiles);
            return this.ExistingFullGameArchives;
        }

        public Task<BackupBatchResult> ResumeBackupAsync(ActiveBackupJob job, AppSettings settings, IProgress<BackupProgress>? progress = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new BackupBatchResult([], [], 0));
    }
}