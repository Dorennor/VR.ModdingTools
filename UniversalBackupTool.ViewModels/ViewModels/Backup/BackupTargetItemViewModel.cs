using CommunityToolkit.Mvvm.ComponentModel;

using UniversalBackupTool.Model.Models.Profiles;

namespace UniversalBackupTool.ViewModel.ViewModels.Backup
{
    public partial class BackupTargetItemViewModel : ObservableObject
    {
        public BackupTargetItemViewModel(BackupProfile profile, bool isSelected = false)
        {
            this.Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            this.IsSelected = isSelected;
            this.Presence = GamePresence.Unknown(profile.Id);
        }

        public BackupProfile Profile { get; }

        public string GameName => this.Profile.GameName;

        [ObservableProperty]
        public partial bool IsSelected { get; set; }

        /// <summary>
        /// False while games of the other section (Vortex / not Vortex) are selected; a backup never mixes the two.
        /// </summary>
        [ObservableProperty]
        public partial bool IsSelectable { get; set; } = true;

        /// <summary>
        /// What is on this PC of the game; decides its label and which components it can use.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(DisplayName))]
        [NotifyPropertyChangedFor(nameof(IsDimmed))]
        public partial GamePresence Presence { get; set; }

        /// <summary>
        /// False while "Hide uninstalled games" hides this game.
        /// </summary>
        public bool IsListed { get; set; } = true;

        public string DisplayName
        {
            get
            {
                if (this.Presence.IsInstalled)
                    return this.GameName;

                if (this.Presence.HasStaging)
                    return $"{this.GameName} (mods only)";

                return $"{this.GameName} (not installed)";
            }
        }

        /// <summary>
        /// Dims the name of a game that is not installed and has no mods here. A "mods only" game can still be backed up.
        /// </summary>
        public bool IsDimmed => !this.Presence.IsListed;

        public bool CanBackUpStaging => this.Presence.HasStaging;

        public bool CanBackUpGameFolder => this.Presence.HasGameFolder;

        public bool CanBackUpFullGame => this.Presence.HasGameFolder && this.Profile.GetFullGameExportFolder() is not null;

        public bool CanBackUpCustomPaths => this.Presence.HasCustomPaths;
    }
}