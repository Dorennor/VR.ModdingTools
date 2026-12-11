using UniversalBackupTool.Interface.Interfaces.Backups;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Settings;

namespace UniversalBackupTool.Tests.Commons
{
    /// <summary>
    /// Wraps the real archive service and records how many archives were being written at the same time.
    /// </summary>
    internal class ConcurrencyCountingArchiveService : IArchiveService
    {
        private readonly IArchiveService inner;

        private int current;
        private int max;

        public ConcurrencyCountingArchiveService(IArchiveService inner)
        {
            this.inner = inner;
        }

        public int MaxConcurrent => this.max;

        public void Reset() => this.max = 0;

        public async Task<ArchiveWriteResult> CreateArchiveAsync(string archivePath, IReadOnlyList<ArchiveFileItem> files, AppSettings settings, IProgress<ArchiveProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            var now = Interlocked.Increment(ref this.current);
            this.InterlockedMax(now);

            try
            {
                // Long enough that parallel workers overlap.
                await Task.Delay(50, cancellationToken);

                return await this.inner.CreateArchiveAsync(archivePath, files, settings, progress, cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref this.current);
            }
        }

        public Task<ArchiveWriteResult> AppendToArchiveAsync(string archivePath, IReadOnlyList<ArchiveFileItem> files, AppSettings settings, IProgress<ArchiveProgress>? progress = null, CancellationToken cancellationToken = default)
            => this.inner.AppendToArchiveAsync(archivePath, files, settings, progress, cancellationToken);

        private void InterlockedMax(int value)
        {
            int initial;

            do
            {
                initial = this.max;

                if (value <= initial)
                    return;
            }
            while (Interlocked.CompareExchange(ref this.max, value, initial) != initial);
        }
    }
}