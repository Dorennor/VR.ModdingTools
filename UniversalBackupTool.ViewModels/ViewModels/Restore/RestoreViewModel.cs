using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using UniversalBackupTool.Interface.Interfaces.Backups;
using UniversalBackupTool.Interface.Interfaces.Dialogs;
using UniversalBackupTool.Interface.Interfaces.Operations;
using UniversalBackupTool.Interface.Interfaces.Paths;
using UniversalBackupTool.Interface.Interfaces.Profiles;
using UniversalBackupTool.Interface.Interfaces.Settings;
using UniversalBackupTool.Interface.Interfaces.Storage;
using UniversalBackupTool.Interface.Interfaces.Vortex;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Profiles;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.ViewModel.ViewModels.Base;

namespace UniversalBackupTool.ViewModel.ViewModels.Restore
{
    public partial class RestoreViewModel : BasicViewModel
    {
        private static readonly BackupComponent[] ComponentOrder =
        [
            BackupComponent.StagingFolders,
            BackupComponent.GameConfigs,
            BackupComponent.GameAdditions,
            BackupComponent.GameChanges,
            BackupComponent.VortexAppData,
            BackupComponent.CustomFolders
        ];

        private readonly IProfileStore profileStore;
        private readonly ISettingsStore settingsStore;
        private readonly IAppStoragePathsProvider storagePathsProvider;
        private readonly IRestoreService restoreService;
        private readonly IFolderPickerService folderPickerService;
        private readonly IConfirmationService confirmationService;
        private readonly IPathDriveService pathDriveService;
        private readonly IVortexProcessService vortexProcessService;

        private AppSettings? settings;
        private List<BackupProfile> allProfiles = [];
        private BackupManifest? restoreManifest;
        private int backupListVersion;

