using UniversalBackupTool.Interface.Interfaces.Backups;

namespace UniversalBackupTool.Service.Services.Backups
{
    /// <summary>
    /// Counts what the ignore list skips, so each backup can report it (with a few examples) in Output.
    /// </summary>
    internal class CountingIgnoreFilter : IIgnoreFilter
    {
        private const int MaxExamples = 5;

        private readonly IIgnoreFilter inner;
        private readonly List<string> examples = [];

        public CountingIgnoreFilter(IIgnoreFilter inner)
        {
            this.inner = inner;
        }

        public int IgnoredCount { get; private set; }

        public IReadOnlyList<string> Examples => this.examples;

        public bool IsIgnored(string relativePath)
        {
            if (!this.inner.IsIgnored(relativePath))
                return false;

            this.IgnoredCount++;

            if (this.examples.Count < MaxExamples)
                this.examples.Add(relativePath);

            return true;
        }
    }
}