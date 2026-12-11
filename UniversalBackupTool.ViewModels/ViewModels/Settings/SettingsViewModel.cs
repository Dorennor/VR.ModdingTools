using System.Collections.ObjectModel;
using System.IO.Compression;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using UniversalBackupTool.Interface.Interfaces.Appearance;
using UniversalBackupTool.Interface.Interfaces.Backups;
using UniversalBackupTool.Interface.Interfaces.Dialogs;
using UniversalBackupTool.Interface.Interfaces.Operations;
using UniversalBackupTool.Interface.Interfaces.Settings;
using UniversalBackupTool.Interface.Interfaces.Shell;
using UniversalBackupTool.Interface.Interfaces.Storage;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.ViewModel.ViewModels.Base;

namespace UniversalBackupTool.ViewModel.ViewModels.Settings
{
    public partial class SettingsViewModel : BasicViewModel
    {
        private const double DefaultNewRuleSizeMegabytes = 100;
        private const int MaxAppDataBackupIntervalDays = 365;
        private const string NoAppDataBackupFolderMessage = "There is no folder for app data backups yet: choose the backup destination or an app data backup folder and save.";

        private readonly ISettingsStore settingsStore;
        private readonly IAppStoragePathsProvider storagePathsProvider;
        private readonly IFolderPickerService folderPickerService;
        private readonly IFilePickerService filePickerService;
        private readonly IConfirmationService confirmationService;
        private readonly IAppDataBackupService appDataBackupService;
        private readonly IShellService shellService;
        private readonly IThemeService themeService;

        private AppSettings? loadedSettings;
        private bool isApplyingSettings;

        public SettingsViewModel(
            ISettingsStore settingsStore,
            IAppStoragePathsProvider storagePathsProvider,
            IFolderPickerService folderPickerService,
            IFilePickerService filePickerService,
            IConfirmationService confirmationService,
            IAppDataBackupService appDataBackupService,
            IShellService shellService,
            IThemeService themeService,
            IOperationCoordinator operationCoordinator,
            IOperationOutputService operationOutputService)
            : base(operationOutputService, operationCoordinator)
        {
            this.settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
            this.storagePathsProvider = storagePathsProvider ?? throw new ArgumentNullException(nameof(storagePathsProvider));
            this.folderPickerService = folderPickerService ?? throw new ArgumentNullException(nameof(folderPickerService));
            this.filePickerService = filePickerService ?? throw new ArgumentNullException(nameof(filePickerService));
            this.confirmationService = confirmationService ?? throw new ArgumentNullException(nameof(confirmationService));
            this.appDataBackupService = appDataBackupService ?? throw new ArgumentNullException(nameof(appDataBackupService));
            this.shellService = shellService ?? throw new ArgumentNullException(nameof(shellService));
            this.themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
        }

        public IReadOnlyList<ThemeOption> ThemeOptions { get; } =
        [
            new(AppTheme.System, "Use system setting"),
            new(AppTheme.Light, "Light"),
            new(AppTheme.Dark, "Dark")
        ];

