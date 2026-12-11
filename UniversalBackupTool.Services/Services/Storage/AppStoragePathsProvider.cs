using UniversalBackupTool.Interface.Interfaces.Storage;
using UniversalBackupTool.Model.Models.Storage;

namespace UniversalBackupTool.Service.Services.Storage
{
    public class AppStoragePathsProvider : IAppStoragePathsProvider
    {
        private readonly AppStoragePaths paths;

        public AppStoragePathsProvider() : this(AppContext.BaseDirectory)
        {
        }

        public AppStoragePathsProvider(string baseDirectory)
        {
            this.paths = new AppStoragePaths(baseDirectory);
        }

        public AppStoragePaths GetPaths() => this.paths;
    }
}