using UniversalBackupTool.Interface.Interfaces.Shell;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeShellService : IShellService
    {
        public List<string> OpenedFolders { get; } = [];

        public int RestartCount { get; private set; }

        public void OpenFolder(string path) => this.OpenedFolders.Add(path);

        public void RestartApplication() => this.RestartCount++;
    }
}