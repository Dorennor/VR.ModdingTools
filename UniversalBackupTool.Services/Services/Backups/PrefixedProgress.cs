using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.Service.Services.Backups
{
    /// <summary>
    /// Prefixes progress phases of nested work (such as the snapshot content check) with the profile and component.
    /// </summary>
    internal class PrefixedProgress : IProgress<BackupProgress>
    {
        private readonly string prefix;
        private readonly IProgress<BackupProgress> inner;

        public PrefixedProgress(string prefix, IProgress<BackupProgress> inner)
        {
            this.prefix = prefix;
            this.inner = inner;
        }

        public static IProgress<BackupProgress>? Wrap(string prefix, IProgress<BackupProgress>? inner)
        {
            if (inner is null)
                return null;

            return new PrefixedProgress(prefix, inner);
        }

        public void Report(BackupProgress value) => this.inner.Report(value with { Phase = $"{this.prefix}: {value.Phase}" });
    }
}