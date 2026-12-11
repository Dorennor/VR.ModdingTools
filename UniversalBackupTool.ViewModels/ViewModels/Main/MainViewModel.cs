using System.Collections.ObjectModel;
using System.Reflection;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using UniversalBackupTool.Interface.Interfaces.Appearance;
using UniversalBackupTool.Interface.Interfaces.Backups;
using UniversalBackupTool.Interface.Interfaces.Dialogs;
using UniversalBackupTool.Interface.Interfaces.Jobs;
using UniversalBackupTool.Interface.Interfaces.Operations;
using UniversalBackupTool.Interface.Interfaces.Settings;
using UniversalBackupTool.Interface.Interfaces.Storage;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Jobs;
using UniversalBackupTool.Model.Models.Operations;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.ViewModel.ViewModels.Base;

namespace UniversalBackupTool.ViewModel.ViewModels.Main
{
    public partial class MainViewModel : BasicViewModel
    {
        private const string ReadyText = "Ready";
        private const string StartingText = "Starting...";
        private const string Separator = "  ·  ";

        private readonly ISettingsStore settingsStore;
        private readonly IAppStoragePathsProvider storagePathsProvider;
        private readonly ISafetyBackupService safetyBackupService;
        private readonly IAppDataBackupService appDataBackupService;
        private readonly IBackupJobStateService backupJobStateService;
        private readonly IConfirmationService confirmationService;
        private readonly IThemeService themeService;

        private bool closeRequested;

        public MainViewModel(
            ISettingsStore settingsStore,
            IAppStoragePathsProvider storagePathsProvider,
            ISafetyBackupService safetyBackupService,
            IAppDataBackupService appDataBackupService,
            IBackupJobStateService backupJobStateService,
            IConfirmationService confirmationService,
            IThemeService themeService,
            IOperationCoordinator operationCoordinator,
            IOperationOutputService operationOutputService)
            : base(operationOutputService, operationCoordinator)
        {
            this.settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
            this.storagePathsProvider = storagePathsProvider ?? throw new ArgumentNullException(nameof(storagePathsProvider));
            this.safetyBackupService = safetyBackupService ?? throw new ArgumentNullException(nameof(safetyBackupService));
            this.appDataBackupService = appDataBackupService ?? throw new ArgumentNullException(nameof(appDataBackupService));
            this.backupJobStateService = backupJobStateService ?? throw new ArgumentNullException(nameof(backupJobStateService));
            this.confirmationService = confirmationService ?? throw new ArgumentNullException(nameof(confirmationService));
            this.themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));

