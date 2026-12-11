using CommunityToolkit.Mvvm.ComponentModel;

using UniversalBackupTool.Model.Models.Profiles;

namespace UniversalBackupTool.ViewModel.ViewModels.Dashboard
{
    public class ProfileItemViewModel : ObservableObject
    {
        public ProfileItemViewModel(BackupProfile profile)
        {
            this.Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        }

        public BackupProfile Profile { get; }

        public string GameName => this.Profile.GameName;

        public string? VortexStagingPath => this.Profile.VortexStagingPath;

        public string? GameRootPath => this.Profile.GameRootPath;

        public bool UseIgnoreList => this.Profile.UseIgnoreList;

        public bool UsesVortex => this.Profile.UsesVortex;

        public bool HasVortexStagingPath => this.Profile.UsesVortex && !string.IsNullOrWhiteSpace(this.Profile.VortexStagingPath);

        public bool HasGameRootPath => !string.IsNullOrWhiteSpace(this.Profile.GameRootPath);

        public bool HasCustomFolders => this.Profile.CustomFolders.Count > 0;

        public string CustomFoldersText => string.Join(Environment.NewLine, this.Profile.CustomFolders);

        public string? FullGameExportFolder => this.Profile.GetFullGameExportFolder();

        public bool HasFullGameExportFolder => this.FullGameExportFolder is not null;
    }
}