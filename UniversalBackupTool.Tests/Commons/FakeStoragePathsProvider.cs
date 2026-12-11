using UniversalBackupTool.Interface.Interfaces.Storage;
using UniversalBackupTool.Model.Models.Storage;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeStoragePathsProvider : IAppStoragePathsProvider
    {
        private readonly AppStoragePaths paths;

        public FakeStoragePathsProvider(string baseDirectory)
        {
            this.paths = new AppStoragePaths(baseDirectory);

            Directory.CreateDirectory(this.paths.BaseDirectory);
            Directory.CreateDirectory(this.paths.SafetyBackupsDirectory);
        }

        public AppStoragePaths GetPaths() => this.paths;
    }
}