        /// <summary>
        /// Applied and saved immediately, like the Windows 11 theme setting; not part of the Save button.
        /// </summary>
        [ObservableProperty]
        public partial AppTheme SelectedTheme { get; set; } = AppTheme.System;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(AppDataBackupPathPlaceholder))]
        public partial string GoogleDriveBackupPath { get; set; } = string.Empty;

        [ObservableProperty]
        public partial double SafetyBackupRetentionDays { get; set; } = 14;

        [ObservableProperty]
        public partial string SafetyBackupPath { get; set; } = string.Empty;

        /// <summary>
        /// The Vortex AppData folder shared by all games Vortex manages; backed up once per backup run.
        /// </summary>
        [ObservableProperty]
        public partial string VortexAppDataPath { get; set; } = string.Empty;

        [ObservableProperty]
        public partial double MaxPreservedBackupsPerGame { get; set; } = 3;

        [ObservableProperty]
        public partial string GlobalIgnorePatternsText { get; set; } = string.Empty;

        /// <summary>
        /// One extension per line; see <see cref="AppSettings.NoCompressionExtensions"/>.
        /// </summary>
        [ObservableProperty]
        public partial string NoCompressionExtensionsText { get; set; } = string.Empty;

        /// <summary>
        /// <see cref="AppSettings.StoreComponentsLargerThanBytes"/> in GB; 0 turns the rule off.
        /// </summary>
        [ObservableProperty]
        public partial double StoreComponentsLargerThanGigabytes { get; set; }

        [ObservableProperty]
        public partial double ParallelArchives { get; set; } = AppSettings.DefaultParallelArchives;

        /// <summary>
        /// Empty means the default folder, shown as the text box placeholder.
        /// </summary>
        [ObservableProperty]
        public partial string AppDataBackupPath { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool AutoAppDataBackup { get; set; } = true;

        [ObservableProperty]
        public partial double AppDataBackupIntervalDays { get; set; } = 7;

        [ObservableProperty]
        public partial double AppDataBackupKeepCount { get; set; } = 10;

        [ObservableProperty]
        public partial string LastAppDataBackupText { get; set; } = string.Empty;

        public string AppDataBackupPathPlaceholder
        {
            get
            {
                if (string.IsNullOrWhiteSpace(this.GoogleDriveBackupPath))
                    return $"Default: a {AppSettings.AppDataBackupFolderName} folder in the backup destination";

                return "Default: " + Path.Combine(this.GoogleDriveBackupPath.Trim(), AppSettings.AppDataBackupFolderName);
            }
        }

        public string ParallelArchivesDescription =>
            $"Mods (and custom paths) archived in parallel. Compression uses one CPU core per archive. This PC has {AppSettings.DefaultParallelArchives} logical cores, the default. Lower it if the mods are on a hard disk (HDD).";

        public ObservableCollection<CompressionRuleViewModel> CompressionRules { get; } = [];

        partial void OnSelectedThemeChanged(AppTheme value)
        {
            if (this.isApplyingSettings)
                return;

            this.themeService.Apply(value);
            _ = this.SaveThemeAsync(value);
        }

        private async Task SaveThemeAsync(AppTheme theme)
        {
            try
            {
                // Merge into the file on disk so unsaved edits on this page are neither saved nor lost.
                var paths = this.storagePathsProvider.GetPaths();
                var stored = await this.settingsStore.LoadAsync(paths.SettingsFilePath);

                await this.settingsStore.SaveAsync(paths.SettingsFilePath, stored with { Theme = theme });

                if (this.loadedSettings is not null)
                    this.loadedSettings = this.loadedSettings with { Theme = theme };
            }
            catch (Exception exception)
            {
                this.ReportError($"The theme could not be saved: {exception.Message}");
            }
        }

        [RelayCommand]
        private Task LoadAsync()
        {
            return this.RunBusyAsync(async () =>
            {
                var paths = this.storagePathsProvider.GetPaths();
                var settings = await this.settingsStore.LoadAsync(paths.SettingsFilePath);

                this.Apply(settings);
                await this.RefreshLastAppDataBackupAsync();
            });
        }

        [RelayCommand]
        private Task SaveAsync()
        {
            return this.RunBusyAsync(async () =>
            {
                var settings = this.TryBuildSettings();

                if (settings is null)
                    return;

                var paths = this.storagePathsProvider.GetPaths();
                await this.settingsStore.SaveAsync(paths.SettingsFilePath, settings);

                this.Apply(settings);
                this.ReportSuccess("Settings saved.");
            });
        }

        /// <summary>
        /// Uses the folder and the number of backups to keep as they are on the page, saved or not.
        /// </summary>
        [RelayCommand]
        private Task BackupAppDataNowAsync()
        {
            var settings = this.TryBuildSettings();

            if (settings is null)
                return Task.CompletedTask;

            return this.RunOperationAsync("App data backup", async scope =>
            {
                var result = await this.appDataBackupService.BackupNowAsync(settings, scope.CancellationToken);

                this.ReportAppDataBackup(result);
                await this.RefreshLastAppDataBackupAsync();
            });
        }

        [RelayCommand]
        private Task ExportAppDataAsync()
        {
            var settings = this.TryBuildSettings();

            if (settings is null)
                return Task.CompletedTask;

            var archivePath = this.filePickerService.PickZipToSave("Export app data", this.appDataBackupService.GetDefaultArchiveName(), settings.EffectiveAppDataBackupPath);

            if (archivePath is null)
                return Task.CompletedTask;

            return this.RunOperationAsync("Export app data", async scope =>
            {
                await this.appDataBackupService.ExportAsync(archivePath, scope.CancellationToken);
                this.ReportSuccess($"App data exported to {archivePath}.");
            });
        }

        [RelayCommand]
        private async Task ImportAppDataAsync()
        {
            var initialDirectory = this.loadedSettings?.EffectiveAppDataBackupPath;
            var archivePath = this.filePickerService.PickZipToOpen("Import app data", initialDirectory);

            if (archivePath is null)
                return;

            var confirmed = this.confirmationService.Confirm(
                "Import app data",
                $"Replace the settings, profiles and vanilla snapshots with those in\n{archivePath}?\n\nThe current data is saved as a safety backup first. The app restarts afterwards.");

            if (!confirmed)
                return;

            var imported = false;

            await this.RunOperationAsync("Import app data", async scope =>
            {
                var safetyBackupPath = await this.appDataBackupService.ImportAsync(archivePath, scope.CancellationToken);

                if (safetyBackupPath is not null)
                    this.ReportInfo($"The previous app data is saved in {safetyBackupPath}.");

                this.ReportSuccess("App data imported. Restarting...");
                imported = true;
            });

            // Restart only after the operation ended: a running operation would make the window ask before it closes.
            if (imported)
                this.shellService.RestartApplication();
        }

        [RelayCommand]
        private void OpenAppDataBackupFolder()
        {
            var settings = this.loadedSettings;

            if (settings is null)
                return;

            if (string.IsNullOrWhiteSpace(settings.EffectiveAppDataBackupPath))
            {
                this.ReportError(NoAppDataBackupFolderMessage);
                return;
            }

            try
            {
                this.shellService.OpenFolder(settings.EffectiveAppDataBackupPath);
            }
            catch (Exception exception)
            {
                this.ReportError($"The app data backup folder could not be opened: {exception.Message}");
            }
        }

        [RelayCommand]
        private void BrowseGoogleDrivePath()
        {
            var selectedPath = this.folderPickerService.PickFolder(this.GoogleDriveBackupPath);

            if (!string.IsNullOrWhiteSpace(selectedPath))
                this.GoogleDriveBackupPath = selectedPath;
        }

        [RelayCommand]
        private void BrowseSafetyBackupPath()
        {
            var selectedPath = this.folderPickerService.PickFolder(this.SafetyBackupPath);

            if (!string.IsNullOrWhiteSpace(selectedPath))
                this.SafetyBackupPath = selectedPath;
        }

        [RelayCommand]
        private void BrowseVortexAppDataPath()
        {
            var selectedPath = this.folderPickerService.PickFolder(this.VortexAppDataPath);

            if (!string.IsNullOrWhiteSpace(selectedPath))
                this.VortexAppDataPath = selectedPath;
        }

        [RelayCommand]
        private void BrowseAppDataBackupPath()
        {
            var selectedPath = this.folderPickerService.PickFolder(this.AppDataBackupPath);

            if (!string.IsNullOrWhiteSpace(selectedPath))
                this.AppDataBackupPath = selectedPath;
        }

        [RelayCommand]
        private void AddRule()
        {
            var newRule = new CompressionRuleViewModel(new CompressionRule((long)(DefaultNewRuleSizeMegabytes * 1024 * 1024), CompressionLevel.Optimal));

            // Keep the "larger files" rule last.
            var unlimitedIndex = this.CompressionRules.Select((rule, index) => (rule, index)).FirstOrDefault(item => item.rule.IsUnlimited);

            if (unlimitedIndex.rule is null)
                this.CompressionRules.Add(newRule);
            else
                this.CompressionRules.Insert(unlimitedIndex.index, newRule);
        }

        [RelayCommand(CanExecute = nameof(CanRemoveRule))]
        private void RemoveRule(CompressionRuleViewModel? rule)
        {
            if (rule is not null)
                this.CompressionRules.Remove(rule);
        }

        private static bool CanRemoveRule(CompressionRuleViewModel? rule) => rule is { IsUnlimited: false };

        private void ReportAppDataBackup(AppDataBackupResult result)
        {
            this.ReportSuccess($"App data backed up to {result.ArchivePath}.");

            if (result.RemovedArchives.Count > 0)
                this.ReportInfo($"{result.RemovedArchives.Count:N0} old app data backup(s) removed (keep {(int)this.AppDataBackupKeepCount}).");
        }

        private async Task RefreshLastAppDataBackupAsync()
        {
            var state = await this.appDataBackupService.LoadStateAsync();

            if (state.LastBackupAt is DateTime last)
                this.LastAppDataBackupText = $"Last backup: {last:yyyy-MM-dd HH:mm}";
            else
                this.LastAppDataBackupText = "No backup yet.";
        }

        /// <summary>
        /// The settings as they are on the page, or null after reporting why they are invalid.
        /// </summary>
        private AppSettings? TryBuildSettings()
        {
            var validationError = this.Validate();

            if (validationError is not null)
            {
                this.ReportError(validationError);
                return null;
            }

            var baseSettings = this.loadedSettings ?? AppSettings.Default(this.GoogleDriveBackupPath.Trim());

            return baseSettings with
            {
                Theme = this.SelectedTheme,
                GoogleDriveBackupPath = this.GoogleDriveBackupPath.Trim(),
                SafetyBackupPath = this.SafetyBackupPath.Trim(),
                VortexAppDataPath = this.VortexAppDataPath.Trim(),
                SafetyBackupRetentionDays = (int)this.SafetyBackupRetentionDays,
                MaxPreservedBackupsPerGame = (int)this.MaxPreservedBackupsPerGame,
                CompressionRules = [.. this.CompressionRules.Select(rule => rule.ToModel()).OrderBy(rule => rule.MaxSizeBytes)],
                GlobalIgnorePatterns = ParseIgnorePatterns(this.GlobalIgnorePatternsText),
                NoCompressionExtensions = ParseExtensions(this.NoCompressionExtensionsText),
                StoreComponentsLargerThanBytes = (long)Math.Round(this.StoreComponentsLargerThanGigabytes * 1024 * 1024 * 1024),
                ParallelArchives = (int)this.ParallelArchives,
                AppDataBackupPath = this.AppDataBackupPath.Trim(),
                AutoAppDataBackup = this.AutoAppDataBackup,
                AppDataBackupIntervalDays = (int)this.AppDataBackupIntervalDays,
                AppDataBackupKeepCount = (int)this.AppDataBackupKeepCount
            };
        }

        private void Apply(AppSettings settings)
        {
            this.loadedSettings = settings;
            this.isApplyingSettings = true;

            try
            {
                this.SelectedTheme = settings.Theme;
            }
            finally
            {
                this.isApplyingSettings = false;
            }

            this.GoogleDriveBackupPath = settings.GoogleDriveBackupPath;
            this.SafetyBackupPath = settings.SafetyBackupPath;
            this.VortexAppDataPath = settings.VortexAppDataPath;
            this.SafetyBackupRetentionDays = settings.SafetyBackupRetentionDays;
            this.MaxPreservedBackupsPerGame = settings.MaxPreservedBackupsPerGame;
            this.GlobalIgnorePatternsText = string.Join(Environment.NewLine, settings.GlobalIgnorePatterns);
            this.NoCompressionExtensionsText = string.Join(Environment.NewLine, settings.NoCompressionExtensions);
            this.StoreComponentsLargerThanGigabytes = Math.Round(settings.StoreComponentsLargerThanBytes / (1024.0 * 1024 * 1024), 1);
            this.ParallelArchives = settings.EffectiveParallelArchives;
            this.AppDataBackupPath = settings.AppDataBackupPath;
            this.AutoAppDataBackup = settings.AutoAppDataBackup;
            this.AppDataBackupIntervalDays = settings.AppDataBackupIntervalDays;
            this.AppDataBackupKeepCount = settings.AppDataBackupKeepCount;

            this.CompressionRules.Clear();

            foreach (var rule in settings.CompressionRules.OrderBy(rule => rule.MaxSizeBytes))
                this.CompressionRules.Add(new CompressionRuleViewModel(rule));
        }

        private string? Validate()
        {
            if (string.IsNullOrWhiteSpace(this.GoogleDriveBackupPath))
                return "Google Drive backup path cannot be empty.";

            if (string.IsNullOrWhiteSpace(this.SafetyBackupPath))
                return "Safety backup path cannot be empty.";

            if (string.IsNullOrWhiteSpace(this.VortexAppDataPath))
                return "Vortex AppData folder cannot be empty. The usual folder is " + AppSettings.DefaultVortexAppDataPath + ".";

            if (!IsWholeNumber(this.SafetyBackupRetentionDays, 1, int.MaxValue))
                return "Safety backup retention must be a whole number of days, at least 1.";

            if (!IsWholeNumber(this.MaxPreservedBackupsPerGame, 1, int.MaxValue))
                return "Max preserved backups per game must be a whole number, at least 1.";

            if (!IsWholeNumber(this.ParallelArchives, 1, 256))
                return "Archives written at the same time must be a whole number from 1 to 256.";

            if (this.StoreComponentsLargerThanGigabytes < 0 || double.IsNaN(this.StoreComponentsLargerThanGigabytes))
                return "The size limit for storing large components without compression must be 0 (off) or more.";

            if (!IsWholeNumber(this.AppDataBackupIntervalDays, 1, MaxAppDataBackupIntervalDays))
                return $"The app data backup interval must be a whole number of days from 1 to {MaxAppDataBackupIntervalDays}.";

            if (!IsWholeNumber(this.AppDataBackupKeepCount, 0, int.MaxValue))
                return "App data backups to keep must be a whole number, 0 (keep all) or more.";

            var limitedRules = this.CompressionRules.Where(rule => !rule.IsUnlimited).ToList();

            if (limitedRules.Any(rule => rule.MaxSizeMegabytes <= 0))
                return "Compression rule size limits must be greater than 0 MB.";

            if (limitedRules.Select(rule => rule.ToModel().MaxSizeBytes).Distinct().Count() != limitedRules.Count)
                return "Compression rules must have different size limits.";

            return null;
        }

        private static bool IsWholeNumber(double value, double minimum, double maximum) => value >= minimum && value <= maximum && value == Math.Floor(value);

        private static List<string> ParseIgnorePatterns(string text)
        {
            return [.. text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];
        }

        /// <summary>
        /// One extension per line, also separated by commas or spaces; "ba2", "*.ba2" and ".BA2" are saved as ".ba2".
        /// </summary>
        private static List<string> ParseExtensions(string text)
        {
            return [.. text
                .Split(['\r', '\n', ',', ';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(AppSettings.NormalizeExtension)
                .Where(extension => extension.Length > 1)
                .Distinct(StringComparer.OrdinalIgnoreCase)];
        }
    }
}