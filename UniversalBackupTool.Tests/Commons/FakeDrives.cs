using UniversalBackupTool.Interface.Interfaces.Paths;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeDrives : ISystemPathsProvider
    {
        public IReadOnlyList<string> GetAvailableDrives() => ["C:", "D:"];

        public bool PathExists(string path) => false;
    }
}