        public RestoreViewModel(
            IProfileStore profileStore,
            ISettingsStore settingsStore,
            IAppStoragePathsProvider storagePathsProvider,
            IRestoreService restoreService,
            IFolderPickerService folderPickerService,
            IConfirmationService confirmationService,
            IPathDriveService pathDriveService,
            IVortexProcessService vortexProcessService,
            IOperationCoordinator operationCoordinator,
            IOperationOutputService operationOutputService)
            : base(operationOutputService, operationCoordinator)
        {
            this.profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
            this.settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
            this.storagePathsProvider = storagePathsProvider ?? throw new ArgumentNullException(nameof(storagePathsProvider));
            this.restoreService = restoreService ?? throw new ArgumentNullException(nameof(restoreService));
            this.folderPickerService = folderPickerService ?? throw new ArgumentNullException(nameof(folderPickerService));
            this.confirmationService = confirmationService ?? throw new ArgumentNullException(nameof(confirmationService));
            this.pathDriveService = pathDriveService ?? throw new ArgumentNullException(nameof(pathDriveService));
            this.vortexProcessService = vortexProcessService ?? throw new ArgumentNullException(nameof(vortexProcessService));

            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(this.RestoreStagingDrive)
                    or nameof(this.RestoreGameConfigsDrive)
                    or nameof(this.RestoreAppDataDrive)
                    or nameof(this.RestoreCustomFoldersDrive))
                    this.RefreshRestorePlan();
            };
        }

        /// <summary>
        /// Every profile, whether or not the game is on this PC (a restore is how it comes back), and the shared Vortex
        /// AppData backups while any game uses Vortex.
        /// </summary>
        public ObservableCollection<RestoreGameOption> Games { get; } = [];

        [ObservableProperty]
        public partial RestoreGameOption? SelectedGame { get; set; }

        partial void OnSelectedGameChanged(RestoreGameOption? value)
        {
            ClearChosenBackup();
            BackupGroups.Clear();
            BackupListLoad = RefreshBackupListAsync();
        }

        public ObservableCollection<RestoreBackupGroup> BackupGroups { get; } = [];

        /// <summary>
        /// Why the list has no rows; empty while it has some.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasBackupListMessage))]
        public partial string BackupListMessage { get; set; } = string.Empty;

        public bool HasBackupListMessage => this.BackupListMessage.Length > 0;

        /// <summary>
        /// The running or last search for backups, which does not keep the page busy; lets a caller wait for its result.
        /// </summary>
        public Task BackupListLoad { get; private set; } = Task.CompletedTask;

        public ObservableCollection<string> RestorePlanLines { get; } = [];

        public IReadOnlyList<string> AvailableDrives { get; } = [.. DriveInfo.GetDrives()
            .Where(drive => drive.IsReady)
            .Select(drive => drive.Name[..2])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(drive => drive, StringComparer.OrdinalIgnoreCase)];

        public bool HasRestoreManifest => this.RestoreSummary is not null;

        [ObservableProperty]
        public partial string? RestoreFolderPath { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasRestoreManifest))]
        public partial string? RestoreSummary { get; set; }

        [ObservableProperty]
        public partial bool RestoreHasStaging { get; set; }

        [ObservableProperty]
        public partial bool RestoreHasGameConfigs { get; set; }

        [ObservableProperty]
        public partial bool RestoreHasGameAdditions { get; set; }

        [ObservableProperty]
        public partial bool RestoreHasGameChanges { get; set; }

        [ObservableProperty]
        public partial bool RestoreHasAppData { get; set; }

        [ObservableProperty]
        public partial bool RestoreHasCustomFolders { get; set; }

        [ObservableProperty]
        public partial bool RestoreStaging { get; set; } = true;

        [ObservableProperty]
        public partial bool RestoreGameConfigs { get; set; } = true;

        [ObservableProperty]
        public partial bool RestoreGameAdditions { get; set; } = true;

        [ObservableProperty]
        public partial bool RestoreGameChanges { get; set; } = true;

        [ObservableProperty]
        public partial bool RestoreAppData { get; set; } = true;

        [ObservableProperty]
        public partial bool RestoreCustomFolders { get; set; } = true;

        private string? restoreStagingDrive;

        public string? RestoreStagingDrive
        {
            get => this.restoreStagingDrive;
            set => this.SetProperty(ref this.restoreStagingDrive, value);
        }

        private string? restoreGameConfigsDrive;

        /// <summary>
        /// Drive of the game folder, shared by both game folder components (Game configs, New game files and Changed game files).
        /// </summary>
        public string? RestoreGameConfigsDrive
        {
            get => this.restoreGameConfigsDrive;
            set => this.SetProperty(ref this.restoreGameConfigsDrive, value);
        }

        private string? restoreAppDataDrive;

        public string? RestoreAppDataDrive
        {
            get => this.restoreAppDataDrive;
            set => this.SetProperty(ref this.restoreAppDataDrive, value);
        }

        private string? restoreCustomFoldersDrive;

        public string? RestoreCustomFoldersDrive
        {
            get => this.restoreCustomFoldersDrive;
            set => this.SetProperty(ref this.restoreCustomFoldersDrive, value);
        }

        partial void OnRestoreStagingChanged(bool value) => RefreshRestorePlan();

        partial void OnRestoreGameConfigsChanged(bool value) => RefreshRestorePlan();

        partial void OnRestoreGameAdditionsChanged(bool value) => RefreshRestorePlan();

        partial void OnRestoreGameChangesChanged(bool value) => RefreshRestorePlan();

        partial void OnRestoreAppDataChanged(bool value) => RefreshRestorePlan();

        partial void OnRestoreCustomFoldersChanged(bool value) => RefreshRestorePlan();

        [RelayCommand]
        private Task LoadAsync() => this.RunBusyAsync(async () =>
                {
                    var paths = this.storagePathsProvider.GetPaths();

                    this.settings = await this.settingsStore.LoadAsync(paths.SettingsFilePath);
                    this.allProfiles = [.. (await this.profileStore.LoadAsync(paths.ProfilesFilePath))];

                    this.UpdateGames();

                    if (this.RestoreFolderPath is not null && !Directory.Exists(this.RestoreFolderPath))
                        this.ClearChosenBackup();

                    this.RefreshRestorePlan();

                    this.BackupListLoad = this.RefreshBackupListAsync();
                });

        /// <summary>
        /// Rebuilds the game picker only when its entries changed, so returning to the page keeps the chosen game and backup.
        /// </summary>
        private void UpdateGames()
        {
            var games = this.allProfiles
                .OrderBy(profile => profile.GameName, StringComparer.CurrentCultureIgnoreCase)
                .Select(profile => new RestoreGameOption(profile.GameName, profile.GameName))
                .Distinct()
                .ToList();

            if (this.allProfiles.Any(profile => profile.UsesVortex))
                games.Add(new RestoreGameOption($"{VortexAppDataBackup.DisplayName} (all games)", VortexAppDataBackup.FolderName));

            if (this.Games.SequenceEqual(games))
                return;

            var previous = this.SelectedGame;

            this.Games.Clear();

            foreach (var game in games)
                this.Games.Add(game);

            this.SelectedGame = games.FirstOrDefault(game => game == previous);
        }

        private async Task RefreshBackupListAsync()
        {
            var version = ++this.backupListVersion;
            var game = this.SelectedGame;
            var backupRoot = this.settings?.GoogleDriveBackupPath;

            if (game is null)
            {
                this.BackupGroups.Clear();
                this.BackupListMessage = "Choose a game to see its backups.";

                if (this.Games.Count == 0)
                    this.BackupListMessage = "No profiles yet. Add one on the Profiles page.";

                return;
            }

            if (string.IsNullOrWhiteSpace(backupRoot))
            {
                this.BackupGroups.Clear();
                this.BackupListMessage = "The backup destination folder is not configured. Set it on the Settings page.";

                return;
            }

            if (this.BackupGroups.Count == 0)
                this.BackupListMessage = $"Looking for backups of {game.DisplayName}...";

            try
            {
                var backups = await this.restoreService.FindBackupsAsync(backupRoot, game.GameName);

                // Another game was chosen or the page was opened again meanwhile; the newer search decides.
                if (version != this.backupListVersion)
                    return;

                this.BackupGroups.Clear();

                foreach (var group in GroupByComponent(backups))
                    this.BackupGroups.Add(group);

                this.BackupListMessage = string.Empty;

                if (backups.Count == 0)
                    this.BackupListMessage = $"No backups of {game.DisplayName} found in {backupRoot}.";
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (version != this.backupListVersion)
                    return;

                this.BackupGroups.Clear();
                this.BackupListMessage = $"The backups of {game.DisplayName} could not be read: {exception.Message}";
            }
        }

        /// <summary>
        /// Every backup holds one component, except older ones made as a single archive, which come last.
        /// </summary>
        private static List<RestoreBackupGroup> GroupByComponent(IReadOnlyList<LocatedBackupManifest> backups)
        {
            return [.. backups
                .GroupBy(backup => GetOnlyComponent(backup.Manifest))
                .OrderBy(group => GetGroupOrder(group.Key))
                .Select(group => new RestoreBackupGroup(GetGroupLabel(group.Key), [.. group.Select(backup => new RestoreBackupItem(backup.Directory, backup.Manifest))]))];
        }

        /// <summary>
        /// Groups follow <see cref="ComponentOrder"/>; backups with several components (older versions) come last.
        /// </summary>
        private static int GetGroupOrder(BackupComponent? component)
        {
            if (component is null)
                return ComponentOrder.Length;

            return Array.IndexOf(ComponentOrder, component.Value);
        }

        private static string GetGroupLabel(BackupComponent? component)
        {
            if (component is null)
                return "Several components";

            return GetComponentLabel(component.Value);
        }

        private static BackupComponent? GetOnlyComponent(BackupManifest manifest)
        {
            var components = manifest.Units.Select(unit => unit.Component).Distinct().ToList();

            if (components.Count == 1)
                return components[0];

            return null;
        }

        private static string GetComponentLabel(BackupComponent component)
        {
            switch (component)
            {
                case BackupComponent.StagingFolders:
                    return "Staging folders";

                case BackupComponent.GameConfigs:
                    return "Game configs";

                case BackupComponent.GameAdditions:
                    return "New game files";

                case BackupComponent.GameChanges:
                    return "Changed game files";

                case BackupComponent.VortexAppData:
                    return "Vortex AppData";

                default:
                    return "Custom paths";
            }
        }

        [RelayCommand]
        private void SelectBackup(RestoreBackupItem backup) => this.ShowRestoreOptions(backup.Folder, backup.Manifest);

        [RelayCommand]
        private Task BrowseRestoreFolderAsync() => this.RunBusyAsync(async () =>
                {
                    var selectedPath = this.folderPickerService.PickFolder(this.RestoreFolderPath ?? this.settings?.GoogleDriveBackupPath);

                    if (string.IsNullOrWhiteSpace(selectedPath))
                        return;

                    var manifest = await this.restoreService.ReadManifestAsync(selectedPath);

                    if (manifest is null)
                    {
                        this.ReportError($"No valid {BackupManifest.FileName} found in {selectedPath}. Select a single dated backup folder created by this tool (for example ...\\Game\\staging\\2024-01-31_12-00-00).");
                        return;
                    }

                    this.ShowRestoreOptions(selectedPath, manifest);
                });

        private void ShowRestoreOptions(string folder, BackupManifest manifest)
        {
            this.restoreManifest = manifest;

            this.RestoreHasStaging = manifest.Units.Any(unit => unit.Component == BackupComponent.StagingFolders);
            this.RestoreHasGameConfigs = manifest.Units.Any(unit => unit.Component == BackupComponent.GameConfigs);
            this.RestoreHasGameAdditions = manifest.Units.Any(unit => unit.Component == BackupComponent.GameAdditions);
            this.RestoreHasGameChanges = manifest.Units.Any(unit => unit.Component == BackupComponent.GameChanges);
            this.RestoreHasAppData = manifest.Units.Any(unit => unit.Component == BackupComponent.VortexAppData);
            this.RestoreHasCustomFolders = manifest.Units.Any(unit => unit.Component == BackupComponent.CustomFolders);

            // A switch turned off for the backup chosen before must not silently carry over to this one.
            this.RestoreStaging = true;
            this.RestoreGameConfigs = true;
            this.RestoreGameAdditions = true;
            this.RestoreGameChanges = true;
            this.RestoreAppData = true;
            this.RestoreCustomFolders = true;

            var backupName = manifest.GameName;

            if (VortexAppDataBackup.IsSharedBackup(manifest.ProfileId))
                backupName = $"{VortexAppDataBackup.DisplayName} (all games)";

            this.RestoreSummary = $"{backupName}, created {manifest.CreatedAt:g}";

            if (manifest.IsMonolithic)
                this.RestoreSummary += ", single archive";

            this.ApplyRestoreDriveDefaults();

            this.RefreshRestorePlan();
            this.RestoreFolderPath = folder;
            this.ReportInfo($"Backup selected for restore: {this.RestoreSummary} ({folder}).");
        }

        private void ClearChosenBackup()
        {
            this.restoreManifest = null;
            this.RestoreFolderPath = null;
            this.RestoreSummary = null;
            this.RestorePlanLines.Clear();
        }

        [RelayCommand]
        private async Task RestoreAsync()
        {
            var plan = this.BuildCurrentPlan();

            if (this.restoreManifest is null || this.RestoreFolderPath is null || plan.Count == 0)
            {
                this.ReportError("Restore: select a backup folder and at least one component to restore.");
                return;
            }

            var restoresAppData = plan.Any(item => item.Unit.Component == BackupComponent.VortexAppData);

            if (restoresAppData && this.vortexProcessService.IsVortexRunning())
            {
                this.ReportError("Restore: Vortex is running. Close Vortex before restoring the Vortex AppData folder: it keeps its database open and would overwrite the restored data.");
                return;
            }

            var destinations = string.Join(Environment.NewLine, plan.Select(item => item.RootPath).Distinct(StringComparer.OrdinalIgnoreCase));
            var appDataNote = string.Empty;

            if (restoresAppData)
                appDataNote = "\n\nThe Vortex AppData folder is shared by all games: Vortex's mod lists, profiles, load orders and settings of EVERY game return to the state of this backup.";

            var confirmed = this.confirmationService.Confirm(
                "Restore backup",
                $"Files in these locations will be overwritten:\n{destinations}{appDataNote}\n\nFiles that would be replaced are saved to a Safety Backup first. Continue?");

            if (!confirmed)
                return;

            var folder = this.RestoreFolderPath;
            var summary = this.RestoreSummary;
            var planLines = this.RestorePlanLines.ToList();
            var ignorePatterns = this.GetRestoreIgnorePatterns(this.restoreManifest);

            await this.RunOperationAsync("Restore", async scope =>
            {
                this.ReportInfo($"Restoring {summary} from {folder}");

                foreach (var line in planLines)
                    this.ReportInfo("    " + line);

                var result = await Task.Run(() => this.restoreService.RestoreAsync(folder, plan, scope, scope.CancellationToken, ignorePatterns), scope.CancellationToken);

                if (result.IgnoredFiles > 0)
                    this.ReportInfo($"Game folder ignore list: {result.IgnoredFiles:N0} file(s) in the backup match the ignore patterns and were not restored.");

                if (result.SafetyBackupPath is not null)
                    this.ReportInfo($"Files that were replaced were saved to {result.SafetyBackupPath}");

                this.ReportSuccess($"Restore finished: {result.FilesRestored:N0} file(s) restored.");

                if (result.FailedPaths.Count > 0)
                    this.ReportFailedFiles(result.FailedPaths, "file(s) could not be restored (in use or access denied)");
            });
        }

        /// <summary>
        /// The global ignore patterns apply to a restore exactly like to a backup: only when the matching profile uses the
        /// ignore list (a backup without a matching profile uses it too, the default for profiles).
        /// </summary>
        private IReadOnlyCollection<string> GetRestoreIgnorePatterns(BackupManifest? manifest)
        {
            if (manifest is null || this.settings is null)
                return [];

            var profile = this.allProfiles.FirstOrDefault(candidate => candidate.Id == manifest.ProfileId)
                ?? this.allProfiles.FirstOrDefault(candidate => string.Equals(candidate.GameName, manifest.GameName, StringComparison.OrdinalIgnoreCase));

            if (profile is { UseIgnoreList: false })
                return [];

            return this.settings.GlobalIgnorePatterns;
        }

        private List<RestorePlanItem> BuildCurrentPlan()
        {
            if (this.restoreManifest is null)
                return [];

            List<BackupComponent> components = [];

            if (this.RestoreHasStaging && this.RestoreStaging)
                components.Add(BackupComponent.StagingFolders);

            if (this.RestoreHasGameConfigs && this.RestoreGameConfigs)
                components.Add(BackupComponent.GameConfigs);

            if (this.RestoreHasGameAdditions && this.RestoreGameAdditions)
                components.Add(BackupComponent.GameAdditions);

            if (this.RestoreHasGameChanges && this.RestoreGameChanges)
                components.Add(BackupComponent.GameChanges);

            if (this.RestoreHasAppData && this.RestoreAppData)
                components.Add(BackupComponent.VortexAppData);

            if (this.RestoreHasCustomFolders && this.RestoreCustomFolders)
                components.Add(BackupComponent.CustomFolders);

            var adjustedProfiles = this.ApplyRestoreDriveOverrides(this.allProfiles);
            var appDataPath = this.ReplaceDriveIfRequested(this.settings?.VortexAppDataPath, this.RestoreAppDataDrive);

            return [.. this.restoreService.BuildPlan(this.restoreManifest, adjustedProfiles, components, appDataPath)];
        }

        private void ApplyRestoreDriveDefaults()
        {
            if (this.restoreManifest is null)
                return;

            var defaultPlan = this.restoreService.BuildPlan(this.restoreManifest, this.allProfiles, [
                BackupComponent.StagingFolders,
                BackupComponent.GameConfigs,
                BackupComponent.GameAdditions,
                BackupComponent.GameChanges,
                BackupComponent.VortexAppData,
                BackupComponent.CustomFolders], this.settings?.VortexAppDataPath).ToList();

            this.RestoreStagingDrive = this.GetDefaultDrive(defaultPlan, component => component == BackupComponent.StagingFolders);
            this.RestoreGameConfigsDrive = this.GetDefaultDrive(defaultPlan, component => component is BackupComponent.GameConfigs or BackupComponent.GameAdditions or BackupComponent.GameChanges);
            this.RestoreAppDataDrive = this.GetDefaultDrive(defaultPlan, component => component == BackupComponent.VortexAppData);
            this.RestoreCustomFoldersDrive = this.GetDefaultDrive(defaultPlan, component => component == BackupComponent.CustomFolders);
        }

        /// <summary>
        /// The drive of the first planned item of the components, or null when the backup has none of them.
        /// </summary>
        private string? GetDefaultDrive(List<RestorePlanItem> plan, Func<BackupComponent, bool> isComponent)
        {
            var item = plan.FirstOrDefault(candidate => isComponent(candidate.Unit.Component));

            if (item is null)
                return null;

            return this.pathDriveService.GetDrive(item.RootPath);
        }

        private IReadOnlyList<BackupProfile> ApplyRestoreDriveOverrides(IReadOnlyList<BackupProfile> profiles)
        {
            return [.. profiles.Select(profile => profile with
            {
                VortexStagingPath = this.ReplaceDriveIfRequested(profile.VortexStagingPath, this.RestoreStagingDrive),
                GameRootPath = this.ReplaceDriveIfRequested(profile.GameRootPath, this.RestoreGameConfigsDrive),
                CustomFolders = [.. profile.CustomFolders.Select(path => this.ReplaceDriveIfRequested(path, this.RestoreCustomFoldersDrive))]
            })];
        }

        [return: NotNullIfNotNull(nameof(path))]
        private string? ReplaceDriveIfRequested(string? path, string? selectedDrive)
        {
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(selectedDrive))
                return path;

            var currentDrive = this.pathDriveService.GetDrive(path);

            if (currentDrive is null || string.Equals(currentDrive, selectedDrive, StringComparison.OrdinalIgnoreCase))
                return path;

            return this.pathDriveService.ReplaceDrive(path, selectedDrive);
        }

        private void RefreshRestorePlan()
        {
            this.RestorePlanLines.Clear();

            foreach (var group in this.BuildCurrentPlan().GroupBy(item => (item.Unit.Component, item.RootPath, item.UsesOriginalPath)))
            {
                var label = GetComponentLabel(group.Key.Component);
                var note = string.Empty;

                if (group.Key.UsesOriginalPath)
                    note = " (path from the backup, no matching profile path)";

                this.RestorePlanLines.Add($"{label}: {group.Count()} archive part(s) → {group.Key.RootPath}{note}");
            }
        }
    }
}