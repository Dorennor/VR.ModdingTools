using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace UniversalBackupTool.ViewModel.ViewModels.Backup
{
    /// <summary>
    /// One group of the Backup profile picker: the games managed by Vortex, or the other games. A backup never mixes the
    /// two, because their components differ (staging and the shared Vortex AppData only exist for Vortex games): while a
    /// game of one section is selected, the other section is locked.
    /// </summary>
    public partial class BackupTargetSectionViewModel : ObservableObject
    {
        private readonly string otherSectionName;

        public BackupTargetSectionViewModel(string title, bool usesVortex, string otherSectionName)
        {
            this.Title = title;
            this.UsesVortex = usesVortex;
            this.otherSectionName = otherSectionName;
        }

        public string Title { get; }

        /// <summary>
        /// Whether the section holds the games managed by Vortex.
        /// </summary>
        public bool UsesVortex { get; }

        /// <summary>
        /// Every game of the section, sorted by name.
        /// </summary>
        public List<BackupTargetItemViewModel> Targets { get; } = [];

        /// <summary>
        /// The games matching the search and not hidden as not installed; this is what the section shows.
        /// </summary>
        public ObservableCollection<BackupTargetItemViewModel> VisibleTargets { get; } = [];

        /// <summary>
        /// True while a game of the other section is selected: the checkboxes and Select all are disabled.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Summary))]
        [NotifyPropertyChangedFor(nameof(IsUnlocked))]
        [NotifyCanExecuteChangedFor(nameof(ToggleSelectAllCommand))]
        public partial bool IsLocked { get; set; }

        public bool IsUnlocked => !this.IsLocked;

        /// <summary>
        /// Shown while the section has games matching the search.
        /// </summary>
        public bool IsVisible => this.VisibleTargets.Count > 0;

        public int SelectedCount => this.Targets.Count(target => target.IsSelected);

        public bool HasSelection => this.Targets.Any(target => target.IsSelected);

        public string Summary
        {
            get
            {
                var summary = $"{this.SelectedCount} of {this.ShownCount} selected";

                if (this.IsLocked)
                    summary += $" · clear the {this.otherSectionName} selection to pick these";

                return summary;
            }
        }

        private int ShownCount => this.Targets.Count(target => target.IsListed);

        /// <summary>
        /// True when every listed game of the section (the matching ones while searching) is selected.
        /// </summary>
        public bool AreAllVisibleSelected => this.VisibleTargets.Count > 0 && this.VisibleTargets.All(target => target.IsSelected);

        public string SelectAllButtonText
        {
            get
            {
                if (this.AreAllVisibleSelected)
                    return "Deselect all";

                return "Select all";
            }
        }

        [RelayCommand(CanExecute = nameof(IsUnlocked))]
        private void ToggleSelectAll()
        {
            // Acts on the games of this section currently listed, so with a search it only affects the matching ones.
            var select = !this.AreAllVisibleSelected;

            foreach (var target in this.VisibleTargets)
                target.IsSelected = select;
        }

        public void Refresh(string filter)
        {
            this.VisibleTargets.Clear();

            foreach (var target in this.Targets.Where(target => target.IsListed && (filter.Length == 0 || target.GameName.Contains(filter, StringComparison.CurrentCultureIgnoreCase))))
                this.VisibleTargets.Add(target);

            this.OnPropertyChanged(nameof(this.IsVisible));
            this.NotifySelectionChanged();
        }

        public void SetLocked(bool locked)
        {
            this.IsLocked = locked;

            foreach (var target in this.Targets)
                target.IsSelectable = !locked;
        }

        public void NotifySelectionChanged()
        {
            this.OnPropertyChanged(nameof(this.SelectedCount));
            this.OnPropertyChanged(nameof(this.HasSelection));
            this.OnPropertyChanged(nameof(this.Summary));
            this.OnPropertyChanged(nameof(this.AreAllVisibleSelected));
            this.OnPropertyChanged(nameof(this.SelectAllButtonText));
        }
    }
}