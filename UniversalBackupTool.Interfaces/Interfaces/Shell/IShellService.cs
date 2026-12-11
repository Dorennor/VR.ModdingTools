namespace UniversalBackupTool.Interface.Interfaces.Shell
{
    public interface IShellService
    {
        /// <summary>
        /// Opens the folder in Explorer, creating it first when it does not exist.
        /// </summary>
        void OpenFolder(string path);

        /// <summary>
        /// Starts a new instance of the application and closes this one.
        /// </summary>
        void RestartApplication();
    }
}