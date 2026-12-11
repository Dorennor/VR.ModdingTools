using System.Diagnostics;

using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.Service.Services.Backups
{
    internal class ProgressTracker : IProgress<ArchiveProgress>
    {
        private readonly string phase;
        private readonly long totalBytes;
        private readonly int totalFiles;
        private readonly IProgress<BackupProgress>? target;
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();

        private long bytes;
        private int files;
        private long lastReportMilliseconds = -1000;
        private string? current;

        public ProgressTracker(string phase, long totalBytes, int totalFiles, IProgress<BackupProgress>? target)
        {
            this.phase = phase;
            this.totalBytes = totalBytes;
            this.totalFiles = totalFiles;
            this.target = target;

            this.Report();
        }

        // Several archives are written at the same time and all report here.
        private readonly Lock gate = new();

        public void Report(ArchiveProgress value)
        {
            lock (this.gate)
            {
                this.bytes += value.BytesDelta;
                this.current = value.CurrentFile;

                if (value.FileCompleted)
                    this.files++;

                // Large files report per buffer and many archives report at once, so throttle to keep the UI responsive.
                if (this.stopwatch.ElapsedMilliseconds - this.lastReportMilliseconds >= 100)
                    this.Report();
            }
        }

        public void Finish()
        {
            this.target?.Report(new BackupProgress(this.phase, null, this.totalBytes, this.totalBytes, this.totalFiles, this.totalFiles));
        }

        private void Report()
        {
            this.lastReportMilliseconds = this.stopwatch.ElapsedMilliseconds;
            this.target?.Report(new BackupProgress(this.phase, this.current, this.bytes, this.totalBytes, this.files, this.totalFiles));
        }
    }
}