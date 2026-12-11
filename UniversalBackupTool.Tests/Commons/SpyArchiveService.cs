using UniversalBackupTool.Interface.Interfaces.Backups;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Service.Services.Backups;

namespace UniversalBackupTool.Tests.Commons
{
    /// <summary>
    /// Runs a callback at the moment the archive is about to be written.
    /// </summary>
    internal class SpyArchiveService : IArchiveService
    {
        private readonly ArchiveService inner;
        private readonly Action beforeWrite;

        public SpyArchiveService(ArchiveService inner, Action beforeWrite)
        {
            this.inner = inner;
            this.beforeWrite = beforeWrite;
        }

        public Task<ArchiveWriteResult> CreateArchiveAsync(string archivePath, IReadOnlyList<ArchiveFileItem> files, AppSettings settings, IProgress<ArchiveProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            this.beforeWrite();

            return this.inner.CreateArchiveAsync(archivePath, files, settings, progress, cancellationToken);
        }

        public Task<ArchiveWriteResult> AppendToArchiveAsync(string archivePath, IReadOnlyList<ArchiveFileItem> files, AppSettings settings, IProgress<ArchiveProgress>? progress = null, CancellationToken cancellationToken = default)
            => this.inner.AppendToArchiveAsync(archivePath, files, settings, progress, cancellationToken);
    }
}