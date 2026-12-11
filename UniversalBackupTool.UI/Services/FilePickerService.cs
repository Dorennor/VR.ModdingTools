using System.IO;

using Microsoft.Win32;

using UniversalBackupTool.Interface.Interfaces.Dialogs;

namespace UniversalBackupTool.UI.Services
{
    public class FilePickerService : IFilePickerService
    {
        private const string ZipFilter = "Zip archives (*.zip)|*.zip";

        public IReadOnlyList<string> PickFiles(string? initialDirectory = null)
        {
            var dialog = new OpenFileDialog
            {
                Multiselect = true,
                CheckFileExists = true,
                Title = "Select files to back up"
            };

            SetInitialDirectory(dialog, initialDirectory);

            if (dialog.ShowDialog() == true)
                return dialog.FileNames;

            return [];
        }

        public string? PickZipToOpen(string title, string? initialDirectory = null)
        {
            var dialog = new OpenFileDialog
            {
                CheckFileExists = true,
                Filter = ZipFilter,
                Title = title
            };

            SetInitialDirectory(dialog, initialDirectory);

            if (dialog.ShowDialog() == true)
                return dialog.FileName;

            return null;
        }

        public string? PickZipToSave(string title, string defaultFileName, string? initialDirectory = null)
        {
            var dialog = new SaveFileDialog
            {
                DefaultExt = ".zip",
                FileName = defaultFileName,
                Filter = ZipFilter,
                OverwritePrompt = true,
                Title = title
            };

            SetInitialDirectory(dialog, initialDirectory);

            if (dialog.ShowDialog() == true)
                return dialog.FileName;

            return null;
        }

        private static void SetInitialDirectory(FileDialog dialog, string? initialDirectory)
        {
            if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
                dialog.InitialDirectory = initialDirectory;
        }
    }
}