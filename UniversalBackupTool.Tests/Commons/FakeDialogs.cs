using UniversalBackupTool.Interface.Interfaces.Dialogs;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeDialogs : IFolderPickerService, IFilePickerService, IConfirmationService
    {
        public string? NextFolder { get; set; }

        public List<string> NextFiles { get; } = [];

        public bool ConfirmResult { get; set; } = true;

        public string? PickFolder(string? initialPath = null) => this.NextFolder;

        public IReadOnlyList<string> PickFiles(string? initialDirectory = null) => [.. this.NextFiles];

        public string? NextZip { get; set; }

        public string? PickZipToOpen(string title, string? initialDirectory = null) => this.NextZip;

        public string? PickZipToSave(string title, string defaultFileName, string? initialDirectory = null) => this.NextZip;

        public string? LastConfirmMessage { get; private set; }

        public bool Confirm(string title, string message)
        {
            this.LastConfirmMessage = message;
            return this.ConfirmResult;
        }
    }
}