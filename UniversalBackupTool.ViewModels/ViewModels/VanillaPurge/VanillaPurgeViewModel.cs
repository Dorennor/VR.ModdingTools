using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using UniversalBackupTool.Interface.Interfaces.Dialogs;
using UniversalBackupTool.Interface.Interfaces.Operations;
using UniversalBackupTool.Interface.Interfaces.Profiles;
using UniversalBackupTool.Interface.Interfaces.Settings;
using UniversalBackupTool.Interface.Interfaces.Snapshots;
using UniversalBackupTool.Interface.Interfaces.Storage;
using UniversalBackupTool.Model.Models.Snapshots;
using UniversalBackupTool.ViewModel.ViewModels.Base;
using UniversalBackupTool.ViewModel.ViewModels.Dashboard;

namespace UniversalBackupTool.ViewModel.ViewModels.VanillaPurge
{
    public partial class VanillaPurgeViewModel : BasicViewModel
    {
        private readonly IProfileStore profileStore;
        private readonly ISnapshotService snapshotService;
        private readonly ISnapshotStore snapshotStore;
        private readonly IAppStoragePathsProvider storagePathsProvider;
        private readonly IConfirmationService confirmationService;
        private readonly ISettingsStore settingsStore;
        private readonly ITrackedFilesPurgeService trackedFilesPurgeService;

        private StoredSnapshot? currentSnapshot;

