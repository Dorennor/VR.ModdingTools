using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using UniversalBackupTool.Interface.Interfaces.Dialogs;
using UniversalBackupTool.Interface.Interfaces.Operations;
using UniversalBackupTool.Interface.Interfaces.Paths;
using UniversalBackupTool.Interface.Interfaces.Profiles;
using UniversalBackupTool.Interface.Interfaces.Settings;
using UniversalBackupTool.Interface.Interfaces.Storage;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Profiles;
using UniversalBackupTool.ViewModel.ViewModels.Base;

namespace UniversalBackupTool.ViewModel.ViewModels.Dashboard
{
    public partial class DashboardViewModel : BasicViewModel
    {
        private readonly IProfileStore profileStore;
        private readonly ISettingsStore settingsStore;
        private readonly IPathDriveService pathDriveService;
        private readonly ISystemPathsProvider systemPathsProvider;
        private readonly IAppStoragePathsProvider storagePathsProvider;
        private readonly IFolderPickerService folderPickerService;
        private readonly IFilePickerService filePickerService;

        private Guid? editingProfileId;
        private BackupProfile? editingOriginal;
        private bool isApplyingSettings;

        public DashboardViewModel(
            IProfileStore profileStore,
            ISettingsStore settingsStore,
            IPathDriveService pathDriveService,
            ISystemPathsProvider systemPathsProvider,
            IAppStoragePathsProvider storagePathsProvider,
            IFolderPickerService folderPickerService,
            IFilePickerService filePickerService,
            IOperationCoordinator operationCoordinator,
            IOperationOutputService operationOutputService)
            : base(operationOutputService, operationCoordinator)
        {
            this.profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
            this.settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
            this.pathDriveService = pathDriveService ?? throw new ArgumentNullException(nameof(pathDriveService));
            this.systemPathsProvider = systemPathsProvider ?? throw new ArgumentNullException(nameof(systemPathsProvider));
            this.storagePathsProvider = storagePathsProvider ?? throw new ArgumentNullException(nameof(storagePathsProvider));
            this.folderPickerService = folderPickerService ?? throw new ArgumentNullException(nameof(folderPickerService));
            this.filePickerService = filePickerService ?? throw new ArgumentNullException(nameof(filePickerService));

            this.AvailableDrives = this.systemPathsProvider.GetAvailableDrives();
            this.EditCustomPaths.CollectionChanged += (_, _) => this.OnPropertyChanged(nameof(this.HasNoEditCustomPaths));
        }

        /// <summary>
        /// Custom paths of the profile being edited: folders or single files, each backed up as its own unit.
        /// </summary>
        public ObservableCollection<CustomPathItemViewModel> EditCustomPaths { get; } = [];

        public bool HasNoEditCustomPaths => this.EditCustomPaths.Count == 0;

        public ObservableCollection<ProfileItemViewModel> Profiles { get; } = [];

        public IReadOnlyList<string> AvailableDrives { get; }

        public bool HasNoProfiles => this.Profiles.Count == 0;

        /// <summary>
        /// Shows each profile as a single row with its name and buttons, so a long list stays easy to scan.
        /// </summary>
        [ObservableProperty]
        public partial bool IsCompactView { get; set; }

        /// <summary>
        /// The running or last save of <see cref="IsCompactView"/>; lets a caller wait for it.
        /// </summary>
        public Task CompactViewSave { get; private set; } = Task.CompletedTask;

        partial void OnIsCompactViewChanged(bool value)
        {
            if (!this.isApplyingSettings)
                CompactViewSave = SaveCompactViewAsync(CompactViewSave, value);
        }

        /// <summary>
        /// Waits for the previous save, so quick clicks cannot collide on the file and the last click wins. Starts from the
        /// stored file so nothing else in it is overwritten.
        /// </summary>
        private async Task SaveCompactViewAsync(Task previousSave, bool value)
        {
            await previousSave;

            try
            {
                var path = this.storagePathsProvider.GetPaths().SettingsFilePath;
                var settings = await this.settingsStore.LoadAsync(path) with { CompactProfilesView = value };

                await this.settingsStore.SaveAsync(path, settings);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                this.ReportWarning($"The \"Compact view\" choice could not be saved: {exception.Message}");
            }
        }

