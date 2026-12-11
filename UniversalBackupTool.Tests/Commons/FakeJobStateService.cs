using UniversalBackupTool.Interface.Interfaces.Jobs;
using UniversalBackupTool.Model.Models.Jobs;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeJobStateService : IBackupJobStateService
    {
        public ActiveBackupJob? Saved { get; private set; }

        public int DeleteCount { get; private set; }

        public Task SaveAsync(ActiveBackupJob activeBackupJob, CancellationToken cancellationToken = default)
        {
            this.Saved = activeBackupJob;
            return Task.CompletedTask;
        }

        public Task<ActiveBackupJob?> LoadAsync(string filePath, CancellationToken cancellationToken = default) => Task.FromResult(this.Saved);

        public Task DeleteAsync(string filePath, CancellationToken cancellationToken = default)
        {
            this.Saved = null;
            this.DeleteCount++;

            return Task.CompletedTask;
        }
    }
}