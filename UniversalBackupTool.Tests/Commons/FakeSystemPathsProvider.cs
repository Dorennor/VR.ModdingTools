using UniversalBackupTool.Interface.Interfaces.Paths;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeSystemPathsProvider : ISystemPathsProvider
    {
        public List<string> Drives { get; } = ["C:", "D:", "E:"];

        public HashSet<string> ExistingPaths { get; } = [with(StringComparer.OrdinalIgnoreCase)];

        public int ExistsCallCount { get; private set; }

        public IReadOnlyList<string> GetAvailableDrives() => this.Drives;

        public bool PathExists(string path)
        {
            this.ExistsCallCount++;
            return this.ExistingPaths.Contains(path);
        }
    }
}