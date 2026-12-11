using System.IO;

using Microsoft.Win32;

using UniversalBackupTool.Interface.Interfaces.Dialogs;

namespace UniversalBackupTool.UI.Services
{
    public class FolderPickerService : IFolderPickerService
    {
        public string? PickFolder(string? initialPath = null)
        {
            var dialog = new OpenFolderDialog();

            if (!string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath))
                dialog.InitialDirectory = initialPath;

            if (dialog.ShowDialog() == true)
                return dialog.FolderName;

            return null;
        }
    }
}