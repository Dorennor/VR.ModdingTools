using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using UniversalBackupTool.Interface.Interfaces.Backups;
using UniversalBackupTool.Interface.Interfaces.Dialogs;
using UniversalBackupTool.Interface.Interfaces.Jobs;
using UniversalBackupTool.Interface.Interfaces.Operations;
using UniversalBackupTool.Interface.Interfaces.Profiles;
using UniversalBackupTool.Interface.Interfaces.Settings;
using UniversalBackupTool.Interface.Interfaces.Storage;
using UniversalBackupTool.Interface.Interfaces.Vortex;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Jobs;
using UniversalBackupTool.Model.Models.Profiles;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.ViewModel.ViewModels.Base;

namespace UniversalBackupTool.ViewModel.ViewModels.Backup
{
    public partial class BackupViewModel : BasicViewModel
    {
        private readonly IProfileStore profileStore;
        private readonly ISettingsStore settingsStore;
        private readonly IAppStoragePathsProvider storagePathsProvider;
        private readonly IBackupJobRunner backupJobRunner;
        private readonly IBackupJobStateService backupJobStateService;
        private readonly IConfirmationService confirmationService;
        private readonly IVortexProcessService vortexProcessService;
        private readonly IGamePresenceService gamePresenceService;

        private AppSettings? settings;
        private List<BackupProfile> allProfiles = [];
        private int installedCheckVersion;
        private bool isApplyingSettings;

        public BackupViewModel(
            IProfileStore profileStore,
            ISettingsStore settingsStore,
            IAppStoragePathsProvider storagePathsProvider,
            IBackupJobRunner backupJobRunner,
            IBackupJobStateService backupJobStateService,
            IConfirmationService confirmationService,
            IVortexProcessService vortexProcessService,
            IGamePresenceService gamePresenceService,
            IOperationCoordinator operationCoordinator,
            IOperationOutputService operationOutputService)
            : base(operationOutputService, operationCoordinator)
        {
            this.profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
            this.settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
            this.storagePathsProvider = storagePathsProvider ?? throw new ArgumentNullException(nameof(storagePathsProvider));
            this.backupJobRunner = backupJobRunner ?? throw new ArgumentNullException(nameof(backupJobRunner));
            this.backupJobStateService = backupJobStateService ?? throw new ArgumentNullException(nameof(backupJobStateService));
            this.confirmationService = confirmationService ?? throw new ArgumentNullException(nameof(confirmationService));
            this.vortexProcessService = vortexProcessService ?? throw new ArgumentNullException(nameof(vortexProcessService));
            this.gamePresenceService = gamePresenceService ?? throw new ArgumentNullException(nameof(gamePresenceService));
        }

        public ObservableCollection<BackupTargetItemViewModel> Targets { get; } = [];

        /// <summary>
        /// The games managed by Vortex. A backup runs on one section only (see <see cref="BackupTargetSectionViewModel"/>).
        /// </summary>
        public BackupTargetSectionViewModel VortexTargets { get; } = new("Managed by Vortex", usesVortex: true, otherSectionName: "other games");

        /// <summary>
        /// The games not managed by Vortex.
        /// </summary>
        public BackupTargetSectionViewModel OtherTargets { get; } = new("Other games", usesVortex: false, otherSectionName: "Vortex");

        [ObservableProperty]
        public partial string TargetFilter { get; set; } = string.Empty;

        partial void OnTargetFilterChanged(string value)
        {
            OnPropertyChanged(nameof(NoVisibleTargetsText));
            RefreshVisibleTargets();
        }

        public bool HasNoVisibleTargets => this.Targets.Count > 0 && !this.VortexTargets.IsVisible && !this.OtherTargets.IsVisible;

        public string NoVisibleTargetsText
        {
            get
            {
                if (this.TargetFilter.Trim().Length > 0)
                    return "No games match the search.";

                return "None of the games are installed on this PC. Turn off \"Hide uninstalled games\" to list them anyway.";
            }
        }

        /// <summary>
        /// Hides games with nothing to back up on this PC. Stored in the settings; the choice is saved as soon as it changes.
        /// </summary>
        [ObservableProperty]
        public partial bool HideUninstalledGames { get; set; }

        partial void OnHideUninstalledGamesChanged(bool value)
        {
            ApplyListedGames();

            if (!this.isApplyingSettings)
                HideSettingSave = SaveHideUninstalledGamesAsync(value);
        }

