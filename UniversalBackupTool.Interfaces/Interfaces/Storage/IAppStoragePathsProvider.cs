using UniversalBackupTool.Model.Models.Storage;

namespace UniversalBackupTool.Interface.Interfaces.Storage
{
    public interface IAppStoragePathsProvider
    {
        AppStoragePaths GetPaths();
    }
}