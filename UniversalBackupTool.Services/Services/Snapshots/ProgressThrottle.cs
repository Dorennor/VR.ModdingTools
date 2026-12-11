using System.Diagnostics;

using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.Service.Services.Snapshots
{
    /// <summary>
    /// Hashing goes file by file and a game folder can hold a huge number of small files, so reports are limited to
    /// about ten per second.
    /// </summary>
    internal class ProgressThrottle
    {
        private readonly IProgress<BackupProgress>? target;
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();

        private long lastReportMilliseconds = -1000;

        public ProgressThrottle(IProgress<BackupProgress>? target)
        {
            this.target = target;
        }

        public void Report(BackupProgress value, bool force = false)
        {
            if (this.target is null || (!force && this.stopwatch.ElapsedMilliseconds - this.lastReportMilliseconds < 100))
                return;

            this.lastReportMilliseconds = this.stopwatch.ElapsedMilliseconds;
            this.target.Report(value);
        }
    }
}