        /// <summary>
        /// The running or last save of <see cref="HideUninstalledGames"/>; lets a caller wait for it.
        /// </summary>
        public Task HideSettingSave { get; private set; } = Task.CompletedTask;

        /// <summary>
        /// Starts from the stored file rather than the copy from the last page load, so nothing else in it is overwritten.
        /// </summary>
        private async Task SaveHideUninstalledGamesAsync(bool value)
        {
            try
            {
                var path = this.storagePathsProvider.GetPaths().SettingsFilePath;
                var settings = await this.settingsStore.LoadAsync(path) with { ShowOnlyInstalledGames = value };

                await this.settingsStore.SaveAsync(path, settings);
                this.settings = settings;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                this.ReportWarning($"The \"Hide uninstalled games\" choice could not be saved: {exception.Message}");
            }
        }

        /// <summary>
        /// Which games "Hide uninstalled games" hides; empty while none are hidden.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasHiddenGamesSummary))]
        public partial string HiddenGamesSummary { get; set; } = string.Empty;

        public bool HasHiddenGamesSummary => this.HiddenGamesSummary.Length > 0;

        /// <summary>
        /// The running or last installed games check; lets a caller wait for its result.
        /// </summary>
        public Task InstalledGamesCheck { get; private set; } = Task.CompletedTask;

        public string SelectedTargetsSummary
        {
            get
            {
                var selected = this.Targets.Count(target => target.IsSelected);
                var shown = this.Targets.Count(target => target.IsListed);

                if (this.Targets.Count == 0)
                    return "No profiles yet. Add one on the Profiles page.";

                if (selected == 0)
                    return $"None of {shown} selected. Back up Vortex games and other games in separate runs.";

                return $"{selected} of {shown} selected";
            }
        }

        /// <summary>
        /// Answers from folder existence right away, then corrects that once the full check is done (which does not keep
        /// the page busy). It runs whether or not games are hidden: the labels and the locks need it too.
        /// </summary>
        private void StartInstalledGamesCheck()
        {
            foreach (var target in this.Targets)
                target.Presence = this.gamePresenceService.CheckFoldersExist(target.Profile);

            this.ApplyListedGames();
            this.InstalledGamesCheck = this.CheckInstalledGamesAsync();
        }

        private async Task CheckInstalledGamesAsync()
        {
            var version = ++this.installedCheckVersion;

            try
            {
                var results = await this.gamePresenceService.CheckAsync(this.allProfiles);

                // Settings or profiles were loaded again meanwhile; a newer check decides.
                if (version != this.installedCheckVersion)
                    return;

                var presences = results.ToDictionary(result => result.ProfileId);

                foreach (var target in this.Targets)
                {
                    if (presences.TryGetValue(target.Profile.Id, out var presence))
                        target.Presence = presence;
                }

                this.ApplyListedGames();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                this.ReportWarning($"Could not check which games are installed: {exception.Message}");
            }
        }

        /// <summary>
        /// Applies the hide switch to the list. Hidden games are deselected, so a backup can never include one by accident.
        /// </summary>
        private void ApplyListedGames()
        {
            foreach (var target in this.Targets)
            {
                target.IsListed = !this.HideUninstalledGames || target.Presence.IsListed;

                if (!target.IsListed)
                    target.IsSelected = false;
            }

            var hidden = this.Targets.Where(target => !target.IsListed).Select(target => target.GameName).ToList();

            this.HiddenGamesSummary = string.Empty;

            if (hidden.Count > 0)
                this.HiddenGamesSummary = $"Hidden, not installed: {string.Join(", ", hidden)}.";

            this.RefreshVisibleTargets();
        }

        [RelayCommand]
        private void ClearTargetSelection()
        {
            foreach (var target in this.Targets)
                target.IsSelected = false;
        }