        /// <summary>
        /// A settings file that cannot be read only costs the remembered view; the profiles below still load.
        /// </summary>
        private async Task LoadCompactViewAsync()
        {
            await this.CompactViewSave;

            try
            {
                var settings = await this.settingsStore.LoadAsync(this.storagePathsProvider.GetPaths().SettingsFilePath);

                this.isApplyingSettings = true;
                this.IsCompactView = settings.CompactProfilesView;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                this.ReportWarning($"The \"Compact view\" choice could not be read: {exception.Message}");
            }
            finally
            {
                this.isApplyingSettings = false;
            }
        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(EditorTitle))]
        public partial bool IsEditing { get; set; }

        [ObservableProperty]
        public partial string EditGameName { get; set; } = string.Empty;

        /// <summary>
        /// Off for games whose mods Vortex does not manage: the staging row is hidden and not saved.
        /// </summary>
        [ObservableProperty]
        public partial bool EditUsesVortex { get; set; } = true;

        [ObservableProperty]
        public partial string EditVortexStagingPath { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string EditGameRootPath { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool EditUseIgnoreList { get; set; } = true;

        [ObservableProperty]
        public partial bool EditUseFullGameExportPath { get; set; }

        [ObservableProperty]
        public partial string EditFullGameExportPath { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool IsFindVisible { get; set; }

        [ObservableProperty]
        public partial ProfilePathEntry? SelectedFindPath { get; set; }

        [ObservableProperty]
        public partial string? SelectedCandidate { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasFindMessage))]
        public partial string? FindMessage { get; set; }

        public ObservableCollection<ProfilePathEntry> FindablePaths { get; } = [];

        public ObservableCollection<string> FoundCandidates { get; } = [];

        public bool HasFindMessage => !string.IsNullOrEmpty(this.FindMessage);

        public bool HasCandidates => this.FoundCandidates.Count > 0;

        public string EditorTitle
        {
            get
            {
                if (this.editingProfileId is null)
                    return "New Profile";

                return "Edit Profile";
            }
        }

        public string? EditVortexStagingDrive
        {
            get => this.pathDriveService.GetDrive(this.EditVortexStagingPath);
            set => this.SwapDrive(value, this.EditVortexStagingPath, path => this.EditVortexStagingPath = path, nameof(this.EditVortexStagingDrive));
        }

        public string? EditGameRootDrive
        {
            get => this.pathDriveService.GetDrive(this.EditGameRootPath);
            set => this.SwapDrive(value, this.EditGameRootPath, path => this.EditGameRootPath = path, nameof(this.EditGameRootDrive));
        }

        public string? EditFullGameExportDrive
        {
            get => this.pathDriveService.GetDrive(this.EditFullGameExportPath);
            set => this.SwapDrive(value, this.EditFullGameExportPath, path => this.EditFullGameExportPath = path, nameof(this.EditFullGameExportDrive));
        }

        private string ProfilesFilePath => this.storagePathsProvider.GetPaths().ProfilesFilePath;

        partial void OnEditVortexStagingPathChanged(string value) => OnPropertyChanged(nameof(EditVortexStagingDrive));

        partial void OnEditGameRootPathChanged(string value) => OnPropertyChanged(nameof(EditGameRootDrive));

        partial void OnEditFullGameExportPathChanged(string value) => OnPropertyChanged(nameof(EditFullGameExportDrive));

        partial void OnSelectedFindPathChanged(ProfilePathEntry? value) => ClearFindResults();

        [RelayCommand]
        private Task LoadAsync() => this.RunBusyAsync(async () =>
                {
                    await this.LoadCompactViewAsync();

                    var profiles = await this.profileStore.LoadAsync(this.ProfilesFilePath);

                    this.ReplaceProfiles(profiles);
                });

        /// <summary>
        /// Raised when the profile editor is opened (add or edit), so the view can scroll it into sight.
        /// </summary>
        public event EventHandler? EditorOpened;

        [RelayCommand]
        private void AddProfile()
        {
            this.editingProfileId = null;
            this.editingOriginal = null;

            this.EditGameName = string.Empty;
            this.EditUsesVortex = true;
            this.EditVortexStagingPath = string.Empty;
            this.EditGameRootPath = string.Empty;
            this.SetEditCustomPaths([]);
            this.EditUseIgnoreList = true;
            this.EditUseFullGameExportPath = false;
            this.EditFullGameExportPath = string.Empty;

            this.IsFindVisible = false;
            this.IsEditing = true;
            this.OnPropertyChanged(nameof(this.EditorTitle));
            EditorOpened?.Invoke(this, EventArgs.Empty);
        }

        [RelayCommand]
        private void EditProfile(ProfileItemViewModel? item)
        {
            if (item is null)
                return;

            var profile = item.Profile;

            this.editingProfileId = profile.Id;
            this.editingOriginal = profile;

            this.EditGameName = profile.GameName;
            this.EditUsesVortex = profile.UsesVortex;
            this.EditVortexStagingPath = profile.VortexStagingPath ?? string.Empty;
            this.EditGameRootPath = profile.GameRootPath ?? string.Empty;
            this.SetEditCustomPaths(profile.CustomFolders);
            this.EditUseIgnoreList = profile.UseIgnoreList;
            this.EditUseFullGameExportPath = profile.UseFullGameExportPath;
            this.EditFullGameExportPath = profile.FullGameExportPath ?? string.Empty;

            this.IsFindVisible = false;
            this.IsEditing = true;
            this.OnPropertyChanged(nameof(this.EditorTitle));
            EditorOpened?.Invoke(this, EventArgs.Empty);
        }

        [RelayCommand]
        private void CancelEdit()
        {
            this.IsEditing = false;
        }

        [RelayCommand]
        private Task SaveProfileAsync() => this.RunBusyAsync(async () =>
                {
                    var customFolders = this.EditCustomPaths.Select(item => item.Path.Trim()).Where(path => path.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    var validationError = this.ValidateEditor(customFolders);

                    if (validationError is not null)
                    {
                        this.ReportError(validationError);
                        return;
                    }

                    var edited = (this.editingOriginal ?? new BackupProfile()) with
                    {
                        GameName = this.EditGameName.Trim(),
                        UsesVortex = this.EditUsesVortex,

                        // A profile without Vortex keeps no Vortex paths, so nothing offers or backs them up.
                        VortexStagingPath = this.GetEditedStagingPath(),
                        GameRootPath = NullIfEmpty(this.EditGameRootPath),
                        CustomFolders = customFolders,
                        UseIgnoreList = this.EditUseIgnoreList,
                        UseFullGameExportPath = this.EditUseFullGameExportPath,
                        FullGameExportPath = NullIfEmpty(this.EditFullGameExportPath)
                    };

                    var updated = this.Profiles.Select(item => item.Profile).ToList();
                    var existingIndex = updated.FindIndex(profile => profile.Id == edited.Id);

                    if (existingIndex >= 0)
                        updated[existingIndex] = edited;
                    else
                        updated.Add(edited);

                    await this.profileStore.SaveAsync(this.ProfilesFilePath, updated);

                    this.ReplaceProfiles(updated);

                    this.IsEditing = false;
                    this.ReportSuccess($"Profile \"{edited.GameName}\" saved.");
                });

        [RelayCommand]
        private Task DeleteProfileAsync(ProfileItemViewModel? item) => this.RunBusyAsync(async () =>
                {
                    if (item is null)
                        return;

                    var updated = this.Profiles.Select(profileItem => profileItem.Profile).Where(profile => profile.Id != item.Profile.Id).ToList();

                    await this.profileStore.SaveAsync(this.ProfilesFilePath, updated);

                    this.ReplaceProfiles(updated);

                    if (this.editingProfileId == item.Profile.Id)
                        this.IsEditing = false;

                    this.ReportSuccess($"Profile \"{item.GameName}\" deleted.");
                });

        [RelayCommand]
        private void BrowseVortexStagingPath() => this.PickInto(this.EditVortexStagingPath, path => this.EditVortexStagingPath = path);

        [RelayCommand]
        private void BrowseGameRootPath() => this.PickInto(this.EditGameRootPath, path => this.EditGameRootPath = path);

        [RelayCommand]
        private void BrowseFullGameExportPath() => this.PickInto(this.EditFullGameExportPath, path => this.EditFullGameExportPath = path);

        [RelayCommand]
        private void AddCustomFolder()
        {
            this.PickInto(this.LastCustomDirectory(), this.AddCustomPath);
        }

        [RelayCommand]
        private void AddCustomFiles()
        {
            foreach (var path in this.filePickerService.PickFiles(this.LastCustomDirectory()))
                this.AddCustomPath(path);
        }

        [RelayCommand]
        private void RemoveCustomPath(CustomPathItemViewModel? item)
        {
            if (item is not null)
                this.EditCustomPaths.Remove(item);
        }

        private void AddCustomPath(string path)
        {
            if (this.EditCustomPaths.Any(item => string.Equals(item.Path.Trim(), path.Trim(), StringComparison.OrdinalIgnoreCase)))
                return;

            this.EditCustomPaths.Add(new CustomPathItemViewModel(path, this.pathDriveService));
        }

        private void SetEditCustomPaths(IEnumerable<string> paths)
        {
            this.EditCustomPaths.Clear();

            foreach (var path in paths)
                this.AddCustomPath(path);
        }

        /// <summary>
        /// Start the pickers where the last custom path lives, so adding several entries from one place is quick.
        /// </summary>
        private string? LastCustomDirectory()
        {
            var last = this.EditCustomPaths.LastOrDefault()?.Path;

            if (string.IsNullOrWhiteSpace(last))
                return null;

            if (File.Exists(last))
                return Path.GetDirectoryName(last);

            return last;
        }

        [RelayCommand]
        private void ToggleFind()
        {
            this.IsFindVisible = !this.IsFindVisible;

            if (!this.IsFindVisible)
                return;

            this.IsEditing = false;
            this.RebuildFindablePaths();
        }

        [RelayCommand]
        private Task FindOnOtherDisksAsync() => this.RunBusyAsync(async () =>
                {
                    this.ClearFindResults();

                    if (this.SelectedFindPath is null)
                    {
                        this.ReportError("Select a path to look for.");
                        return;
                    }

                    var path = this.SelectedFindPath.Path;
                    var found = await Task.Run(() => this.pathDriveService.FindOnOtherDrives(path));

                    foreach (var candidate in found)
                        this.FoundCandidates.Add(candidate);

                    this.OnPropertyChanged(nameof(this.HasCandidates));

                    this.SelectedCandidate = this.FoundCandidates.FirstOrDefault();
                    this.FindMessage = $"Found on {found.Count} other disk(s). Choose the new path and save it.";

                    if (found.Count == 0)
                        this.FindMessage = "This path was not found on any other disk.";
                });

        [RelayCommand]
        private Task ApplyCandidateAsync() => this.RunBusyAsync(async () =>
                {
                    if (this.SelectedFindPath is null || string.IsNullOrWhiteSpace(this.SelectedCandidate))
                    {
                        this.ReportError("Select the found path to save.");
                        return;
                    }

                    var entry = this.SelectedFindPath;
                    var candidate = this.SelectedCandidate;

                    var updated = this.Profiles.Select(item => WithPathIfMatching(item.Profile, entry, candidate)).ToList();

                    await this.profileStore.SaveAsync(this.ProfilesFilePath, updated);

                    this.ReplaceProfiles(updated);

                    this.IsFindVisible = false;
                    this.ReportSuccess($"Path for \"{entry.GameName}\" ({entry.KindLabel}) changed to {candidate}.");
                });

        private static BackupProfile WithPathIfMatching(BackupProfile profile, ProfilePathEntry entry, string newPath)
        {
            if (profile.Id != entry.ProfileId)
                return profile;

            switch (entry.Kind)
            {
                case ProfilePathKind.VortexStaging:
                    return profile with { VortexStagingPath = newPath };

                case ProfilePathKind.GameRoot:
                    return profile with { GameRootPath = newPath };

                default:
                    return profile with { CustomFolders = [.. profile.CustomFolders.Select(folder => ReplaceIfSame(folder, entry.Path, newPath)).Distinct(StringComparer.OrdinalIgnoreCase)] };
            }
        }

        private static string ReplaceIfSame(string folder, string oldPath, string newPath)
        {
            if (string.Equals(folder, oldPath, StringComparison.Ordinal))
                return newPath;

            return folder;
        }

        /// <summary>
        /// A profile without Vortex keeps no staging path, so nothing offers or backs it up.
        /// </summary>
        private string? GetEditedStagingPath()
        {
            if (!this.EditUsesVortex)
                return null;

            return NullIfEmpty(this.EditVortexStagingPath);
        }

        private void RebuildFindablePaths()
        {
            this.FindablePaths.Clear();
            this.ClearFindResults();

            foreach (var profile in this.Profiles.Select(item => item.Profile))
            {
                if (profile.UsesVortex)
                    this.AddFindable(profile, ProfilePathKind.VortexStaging, profile.VortexStagingPath);

                this.AddFindable(profile, ProfilePathKind.GameRoot, profile.GameRootPath);

                foreach (var folder in profile.CustomFolders)
                    this.AddFindable(profile, ProfilePathKind.CustomFolder, folder);
            }

            this.SelectedFindPath = this.FindablePaths.FirstOrDefault();

            if (this.FindablePaths.Count == 0)
                this.FindMessage = "No profile has a path on a drive yet.";
        }

        private void AddFindable(BackupProfile profile, ProfilePathKind kind, string? path)
        {
            if (this.pathDriveService.GetDrive(path) is not null)
                this.FindablePaths.Add(new ProfilePathEntry(profile.Id, profile.GameName, kind, path!));
        }

        private void ClearFindResults()
        {
            this.FoundCandidates.Clear();
            this.SelectedCandidate = null;
            this.FindMessage = null;
            this.OnPropertyChanged(nameof(this.HasCandidates));
        }

        private void SwapDrive(string? newDrive, string currentPath, Action<string> apply, string propertyName)
        {
            if (string.IsNullOrWhiteSpace(newDrive))
                return;

            try
            {
                apply(this.pathDriveService.ReplaceDrive(currentPath, newDrive));
            }
            catch (ArgumentException exception)
            {
                this.ReportError(exception.Message);
                this.OnPropertyChanged(propertyName);
            }
        }

        private void ReplaceProfiles(IEnumerable<BackupProfile> profiles)
        {
            this.Profiles.Clear();

            foreach (var profile in profiles.OrderBy(profile => profile.GameName, StringComparer.CurrentCultureIgnoreCase))
                this.Profiles.Add(new ProfileItemViewModel(profile));

            this.OnPropertyChanged(nameof(this.HasNoProfiles));
        }

        private void PickInto(string? initialPath, Action<string> apply)
        {
            var selected = this.folderPickerService.PickFolder(initialPath);

            if (!string.IsNullOrWhiteSpace(selected))
                apply(selected);
        }

        private string? ValidateEditor(List<string> customFolders)
        {
            var name = this.EditGameName.Trim();

            if (name.Length == 0)
                return "Game name cannot be empty.";

            if (VortexAppDataBackup.IsReservedName(name))
                return $"\"{VortexAppDataBackup.FolderName}\" is reserved for the shared Vortex AppData backups. Choose another game name.";

            var duplicate = this.Profiles.Any(item => item.Profile.Id != this.editingProfileId && string.Equals(item.GameName, name, StringComparison.OrdinalIgnoreCase));

            if (duplicate)
                return $"A profile named \"{name}\" already exists.";

            var hasStaging = this.EditUsesVortex && !string.IsNullOrWhiteSpace(this.EditVortexStagingPath);

            if (!hasStaging && string.IsNullOrWhiteSpace(this.EditGameRootPath) && customFolders.Count == 0)
            {
                if (this.EditUsesVortex)
                    return "Specify at least one source: Vortex staging folder, game folder or a custom path.";

                return "Specify at least one source: game folder or a custom path.";
            }

            if (this.EditUseFullGameExportPath && string.IsNullOrWhiteSpace(this.EditFullGameExportPath))
                return "Choose the export folder for full game backups, or turn the option off.";

            if (this.EditUseFullGameExportPath && string.IsNullOrWhiteSpace(this.EditGameRootPath))
                return "A full game backup needs the game folder. Set it, or turn the export folder off.";

            return null;
        }

        private static string? NullIfEmpty(string value)
        {
            var trimmed = value.Trim();

            if (trimmed.Length == 0)
                return null;

            return trimmed;
        }
    }
}