        public VanillaPurgeViewModel(
            IProfileStore profileStore,
            ISnapshotService snapshotService,
            ISnapshotStore snapshotStore,
            IAppStoragePathsProvider storagePathsProvider,
            IConfirmationService confirmationService,
            ISettingsStore settingsStore,
            ITrackedFilesPurgeService trackedFilesPurgeService,
            IOperationCoordinator operationCoordinator,
            IOperationOutputService operationOutputService)
            : base(operationOutputService, operationCoordinator)
        {
            this.settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
            this.trackedFilesPurgeService = trackedFilesPurgeService ?? throw new ArgumentNullException(nameof(trackedFilesPurgeService));
            this.profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
            this.snapshotService = snapshotService ?? throw new ArgumentNullException(nameof(snapshotService));
            this.snapshotStore = snapshotStore ?? throw new ArgumentNullException(nameof(snapshotStore));
            this.storagePathsProvider = storagePathsProvider ?? throw new ArgumentNullException(nameof(storagePathsProvider));
            this.confirmationService = confirmationService ?? throw new ArgumentNullException(nameof(confirmationService));

            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(this.CanStartOperation) or nameof(this.HasProfileSelected) or nameof(this.HasSnapshot))
                {
                    this.OnPropertyChanged(nameof(this.CanCreateSnapshot));
                    this.OnPropertyChanged(nameof(this.CanPurge));
                }
            };
        }

        public ObservableCollection<ProfileItemViewModel> Profiles { get; } = [];

        /// <summary>
        /// All unregistered files. Replaced as a whole (not item by item) so large lists cost one UI update; the view virtualizes it.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPreview))]
        public partial IReadOnlyList<string> PreviewFiles { get; set; } = [];

        public bool HasNoProfiles => this.Profiles.Count == 0;

        public bool HasPreview => this.PreviewFiles.Count > 0;

        public bool HasPreviewSummary => !string.IsNullOrEmpty(this.PreviewSummary);

        public bool HasSnapshot => this.currentSnapshot is not null;

        public bool HasProfileSelected => this.SelectedProfile is not null;

        public bool CanCreateSnapshot => this.HasProfileSelected && this.CanStartOperation;

        public bool CanPurge => this.HasSnapshot && this.CanStartOperation;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasProfileSelected))]
        [NotifyPropertyChangedFor(nameof(GameRootPath))]
        public partial ProfileItemViewModel? SelectedProfile { get; set; }

        [ObservableProperty]
        public partial string SnapshotStatus { get; set; } = "Select a profile.";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPreviewSummary))]
        public partial string? PreviewSummary { get; set; }

        public string? GameRootPath => this.SelectedProfile?.Profile.GameRootPath;

        partial void OnSelectedProfileChanged(ProfileItemViewModel? value)
        {
            _ = RefreshSelectionAsync();
        }

        [RelayCommand]
        private Task LoadAsync() => this.RunBusyAsync(async () =>
                {
                    var previousId = this.SelectedProfile?.Profile.Id;
                    var profiles = await this.profileStore.LoadAsync(this.storagePathsProvider.GetPaths().ProfilesFilePath);

                    this.Profiles.Clear();

                    foreach (var profile in profiles
                                 .Where(profile => !string.IsNullOrWhiteSpace(profile.GameRootPath))
                                 .OrderBy(profile => profile.GameName, StringComparer.CurrentCultureIgnoreCase))
                        this.Profiles.Add(new ProfileItemViewModel(profile));

                    this.OnPropertyChanged(nameof(this.HasNoProfiles));

                    this.SelectedProfile = this.Profiles.FirstOrDefault(item => item.Profile.Id == previousId) ?? this.Profiles.FirstOrDefault();
                });

        [RelayCommand]
        private async Task CreateSnapshotAsync()
        {
            var rootPath = this.GetValidRootPath();

            if (rootPath is null)
                return;

            if (this.currentSnapshot is not null &&
                !this.confirmationService.Confirm("Update snapshot", "A baseline snapshot already exists for this profile. Replace it with the current state of the game folder?"))
                return;

            var profile = this.SelectedProfile!.Profile;

            await this.RunOperationAsync("Create Snapshot", async scope =>
            {
                scope.Report(new($"scanning {rootPath}", null, 0, 0, 0, 0));

                var snapshot = await Task.Run(() => this.snapshotService.CreateSnapshotAsync(profile.Id, rootPath, scope.CancellationToken, scope), scope.CancellationToken);

                if (snapshot.Files.Count == 0)
                {
                    this.ReportError($"{profile.GameName}: the game folder contains no files, so no snapshot was saved.");
                    return;
                }

                await this.snapshotStore.SaveAsync(this.storagePathsProvider.GetPaths().SnapshotsDirectory, snapshot, scope.CancellationToken);

                if (this.SelectedProfile?.Profile.Id == profile.Id)
                {
                    await this.LoadSnapshotAsync(profile.Id);
                    this.ClearPreview();
                }

                this.ReportSuccess($"{profile.GameName}: baseline snapshot saved, {snapshot.Files.Count:N0} files.");

                var unhashed = snapshot.Files.Values.Count(file => !file.IsLink && file.Sha256 is null);

                if (unhashed > 0)
                    this.ReportWarning($"{profile.GameName}: {unhashed:N0} file(s) could not be read (in use or access denied) and have no content hash. If they get new timestamps later, Changed game files backs them up without a content check. Close the game and launchers and recreate the snapshot to hash them.");

                var links = snapshot.Files.Values.Count(file => file.IsLink);

                if (links > 0)
                    this.ReportWarning($"{profile.GameName}: the snapshot contains {links:N0} linked file(s) (hardlinks/symlinks, usually Vortex deployments). A vanilla snapshot should be taken with mods undeployed (Purge in Vortex first); otherwise Purge treats these links as vanilla files and keeps them.");
            });
        }

        /// <summary>
        /// Adds what the stored snapshot lacks from the files on disk, for files proven to be the vanilla file. What was
        /// already verified is saved also when the operation is cancelled.
        /// </summary>
        [RelayCommand]
        private async Task UpgradeSnapshotAsync()
        {
            var target = this.GetPurgeTarget();

            if (target is null)
                return;

            await this.RunOperationAsync("Upgrade Snapshot", async scope =>
            {
                var snapshotsDirectory = this.storagePathsProvider.GetPaths().SnapshotsDirectory;
                List<FileMetadata> upgraded = [];

                scope.Report(new($"scanning {target.RootPath}", null, 0, 0, 0, 0));

                SnapshotUpgradeResult result;

                try
                {
                    result = await Task.Run(
                        () => this.snapshotService.UpgradeSnapshotAsync(target.RootPath, target.Snapshot, scope.CancellationToken, scope, upgraded.Add),
                        scope.CancellationToken);
                }
                finally
                {
                    await this.snapshotStore.UpdateEntriesAsync(snapshotsDirectory, target.Profile.Id, upgraded, CancellationToken.None);

                    if (this.SelectedProfile?.Profile.Id == target.Profile.Id)
                        await this.LoadSnapshotAsync(target.Profile.Id);
                }

                this.ReportSuccess($"{target.Profile.GameName}: snapshot upgraded, {result.Upgraded:N0} file(s) got new details, {result.AlreadyComplete:N0} needed nothing.");

                if (result.Different.Count > 0)
                {
                    this.ReportWarning($"{target.Profile.GameName}: {result.Different.Count:N0} file(s) differ from the snapshot and were left as they are in it (changed by a mod or a game update):");

                    foreach (var path in result.Different.Take(20))
                        this.ReportWarning("    " + path);
                }

                if (result.Missing > 0)
                    this.ReportInfo($"{target.Profile.GameName}: {result.Missing:N0} file(s) of the snapshot are not in the game folder, so they got no new details.");

                if (result.Links > 0)
                    this.ReportWarning($"{target.Profile.GameName}: {result.Links:N0} file(s) are links (usually Vortex deployments) and got no new details. Purge the mods in Vortex and run this again.");

                if (result.Unreadable > 0)
                    this.ReportWarning($"{target.Profile.GameName}: {result.Unreadable:N0} file(s) could not be read (in use or access denied). Close the game and launchers and run this again.");

                if (result.CannotProve > 0)
                    this.ReportWarning($"{target.Profile.GameName}: {result.CannotProve:N0} file(s) have no hash in the snapshot and other timestamps on disk, so nothing proves they are the vanilla files. They got no new details; only a new snapshot of a vanilla game folder can fix them.");

                if (target.Snapshot.Directories is null)
                    this.ReportWarning($"{target.Profile.GameName}: this snapshot has no folder list. It cannot be added from the disk, because the folders there may come from mods; only a new snapshot of a vanilla game folder records it.");
            });
        }

        [RelayCommand]
        private async Task PreviewAsync()
        {
            var target = this.GetPurgeTarget();

            if (target is null)
                return;

            await this.RunOperationAsync("Purge Preview", async scope =>
            {
                var plan = await this.FindUnregisteredAsync(target, scope);
                this.ShowPreviewIfStillSelected(target, plan);
                this.ReportInfo($"{target.Profile.GameName}: {DescribeUnregistered(plan)} would be deleted from {target.RootPath}.");
                this.ReportLegacySnapshotFolders(target, plan);
            });
        }

        [RelayCommand]
        private async Task PurgeAsync()
        {
            var target = this.GetPurgeTarget();

            if (target is null)
                return;

            await this.RunOperationAsync("Purge", async scope =>
            {
                var plan = await this.FindUnregisteredAsync(target, scope);
                this.ShowPreviewIfStillSelected(target, plan);

                if (plan.IsEmpty)
                {
                    this.ReportSuccess($"{target.Profile.GameName}: nothing to purge, the game folder matches the baseline snapshot.");
                    return;
                }

                var confirmed = this.confirmationService.Confirm(
                    "Execute Safe Purge",
                    $"{DescribeUnregistered(plan)} not present in the baseline snapshot will be deleted from:\n{target.RootPath}\n\n"
                    + DescribeMovedBack(plan)
                    + "For links (Vortex hardlinks/symlinks, junctions) only the link is removed; the files they point to are not touched.\n"
                    + "A Safety Backup of the other files is created first. Continue?");

                if (!confirmed)
                {
                    this.ReportInfo("Purge was not confirmed; nothing was deleted.");
                    return;
                }

                this.ReportLegacySnapshotFolders(target, plan);
                scope.Report(new("creating safety backup and deleting files", null, 0, 0, 0, plan.Files.Count));

                var result = await Task.Run(() => this.snapshotService.PurgeUnregisteredFilesAsync(target.RootPath, target.Snapshot, scope.CancellationToken), scope.CancellationToken);

                if (this.SelectedProfile?.Profile.Id == target.Profile.Id)
                    this.ClearPreview();

                if (result.SafetyBackupPath is not null)
                    this.ReportInfo($"Deleted files were saved to {result.SafetyBackupPath}");

                var folders = DescribeRemovedFolders(result.FoldersRemoved);

                if (result.LinksRemoved > 0)
                    this.ReportSuccess($"Purge completed for {target.Profile.GameName}: {result.FilesDeleted:N0} entries deleted, {result.LinksRemoved:N0} of them links (only the links were removed, their targets are untouched){folders}.");
                else
                    this.ReportSuccess($"Purge completed for {target.Profile.GameName}: {result.FilesDeleted:N0} file(s) deleted{folders}.");

                if (result.FoldersKept > 0)
                    this.ReportWarning($"{target.Profile.GameName}: {result.FoldersKept:N0} folder(s) not in the snapshot were kept because they are not empty or could not be removed (in use or access denied).");

                if (result.FilesMovedBack > 0)
                    this.ReportInfo($"{target.Profile.GameName}: {result.FilesMovedBack:N0} vanilla file(s) found at another path were moved back to their original path.");

                if (result.FilesNotMovedBack.Count > 0)
                {
                    this.ReportWarning($"{target.Profile.GameName}: {result.FilesNotMovedBack.Count:N0} vanilla file(s) at another path could not be moved back (in use or access denied) and were left there:");

                    foreach (var path in result.FilesNotMovedBack.Take(20))
                        this.ReportWarning("    " + path);
                }
            });
        }

        [RelayCommand]
        private async Task PreviewTrackedAsync()
        {
            var target = this.GetPurgeTarget();

            if (target is null)
                return;

            await this.RunOperationAsync("Tracked Purge Preview", async scope =>
            {
                var plan = await this.BuildTrackedPlanAsync(target, scope);

                if (plan is null)
                    return;

                this.ShowTrackedPreviewIfStillSelected(target, plan);
                this.ReportTrackedPlan(target, plan);
            });
        }

        [RelayCommand]
        private async Task PurgeTrackedAsync()
        {
            var target = this.GetPurgeTarget();

            if (target is null)
                return;

            await this.RunOperationAsync("Tracked Purge", async scope =>
            {
                var plan = await this.BuildTrackedPlanAsync(target, scope);

                if (plan is null)
                    return;

                this.ShowTrackedPreviewIfStillSelected(target, plan);
                this.ReportTrackedPlan(target, plan);

                var removeCount = plan.Count(TrackedFileStatus.Remove);

                if (removeCount == 0 && plan.Folders.Count == 0)
                {
                    this.ReportSuccess($"{target.Profile.GameName}: nothing to purge, no file from the backups is left unchanged in the game folder.");
                    return;
                }

                var confirmed = this.confirmationService.Confirm(
                    "Purge tracked files",
                    $"{removeCount:N0} file(s) from the backups of {target.Profile.GameName} will be deleted from:\n{target.RootPath}\n"
                    + DescribeTrackedFolders(plan)
                    + "\nOnly files whose content still matches the backup are deleted. Original game files, Vortex links (purge them in Vortex) and files changed since the backup are kept.\n"
                    + "A Safety Backup of the deleted files is created first. Continue?");

                if (!confirmed)
                {
                    this.ReportInfo("Tracked purge was not confirmed; nothing was deleted.");
                    return;
                }

                scope.Report(new("creating safety backup and deleting files", null, 0, 0, 0, removeCount));

                var result = await Task.Run(() => this.trackedFilesPurgeService.PurgeAsync(plan, scope.CancellationToken), scope.CancellationToken);

                if (this.SelectedProfile?.Profile.Id == target.Profile.Id)
                    this.ClearPreview();

                if (result.SafetyBackupPath is not null)
                    this.ReportInfo($"Deleted files were saved to {result.SafetyBackupPath}");

                var folders = DescribeRemovedFolders(result.FoldersRemoved);

                this.ReportSuccess($"Tracked purge completed for {target.Profile.GameName}: {result.FilesDeleted:N0} file(s) deleted{folders}.");

                if (result.FilesKept.Count > 0)
                {
                    this.ReportWarning($"{target.Profile.GameName}: {result.FilesKept.Count:N0} file(s) were kept because they changed since the preview, are in use or access was denied:");

                    foreach (var path in result.FilesKept.Take(20))
                        this.ReportWarning("    " + path);
                }

                if (result.FoldersKept > 0)
                    this.ReportInfo($"{target.Profile.GameName}: {result.FoldersKept:N0} folder(s) from the backups were kept because they still hold files.");

                this.ReportInfo("Next: let the game update (verify the game files if original files were reported), create a new vanilla snapshot, deploy the mods in Vortex and restore the configs.");
            });
        }

        /// <summary>
        /// The plan from the newest complete Changed game files, New game files and Game configs backups, or null (with an error) when the
        /// backup destination is not set or the game has no such backup.
        /// </summary>
        private async Task<TrackedPurgePlan?> BuildTrackedPlanAsync(PurgeTarget target, IOperationScope scope)
        {
            var settings = await this.settingsStore.LoadAsync(this.storagePathsProvider.GetPaths().SettingsFilePath, scope.CancellationToken);

            if (string.IsNullOrWhiteSpace(settings.GoogleDriveBackupPath))
            {
                this.ReportError("The backup destination folder is not configured. Set it on the Settings page.");
                return null;
            }

            scope.Report(new($"reading the backups of {target.Profile.GameName}", null, 0, 0, 0, 0));

            var plan = await Task.Run(
                () => this.trackedFilesPurgeService.BuildPlanAsync(target.Profile, target.RootPath, target.Snapshot, settings.GoogleDriveBackupPath, scope, scope.CancellationToken),
                scope.CancellationToken);

            if (!plan.HasBackups)
            {
                this.ReportError($"{target.Profile.GameName}: no complete Changed game files, New game files or Game configs backup found in {settings.GoogleDriveBackupPath}. Back up one of them first.");
                return null;
            }

            return plan;
        }

        private void ReportTrackedPlan(PurgeTarget target, TrackedPurgePlan plan)
        {
            foreach (var backup in plan.Backups)
                this.ReportInfo($"{target.Profile.GameName}: using the backup of {backup.Manifest.CreatedAt:g} in {backup.Directory}");

            this.ReportInfo($"{target.Profile.GameName}: {DescribeTrackedPlan(plan)}");

            if (plan.Count(TrackedFileStatus.VortexLink) > 0)
                this.ReportWarning($"{target.Profile.GameName}: {plan.Count(TrackedFileStatus.VortexLink):N0} Vortex link(s) are still deployed. Purge the mods in Vortex first; this purge leaves links to Vortex.");

            if (plan.Count(TrackedFileStatus.OriginalGameFile) > 0)
                this.ReportWarning($"{target.Profile.GameName}: {plan.Count(TrackedFileStatus.OriginalGameFile):N0} original game file(s) were overwritten by mods and are kept. Verify the game files (Steam: Verify integrity) to get the original versions back.");

            if (target.Snapshot.Directories is null && plan.Folders.Count > 0)
                this.ReportWarning($"{target.Profile.GameName}: this snapshot was created before folders were recorded, so an empty vanilla folder may count as a mod folder. Check the folder list.");
        }

        private static string DescribeTrackedPlan(TrackedPurgePlan plan)
        {
            List<string> kept = [];

            void AddKept(TrackedFileStatus status, string label)
            {
                var count = plan.Count(status);

                if (count > 0)
                    kept.Add($"{count:N0} {label}");
            }

            AddKept(TrackedFileStatus.ChangedSinceBackup, "changed since the backup");
            AddKept(TrackedFileStatus.OriginalGameFile, "original game file(s)");
            AddKept(TrackedFileStatus.VortexLink, "Vortex link(s)");
            AddKept(TrackedFileStatus.CannotVerify, "that cannot be verified");

            var text = $"{plan.Count(TrackedFileStatus.Remove):N0} file(s)";

            if (plan.Folders.Count > 0)
                text += $" and up to {plan.Folders.Count:N0} folder(s)";

            text += " would be removed";

            if (kept.Count > 0)
                text += $"; kept: {string.Join(", ", kept)}";

            if (plan.FilesAlreadyGone > 0)
                text += $"; {plan.FilesAlreadyGone:N0} file(s) from the backups are already gone";

            return text + ".";
        }

        private static string DescribeRemovedFolders(int count)
        {
            if (count == 0)
                return string.Empty;

            return $", {count:N0} empty folder(s) removed";
        }

        private static string DescribeTrackedFolders(TrackedPurgePlan plan)
        {
            if (plan.Folders.Count == 0)
                return string.Empty;

            return $"and up to {plan.Folders.Count:N0} folder(s) recorded in the backups, if they are empty afterwards.\n";
        }

        private static string DescribeMovedBack(PurgePlan plan)
        {
            if (plan.MovedCount == 0)
                return string.Empty;

            return $"{plan.MovedCount:N0} vanilla file(s) found at another path will be moved back to their original path instead of being deleted.\n";
        }

        private static string DescribeTrackedStatus(TrackedFileStatus status)
        {
            switch (status)
            {
                case TrackedFileStatus.Remove:
                    return "removed";

                case TrackedFileStatus.ChangedSinceBackup:
                    return "kept: changed since the backup";

                case TrackedFileStatus.OriginalGameFile:
                    return "kept: original game file, verify the game files";

                case TrackedFileStatus.VortexLink:
                    return "kept: Vortex link, purge it in Vortex";

                default:
                    return "kept: cannot verify";
            }
        }

        private void ShowTrackedPreviewIfStillSelected(PurgeTarget target, TrackedPurgePlan plan)
        {
            if (this.SelectedProfile?.Profile.Id != target.Profile.Id)
                return;

            this.PreviewFiles =
            [
                .. plan.Files.OrderBy(file => file.Status).ThenBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase).Select(file => $"{file.RelativePath}    ({DescribeTrackedStatus(file.Status)})"),
                .. plan.Folders.OrderBy(folder => folder, StringComparer.OrdinalIgnoreCase).Select(folder => $"{folder}/    (folder: removed when empty)"),
            ];

            this.PreviewSummary = DescribeTrackedPlan(plan);

            if (plan.Files.Count == 0 && plan.Folders.Count == 0)
                this.PreviewSummary = "No file from the backups is left in the game folder.";
        }

        private PurgeTarget? GetPurgeTarget()
        {
            var rootPath = this.GetValidRootPath();

            if (rootPath is null)
                return null;

            if (this.currentSnapshot is null)
            {
                this.ReportError($"{this.SelectedProfile!.GameName}: create a baseline snapshot first.");
                return null;
            }

            return new PurgeTarget(this.SelectedProfile!.Profile, rootPath, this.currentSnapshot.Data);
        }

        private async Task<PurgePlan> FindUnregisteredAsync(PurgeTarget target, IOperationScope scope)
        {
            scope.Report(new($"comparing {target.RootPath} with the baseline snapshot", null, 0, 0, 0, 0));

            var changes = await Task.Run(() => this.snapshotService.GetChangesAsync(target.RootPath, target.Snapshot, scope.CancellationToken), scope.CancellationToken);
            var folders = await Task.Run(() => this.snapshotService.GetUnregisteredDirectoriesAsync(target.RootPath, target.Snapshot, scope.CancellationToken), scope.CancellationToken);
            var relocated = await Task.Run(() => this.snapshotService.FindRelocatedFilesAsync(target.RootPath, target.Snapshot, scope.CancellationToken, scope), scope.CancellationToken);

            // Changes also contain modified and deleted files, which a purge never touches.
            var files = changes
                .Where(change => !target.Snapshot.Files.ContainsKey(change.Key))
                .Select(change => change.Value)
                .OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new PurgePlan(
                files,
                [.. folders.OrderBy(folder => folder, StringComparer.OrdinalIgnoreCase)],
                relocated.ToDictionary(file => file.RelativePath, StringComparer.OrdinalIgnoreCase));
        }

        private static string DescribeUnregistered(PurgePlan plan)
        {
            var count = plan.Files.Count - plan.MovedCount;
            var links = plan.Files.Count(file => file.IsLink);
            var files = $"{count:N0} unregistered file(s)";

            if (links > 0)
                files = $"{count:N0} unregistered entries ({links:N0} of them links)";

            if (plan.Folders.Count == 0)
                return files;

            return $"{files} and {plan.Folders.Count:N0} folder(s)";
        }

        /// <summary>
        /// Snapshots from before folders were recorded only know the folders holding vanilla files, so a vanilla folder
        /// that was empty counts as unregistered.
        /// </summary>
        private void ReportLegacySnapshotFolders(PurgeTarget target, PurgePlan plan)
        {
            if (target.Snapshot.Directories is null && plan.Folders.Count > 0)
                this.ReportWarning($"{target.Profile.GameName}: this snapshot was created before folders were recorded, so any folder without vanilla files counts as unregistered (including a vanilla folder that was empty). Check the folder list; after purging, recreate the snapshot so folders are recorded.");
        }

        private void ShowPreviewIfStillSelected(PurgeTarget target, PurgePlan plan)
        {
            if (this.SelectedProfile?.Profile.Id == target.Profile.Id)
                this.ShowPreview(plan);
        }

        private string? GetValidRootPath()
        {
            var rootPath = this.GameRootPath;

            if (this.SelectedProfile is null || string.IsNullOrWhiteSpace(rootPath))
            {
                this.ReportError("Select a profile with a game root folder.");
                return null;
            }

            if (!Directory.Exists(rootPath))
            {
                this.ReportError($"Game root folder does not exist: {rootPath}");
                return null;
            }

            var fullPath = Path.GetFullPath(rootPath);

            if (string.Equals(fullPath, Path.GetPathRoot(fullPath), StringComparison.OrdinalIgnoreCase))
            {
                this.ReportError("A drive root cannot be used as a game folder.");
                return null;
            }

            return rootPath;
        }

        private void ShowPreview(PurgePlan plan)
        {
            string Describe(FileMetadata file)
            {
                if (file.IsLink)
                    return $"{file.RelativePath}    (link: only the link is removed)";

                if (!plan.Relocated.TryGetValue(file.RelativePath, out var relocated))
                    return file.RelativePath;

                if (relocated.OriginalMissing)
                    return $"{file.RelativePath}    (vanilla file moved from {relocated.OriginalPath}: moved back)";

                return $"{file.RelativePath}    (copy of vanilla file {relocated.OriginalPath}: deleted)";
            }

            this.PreviewFiles =
            [
                .. plan.Files.Select(Describe)
,
                .. plan.Folders.Select(folder => $"{folder}/    (folder: removed when empty)"),
            ];

            if (plan.IsEmpty)
            {
                this.PreviewSummary = "No unregistered files found.";
                return;
            }

            var summary = $"{DescribeUnregistered(plan)} would be deleted";

            if (plan.MovedCount > 0)
                summary += $", {plan.MovedCount:N0} moved vanilla file(s) moved back";

            this.PreviewSummary = summary + ".";
        }

        private void ClearPreview()
        {
            this.PreviewFiles = [];
            this.PreviewSummary = null;
        }

        private async Task RefreshSelectionAsync()
        {
            this.ClearPreview();

            try
            {
                if (this.SelectedProfile is null)
                {
                    this.currentSnapshot = null;
                    this.UpdateSnapshotStatus();

                    return;
                }

                await this.LoadSnapshotAsync(this.SelectedProfile.Profile.Id);
            }
            catch (Exception exception)
            {
                this.ReportError(exception.Message);
            }
        }

        private async Task LoadSnapshotAsync(Guid profileId)
        {
            this.currentSnapshot = await this.snapshotStore.LoadAsync(this.storagePathsProvider.GetPaths().SnapshotsDirectory, profileId);

            this.UpdateSnapshotStatus();
        }

        private void UpdateSnapshotStatus()
        {
            var lacking = this.currentSnapshot?.Data.Files.Values.Count(file => !file.IsLink && (file.Sha256 is null || file.CreationTimeUtc is null)) ?? 0;

            if (this.SelectedProfile is null)
                this.SnapshotStatus = "Select a profile.";
            else if (this.currentSnapshot is null)
                this.SnapshotStatus = "No baseline snapshot yet. Create one while the game folder is in a clean, vanilla state.";
            else if (lacking > 0)
                this.SnapshotStatus = $"Created {this.currentSnapshot.CreatedAt:g}. Contains {this.currentSnapshot.Data.Files.Count:N0} files. {lacking:N0} of them lack details; use Add missing details.";
            else
                this.SnapshotStatus = $"Created {this.currentSnapshot.CreatedAt:g}. Contains {this.currentSnapshot.Data.Files.Count:N0} files.";

            this.OnPropertyChanged(nameof(this.HasSnapshot));
        }
    }
}