        private void OnTargetPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(BackupTargetItemViewModel.IsSelected))
                this.NotifySelectionChanged();
        }

        private void NotifySelectionChanged()
        {
            // Selecting in one section locks the other one; clearing the last selection unlocks both.
            var vortexSelected = this.VortexTargets.HasSelection;
            var otherSelected = this.OtherTargets.HasSelection;

            this.VortexTargets.SetLocked(otherSelected && !vortexSelected);
            this.OtherTargets.SetLocked(vortexSelected && !otherSelected);
            this.VortexTargets.NotifySelectionChanged();
            this.OtherTargets.NotifySelectionChanged();

            this.OnPropertyChanged(nameof(this.SelectedTargetsSummary));
            this.OnPropertyChanged(nameof(this.ShowVortexComponents));
            this.OnPropertyChanged(nameof(this.CanUseStaging));
            this.OnPropertyChanged(nameof(this.CanUseGameFolder));
            this.OnPropertyChanged(nameof(this.CanUseFullGame));
            this.OnPropertyChanged(nameof(this.CanUseCustomPaths));
            this.OnPropertyChanged(nameof(this.IsStagingOn));
            this.OnPropertyChanged(nameof(this.IsGameConfigsOn));
            this.OnPropertyChanged(nameof(this.IsGameAdditionsOn));
            this.OnPropertyChanged(nameof(this.IsGameChangesOn));
            this.OnPropertyChanged(nameof(this.IsFullGameOn));
            this.OnPropertyChanged(nameof(this.IsCustomFoldersOn));
            this.OnPropertyChanged(nameof(this.LockedComponentsSummary));
            this.OnPropertyChanged(nameof(this.HasLockedComponents));
        }

        /// <summary>
        /// A component is locked when no selected game can use it. With no selection nothing is locked. When only some of
        /// the selected games can use it, it stays available and the run skips it for the others, with a warning.
        /// </summary>
        private bool AnySelectedGameCan(Func<BackupTargetItemViewModel, bool> canUse)
        {
            var selected = this.Targets.Where(target => target.IsSelected).ToList();

            return selected.Count == 0 || selected.Any(canUse);
        }

        public bool CanUseStaging => this.AnySelectedGameCan(target => target.CanBackUpStaging);

        public bool CanUseGameFolder => this.AnySelectedGameCan(target => target.CanBackUpGameFolder);

        public bool CanUseFullGame => this.AnySelectedGameCan(target => target.CanBackUpFullGame);

        public bool CanUseCustomPaths => this.AnySelectedGameCan(target => target.CanBackUpCustomPaths);

        // What the switches show: a locked one reads Off and is not used, while the user's own choice (Include...) is kept
        // for when the selection allows it again.
        public bool IsStagingOn
        {
            get => this.IncludeStaging && this.CanUseStaging;
            set => this.IncludeStaging = value;
        }

        public bool IsGameConfigsOn
        {
            get => this.IncludeGameConfigs && this.CanUseGameFolder;
            set => this.IncludeGameConfigs = value;
        }

        public bool IsGameAdditionsOn
        {
            get => this.IncludeGameAdditions && this.CanUseGameFolder;
            set => this.IncludeGameAdditions = value;
        }

        public bool IsGameChangesOn
        {
            get => this.IncludeGameChanges && this.CanUseGameFolder;
            set => this.IncludeGameChanges = value;
        }

        public bool IsFullGameOn
        {
            get => this.IncludeFullGame && this.CanUseFullGame;
            set => this.IncludeFullGame = value;
        }

        public bool IsCustomFoldersOn
        {
            get => this.IncludeCustomFolders && this.CanUseCustomPaths;
            set => this.IncludeCustomFolders = value;
        }

        /// <summary>
        /// Why switches are locked for the current selection; empty while none are.
        /// </summary>
        public string LockedComponentsSummary
        {
            get
            {
                List<string> parts = [];

                if (!this.CanUseGameFolder)
                    parts.Add("Game configs, New game files, Changed game files and Full game are locked: no selected game is installed.");
                else if (!this.CanUseFullGame)
                    parts.Add("Full game is locked: no selected game has an export folder.");

                if (this.ShowVortexComponents && !this.CanUseStaging)
                    parts.Add("Staging folders is locked: no selected game has mods in its staging folder.");

                if (!this.CanUseCustomPaths)
                    parts.Add("Custom paths is locked: no selected game has a custom path on this PC.");

                return string.Join(" ", parts);
            }
        }

        public bool HasLockedComponents => this.LockedComponentsSummary.Length > 0;

        /// <summary>
        /// The Vortex components (staging, Vortex AppData) are offered while no game is selected or when Vortex games are
        /// selected. With other games selected they are hidden and not backed up.
        /// </summary>
        public bool ShowVortexComponents => !this.OtherTargets.HasSelection || this.VortexTargets.HasSelection;

        private void RefreshVisibleTargets()
        {
            var filter = this.TargetFilter.Trim();

            this.VortexTargets.Refresh(filter);
            this.OtherTargets.Refresh(filter);

            this.OnPropertyChanged(nameof(this.HasNoVisibleTargets));
            this.NotifySelectionChanged();
        }

        public bool HasNoProfiles => this.Targets.Count == 0;

        public bool HasPausedJob => this.PausedJob is not null;

        private BackupTargetSectionViewModel GetSection(BackupProfile profile)
        {
            if (profile.UsesVortex)
                return this.VortexTargets;

            return this.OtherTargets;
        }

        public string PausedJobMessage
        {
            get
            {
                if (this.PausedJob is null)
                    return string.Empty;

                return $"A previous backup ({Path.GetFileName(this.PausedJob.ArchivePath)}) is incomplete. Files that were in use: {this.PausedJob.FailedFiles.Count}. Close the game and Vortex, then resume.";
            }
        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsStagingOn))]
        public partial bool IncludeStaging { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsGameConfigsOn))]
        public partial bool IncludeGameConfigs { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsGameAdditionsOn))]
        public partial bool IncludeGameAdditions { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsGameChangesOn))]
        public partial bool IncludeGameChanges { get; set; }

        [ObservableProperty]
        public partial bool IncludeVortexAppData { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCustomFoldersOn))]
        public partial bool IncludeCustomFolders { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsFullGameOn))]
        public partial bool IncludeFullGame { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPausedJob))]
        [NotifyPropertyChangedFor(nameof(PausedJobMessage))]
        public partial ActiveBackupJob? PausedJob { get; set; }

        [RelayCommand]
        private Task LoadAsync() => this.RunBusyAsync(async () =>
                {
                    var paths = this.storagePathsProvider.GetPaths();

                    this.settings = await this.settingsStore.LoadAsync(paths.SettingsFilePath);
                    this.allProfiles = [.. (await this.profileStore.LoadAsync(paths.ProfilesFilePath))];

                    this.isApplyingSettings = true;
                    this.HideUninstalledGames = this.settings.ShowOnlyInstalledGames;
                    this.isApplyingSettings = false;

                    var previouslySelected = this.Targets.Where(target => target.IsSelected).Select(target => target.Profile.Id).ToHashSet();

                    foreach (var target in this.Targets)
                        target.PropertyChanged -= this.OnTargetPropertyChanged;

                    this.Targets.Clear();
                    this.VortexTargets.Targets.Clear();
                    this.OtherTargets.Targets.Clear();

                    foreach (var profile in this.allProfiles.OrderBy(profile => profile.GameName, StringComparer.CurrentCultureIgnoreCase))
                    {
                        var target = new BackupTargetItemViewModel(profile, previouslySelected.Contains(profile.Id));
                        target.PropertyChanged += this.OnTargetPropertyChanged;
                        this.Targets.Add(target);
                        this.GetSection(profile).Targets.Add(target);
                    }

                    // A profile switched between Vortex and not Vortex since the last load could leave a mixed selection.
                    if (this.VortexTargets.HasSelection && this.OtherTargets.HasSelection)
                    {
                        foreach (var target in this.OtherTargets.Targets)
                            target.IsSelected = false;
                    }

                    this.OnPropertyChanged(nameof(this.HasNoProfiles));
                    this.StartInstalledGamesCheck();

                    var job = await this.backupJobStateService.LoadAsync(paths.ActiveBackupJobFilePath);

                    this.PausedJob = null;

                    if (job is { IsCompleted: false })
                        this.PausedJob = job;
                });

        [RelayCommand]
        private async Task StartBackupAsync()
        {
            // The locks and the skipped components below must rest on the full check, not on folders merely existing.
            await this.InstalledGamesCheck;

            var selectedTargets = this.Targets.Where(target => target.IsSelected).ToList();
            var selected = selectedTargets.Select(target => target.Profile).ToList();
            var restricted = selectedTargets
                .Where(target => !target.Presence.HasGameFolder || !target.Presence.HasStaging || !target.Presence.HasCustomPaths)
                .ToDictionary(target => target.Profile.Id, target => target.Presence);
            // Hidden Vortex toggles (only non-Vortex games selected) keep their value for later but are not used.
            var vortex = this.ShowVortexComponents;
            var options = new BackupOptions(
                this.IsStagingOn && vortex,
                this.IsGameConfigsOn,
                this.IncludeVortexAppData && vortex,
                this.IsCustomFoldersOn,
                IncludeGameChanges: this.IsGameChangesOn,
                IncludeGameAdditions: this.IsGameAdditionsOn,
                IncludeFullGame: this.IsFullGameOn);

            if (restricted.Count > 0)
                options = options with { RestrictedGames = restricted };

            if (selected.Count == 0)
            {
                this.ReportError("Backup: select at least one profile.");
                return;
            }

            if (selected.Any(profile => profile.UsesVortex) && selected.Any(profile => !profile.UsesVortex))
            {
                this.ReportError("Backup: back up games managed by Vortex and other games in separate runs. Clear the selection of one group first.");
                return;
            }

            if (!options.HasAnyComponent)
            {
                this.ReportError("Backup: select at least one component to back up.");
                return;
            }

            if (this.settings is null || (options.UsesBackupDestination && string.IsNullOrWhiteSpace(this.settings.GoogleDriveBackupPath)))
            {
                this.ReportError("Backup: the backup destination folder is not configured. Set it on the Settings page.");
                return;
            }

            if (options.IncludeVortexAppData && this.vortexProcessService.IsVortexRunning()
                && !this.confirmationService.Confirm(
                    "Vortex is running",
                    "Vortex is running. It keeps its database in the AppData folder open and keeps writing to it, so the Vortex AppData backup may be inconsistent or miss locked files. Close Vortex first for a reliable backup.\n\nBack up anyway?"))
                return;

            // Asked before the paused job is discarded, so saying no here changes nothing.
            if (options.IncludeFullGame && !await this.ConfirmDeletingFullGameArchivesAsync([.. selectedTargets.Where(target => target.CanBackUpGameFolder).Select(target => target.Profile)]))
                return;

            if (this.PausedJob is not null)
            {
                if (!this.confirmationService.Confirm("Paused job exists", "A previous backup is incomplete. Starting a new backup discards it (the already created archives stay on disk). Continue?"))
                    return;

                await this.DiscardPausedJobCoreAsync();
                this.ReportWarning("The paused backup job was discarded.");
            }

            var settings = this.settings;

            await this.RunOperationAsync("Backup", async scope =>
            {
                this.ReportInfo($"Profiles: {string.Join(", ", selected.Select(profile => profile.GameName))}. Components: {DescribeComponents(options)}. Destination: {settings.GoogleDriveBackupPath}");

                var batch = await Task.Run(() => this.backupJobRunner.RunBackupAsync(selected, options, settings, scope, scope.CancellationToken), scope.CancellationToken);

                await this.ReloadPausedJobAsync();
                this.ReportBackupResult(batch, settings);

                // Only the games are deselected, after the backup ran to the end (also when some files were locked and
                // Continue Backup is offered); the component toggles stay as they are. A cancelled or failed backup keeps
                // the games selected so it can be retried.
                this.ClearTargetSelection();
            });
        }

        /// <summary>
        /// Lists the old archives once, before the run. The destination is often a cloud drive, so this stays off the UI thread.
        /// </summary>
        private async Task<bool> ConfirmDeletingFullGameArchivesAsync(IReadOnlyList<BackupProfile> selected)
        {
            var existing = await Task.Run(() => this.backupJobRunner.FindExistingFullGameArchives(selected));

            if (existing.Count == 0)
                return true;

            var list = string.Join("\n", existing.Select(archive => $"{archive.ArchivePath} ({FormatSize(archive.Length)})"));

            return this.confirmationService.Confirm(
                "Delete old full game archives",
                $"These archives will be deleted before the new ones are written, not overwritten, so a cloud drive does not download them first:\n\n{list}\n\nIf the backup fails or is cancelled, that game has no archive until you run it again. A deleted file on Google Drive goes to its trash and normally counts against your storage until it is emptied.\n\nContinue?");
        }

        private static string FormatSize(long bytes)
        {
            string[] units = ["B", "KB", "MB", "GB", "TB"];
            double value = bytes;
            var unit = 0;

            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            if (unit == 0)
                return $"{bytes:N0} B";

            return $"{value:0.0} {units[unit]}";
        }

        [RelayCommand]
        private async Task ResumeAsync()
        {
            if (this.PausedJob is null || this.settings is null)
                return;

            var job = this.PausedJob;
            var settings = this.settings;

            await this.RunOperationAsync("Continue Backup", async scope =>
            {
                this.ReportInfo($"Retrying {job.FailedFiles.Count:N0} file(s) that were in use.");

                var batch = await Task.Run(() => this.backupJobRunner.ResumeBackupAsync(job, settings, scope, scope.CancellationToken), scope.CancellationToken);

                await this.ReloadPausedJobAsync();

                if (batch.IsComplete)
                {
                    this.ReportSuccess($"Continue Backup finished: {batch.FilesArchived:N0} missing file(s) were added. The backup is complete.");
                }
                else
                {
                    this.ReportInfo($"Continue Backup: {batch.FilesArchived:N0} file(s) were added.");
                    this.ReportFailedFiles([.. batch.FailedFiles.Select(file => file.SourcePath)], "file(s) are still in use. Close the game or Vortex and select Continue Backup again");
                }
            });
        }

        [RelayCommand]
        private async Task DiscardPausedJobAsync()
        {
            if (this.PausedJob is null || !this.CanStartOperation)
                return;

            if (!this.confirmationService.Confirm("Discard paused job", "The locked files will not be added to that backup. Discard the paused job?"))
                return;

            await this.DiscardPausedJobCoreAsync();
            this.ReportWarning("The paused backup job was discarded.");
        }

        private void ReportBackupResult(BackupBatchResult batch, AppSettings settings)
        {
            foreach (var result in batch.Results)
            {
                if (result.FullGameArchivePath is null)
                    this.ReportInfo($"{result.GameName}: {result.FilesArchived:N0} file(s) written, snapshot {result.BackupDirectory}");
                else
                    this.ReportInfo($"{result.GameName}: {result.FilesArchived:N0} file(s) written, full game archive {result.FullGameArchivePath}");

                if (result.IgnoredFiles > 0)
                    this.ReportInfo($"{result.GameName}: game folder ignore list skipped {result.IgnoredFiles:N0} file(s), e.g. {string.Join(", ", result.IgnoredExamples)}");
            }

            foreach (var warning in batch.Results.SelectMany(result => result.Warnings).Concat(batch.Warnings))
                this.ReportWarning(warning);

            if (batch.Results.All(result => result.FullGameArchivePath is not null))
                this.ReportSuccess($"Backup finished: {batch.FilesArchived:N0} file(s) written to the full game archive(s).");
            else
                this.ReportSuccess($"Backup finished: {batch.ModsArchived:N0} changed/new mod(s) archived, {batch.ModsReused:N0} unchanged mod archive(s) reused, {batch.ModsRemoved:N0} removed mod(s) omitted from the new snapshot; {batch.FilesArchived:N0} file(s) written to {settings.GoogleDriveBackupPath}.");

            if (batch.FailedFiles.Count > 0)
                this.ReportFailedFiles([.. batch.FailedFiles.Select(file => file.SourcePath)], "file(s) were in use and are missing from the archives. Close the game or Vortex, then select Continue Backup on the Backup page");
        }

        private static string DescribeComponents(BackupOptions options)
        {
            List<string> names = [];

            if (options.IncludeStaging)
                names.Add("staging");

            if (options.IncludeGameConfigs)
                names.Add("game configs");

            if (options.IncludeGameAdditions)
                names.Add("new game files");

            if (options.IncludeGameChanges)
                names.Add("changed game files");

            if (options.IncludeVortexAppData)
                names.Add("Vortex AppData");

            if (options.IncludeCustomFolders)
                names.Add("custom paths");

            if (options.IncludeFullGame)
                names.Add("full game");

            return string.Join(", ", names);
        }

        private async Task DiscardPausedJobCoreAsync()
        {
            await this.backupJobStateService.DeleteAsync(this.storagePathsProvider.GetPaths().ActiveBackupJobFilePath);

            this.PausedJob = null;
        }

        private async Task ReloadPausedJobAsync()
        {
            var job = await this.backupJobStateService.LoadAsync(this.storagePathsProvider.GetPaths().ActiveBackupJobFilePath);

            this.PausedJob = null;

            if (job is { IsCompleted: false })
                this.PausedJob = job;
        }
    }
}