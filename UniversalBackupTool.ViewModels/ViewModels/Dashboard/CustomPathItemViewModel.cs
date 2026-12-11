using CommunityToolkit.Mvvm.ComponentModel;

using UniversalBackupTool.Interface.Interfaces.Paths;

namespace UniversalBackupTool.ViewModel.ViewModels.Dashboard
{
    /// <summary>
    /// One custom path in the profile editor: a folder or a single file to back up.
    /// </summary>
    public partial class CustomPathItemViewModel : ObservableObject
    {
        private readonly IPathDriveService pathDriveService;

        public CustomPathItemViewModel(string path, IPathDriveService pathDriveService)
        {
            this.pathDriveService = pathDriveService ?? throw new ArgumentNullException(nameof(pathDriveService));
            this.Path = path ?? string.Empty;
        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Drive))]
        [NotifyPropertyChangedFor(nameof(IsFile))]
        [NotifyPropertyChangedFor(nameof(IsMissing))]
        [NotifyPropertyChangedFor(nameof(KindLabel))]
        public partial string Path { get; set; }

        public bool IsFile => File.Exists(this.Path);

        public bool IsMissing => !string.IsNullOrWhiteSpace(this.Path) && !File.Exists(this.Path) && !Directory.Exists(this.Path);

        public string KindLabel
        {
            get
            {
                if (this.IsFile)
                    return "File";

                if (this.IsMissing)
                    return "Not found";

                return "Folder";
            }
        }

        /// <summary>
        /// Drive letter of the path; setting it swaps only the drive, like the other profile paths.
        /// </summary>
        public string? Drive
        {
            get => this.pathDriveService.GetDrive(this.Path);
            set
            {
                if (string.IsNullOrWhiteSpace(value) || this.pathDriveService.GetDrive(this.Path) is null)
                    return;

                try
                {
                    this.Path = this.pathDriveService.ReplaceDrive(this.Path, value);
                }
                catch (ArgumentException)
                {
                    this.OnPropertyChanged(nameof(this.Drive));
                }
            }
        }
    }
}