using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.Tests.Commons
{
    /// <summary>
    /// Frees the locked file as soon as any other file has been archived.
    /// </summary>
    internal class ReleaseOnProgress : IProgress<ArchiveProgress>
    {
        private readonly FileStream stream;

        public ReleaseOnProgress(FileStream stream)
        {
            this.stream = stream;
        }

        public void Report(ArchiveProgress value)
        {
            if (value.FileCompleted)
                this.stream.Dispose();
        }
    }
}