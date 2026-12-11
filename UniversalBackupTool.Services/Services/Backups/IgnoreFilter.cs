using System.Text.RegularExpressions;

using UniversalBackupTool.Interface.Interfaces.Backups;

namespace UniversalBackupTool.Service.Services.Backups
{
    internal class IgnoreFilter : IIgnoreFilter
    {
        private readonly IReadOnlyList<Regex> rules;

        public IgnoreFilter(IReadOnlyList<Regex> rules)
        {
            this.rules = rules;
        }

        public bool IsIgnored(string relativePath)
        {
            if (this.rules.Count == 0 || string.IsNullOrEmpty(relativePath))
                return false;

            var normalized = relativePath.Replace('\\', '/').TrimStart('/');

            return this.rules.Any(rule => rule.IsMatch(normalized));
        }
    }
}