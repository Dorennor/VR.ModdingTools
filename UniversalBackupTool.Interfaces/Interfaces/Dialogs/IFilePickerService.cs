namespace UniversalBackupTool.Interface.Interfaces.Dialogs
{
    public interface IFilePickerService
    {
        /// <summary>
        /// Shows a file selection dialog allowing several files. Returns an empty list when the user cancels.
        /// </summary>
        IReadOnlyList<string> PickFiles(string? initialDirectory = null);

        /// <summary>
        /// Shows an open dialog for one zip file. Returns null when the user cancels.
        /// </summary>
        string? PickZipToOpen(string title, string? initialDirectory = null);

        /// <summary>
        /// Shows a save dialog for one zip file. Returns null when the user cancels.
        /// </summary>
        string? PickZipToSave(string title, string defaultFileName, string? initialDirectory = null);
    }
}