            this.OutputEntries = this.Output.Entries;
            this.Coordinator.StateChanged += (_, _) => this.UpdateOperationState();
        }

        /// <summary>
        /// Raised when the window should close, after a running operation finished cancelling.
        /// </summary>
        public event EventHandler? CloseRequested;

        [ObservableProperty]
        public partial string ApplicationTitle { get; set; } = "Universal Backup Tool";

        [ObservableProperty]
        public partial AppSettings? Settings { get; set; }

        [ObservableProperty]
        public partial ActiveBackupJob? PausedJob { get; set; }

        [ObservableProperty]
        public partial bool IsOperationRunning { get; set; }

        [ObservableProperty]
        public partial string? OperationTitle { get; set; }

        [ObservableProperty]
        public partial double ProgressPercent { get; set; }

        [ObservableProperty]
        public partial bool IsProgressIndeterminate { get; set; }

        [ObservableProperty]
        public partial string? ProgressText { get; set; }

        [ObservableProperty]
        public partial string? CurrentItemText { get; set; }

        [ObservableProperty]
        public partial bool IsCancelling { get; set; }

        /// <summary>
        /// Whether the Output tool window is shown. It opens automatically when an operation starts.
        /// </summary>
        [ObservableProperty]
        public partial bool IsOutputVisible { get; set; } = true;

        /// <summary>
        /// Left part of the status bar: "Ready" or the running operation and its current phase.
        /// </summary>
        [ObservableProperty]
        public partial string StatusText { get; set; } = ReadyText;

        [ObservableProperty]
        public partial string? ProgressPercentText { get; set; }

        /// <summary>
        /// Files and bytes done of the running phase ("93 / 2,337 files · 230.9 MB / 1.2 GB"). Shown next to the progress
        /// bar, apart from <see cref="StatusText"/>, so a long phase text can never push it out of view.
        /// </summary>
        [ObservableProperty]
        public partial string? ProgressCountsText { get; set; }

        /// <summary>
        /// Full status with counters and the current file; the status bar tooltip, as the phase text may be cut off.
        /// </summary>
        [ObservableProperty]
        public partial string? StatusToolTip { get; set; }

        public ReadOnlyObservableCollection<OutputEntry> OutputEntries { get; }

        public string LogsDirectory => this.storagePathsProvider.GetPaths().LogsDirectory;

        /// <summary>
        /// The startup app data backup started by <see cref="InitializeCommand"/>; exposed so tests can wait for it.
        /// </summary>
        public Task AppDataBackupTask { get; private set; } = Task.CompletedTask;

        [RelayCommand]
        private Task InitializeAsync()
        {
            return this.RunBusyAsync(async () =>
            {
                var paths = this.storagePathsProvider.GetPaths();

                this.Settings = await this.settingsStore.LoadAsync(paths.SettingsFilePath);

                this.themeService.Apply(this.Settings.Theme);

                await this.safetyBackupService.CleanupExpiredAsync(this.Settings);

                var job = await this.backupJobStateService.LoadAsync(paths.ActiveBackupJobFilePath);

                if (job is { IsCompleted: false })
                    this.PausedJob = job;
                else
                    this.PausedJob = null;

                var version = Assembly.GetEntryAssembly()?.GetName().Version;
                this.ReportInfo($"Universal Backup Tool {version?.ToString(3)} started. Application data: {paths.BaseDirectory}");

                if (this.PausedJob is not null)
                    this.ReportWarning($"A previous backup is incomplete ({this.PausedJob.FailedFiles.Count:N0} file(s) were in use). Open Backup and select Continue Backup.");

                // Runs in the background: the window is usable at once, and a missing backup drive only costs a warning.
                this.AppDataBackupTask = this.BackupAppDataIfDueAsync(this.Settings);
            });
        }

        private async Task BackupAppDataIfDueAsync(AppSettings settings)
        {
            try
            {
                var result = await Task.Run(() => this.appDataBackupService.BackupIfDueAsync(settings));

                if (result.Outcome == AppDataBackupOutcome.Created)
                    this.ReportInfo($"App data backed up automatically to {result.ArchivePath}.");
            }
            catch (Exception exception)
            {
                this.ReportWarning($"The automatic app data backup failed and is retried at the next start: {exception.Message}");
            }
        }

        [RelayCommand]
        private void ClearOutput() => this.Output.Clear();

        [RelayCommand]
        private void CancelOperation() => this.Coordinator.CancelCurrent();

        [RelayCommand]
        private void HideOutput() => this.IsOutputVisible = false;

        [RelayCommand]
        private void ToggleOutput() => this.IsOutputVisible = !this.IsOutputVisible;

        /// <summary>
        /// Called when the window is closing. Returns true when it may close now. While an operation is running the user is
        /// asked to cancel it; the window then closes through <see cref="CloseRequested"/> once the operation has stopped.
        /// </summary>
        public bool TryPrepareClose()
        {
            if (!this.Coordinator.IsOperationRunning)
                return true;

            if (this.closeRequested)
                return false;

            var operationName = this.Coordinator.CurrentOperationName;

            if (!this.confirmationService.Confirm("Operation in progress", $"\"{operationName}\" is still running.\n\nCancel it and exit when it has stopped?"))
                return false;

            // The operation may have finished while the confirmation dialog was open.
            if (!this.Coordinator.IsOperationRunning)
                return true;

            this.closeRequested = true;
            this.ReportWarning($"Exit requested: waiting for \"{operationName}\" to stop.");
            this.Coordinator.CancelCurrent();

            return false;
        }

        private void UpdateOperationState()
        {
            var wasRunning = this.IsOperationRunning;

            this.IsOperationRunning = this.Coordinator.IsOperationRunning;
            this.OperationTitle = this.Coordinator.CurrentOperationName;
            this.IsCancelling = this.Coordinator.IsCancellationRequested;

            if (!this.IsOperationRunning)
            {
                this.ResetProgress();

                if (this.closeRequested)
                    this.CloseRequested?.Invoke(this, EventArgs.Empty);

                return;
            }

            if (!wasRunning)
                this.IsOutputVisible = true;

            this.ShowProgress(this.Coordinator.CurrentProgress);
        }

        private void ResetProgress()
        {
            this.ProgressPercent = 0;
            this.IsProgressIndeterminate = false;
            this.ProgressText = null;
            this.ProgressPercentText = null;
            this.ProgressCountsText = null;
            this.CurrentItemText = null;
            this.StatusText = ReadyText;
            this.StatusToolTip = null;
        }

        private void ShowProgress(BackupProgress? progress)
        {
            if (progress is null)
            {
                this.IsProgressIndeterminate = true;
                this.ProgressPercent = 0;
                this.ProgressPercentText = null;
                this.ProgressCountsText = null;
                this.ProgressText = StartingText;
                this.CurrentItemText = null;
            }
            else
            {
                this.IsProgressIndeterminate = progress.TotalBytes <= 0 && progress.TotalFiles <= 0;
                this.ProgressPercent = progress.Fraction * 100;
                this.ProgressPercentText = null;

                if (!this.IsProgressIndeterminate)
                    this.ProgressPercentText = $"{this.ProgressPercent:0}%";

                this.ProgressCountsText = FormatCounts(progress);
                this.ProgressText = progress.Phase;

                if (this.ProgressCountsText is not null)
                    this.ProgressText = $"{progress.Phase}: {this.ProgressCountsText}";

                this.CurrentItemText = progress.CurrentItem;
            }

            if (this.IsCancelling)
                this.StatusText = $"{this.OperationTitle}: cancelling...";
            else
                this.StatusText = $"{this.OperationTitle}{Separator}{progress?.Phase ?? StartingText}";

            this.StatusToolTip = $"{this.OperationTitle}{Separator}{this.ProgressText}";

            if (this.CurrentItemText is not null)
                this.StatusToolTip += Environment.NewLine + this.CurrentItemText;
        }

        private static string? FormatCounts(BackupProgress progress)
        {
            if (progress.TotalBytes <= 0 && progress.TotalFiles <= 0)
                return null;

            List<string> parts = [];

            if (progress.TotalFiles > 0)
                parts.Add($"{progress.FilesProcessed:N0} / {progress.TotalFiles:N0} files");

            if (progress.TotalBytes > 0)
                parts.Add($"{FormatBytes(progress.BytesProcessed)} / {FormatBytes(progress.TotalBytes)}");

            return string.Join(Separator, parts);
        }

        private static string FormatBytes(long bytes)
        {
            string[] units = ["B", "KB", "MB", "GB", "TB"];
            double value = bytes;
            var unit = 0;

            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            return $"{value:0.#} {units[unit]}";
        }
    }
}