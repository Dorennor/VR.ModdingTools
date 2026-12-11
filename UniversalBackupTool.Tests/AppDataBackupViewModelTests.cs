using UniversalBackupTool.Model.Models.Operations;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Service.Services.Backups;
using UniversalBackupTool.Service.Services.Operations;
using UniversalBackupTool.Service.Services.Settings;
using UniversalBackupTool.Tests.Commons;
using UniversalBackupTool.ViewModel.ViewModels.Main;
using UniversalBackupTool.ViewModel.ViewModels.Settings;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class AppDataBackupViewModelTests
    {
        private string root = string.Empty;
        private FakeStoragePathsProvider paths = null!;
        private OperationOutputService output = null!;
        private OperationCoordinator coordinator = null!;
        private FakeDialogs dialogs = null!;
        private FakeShellService shell = null!;
        private JsonSettingsStore store = null!;
        private AppDataBackupService appDataBackup = null!;

        [SetUp]
        public async Task SetUp()
        {
            this.root = TestDirectoryFactory.CreateTemporaryDirectory();
            this.paths = new FakeStoragePathsProvider(Path.Combine(this.root, "App"));
            this.output = new OperationOutputService();
            this.coordinator = new OperationCoordinator(this.output);
            this.dialogs = new FakeDialogs();
            this.shell = new FakeShellService();
            this.store = new JsonSettingsStore();
            this.appDataBackup = new AppDataBackupService(this.paths, new FakeSafetyBackupService(), new ManualTimeProvider(new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero)));

            await this.store.SaveAsync(this.paths.GetPaths().SettingsFilePath, AppSettings.Default(Path.Combine(this.root, "Backups")));
            File.WriteAllText(this.paths.GetPaths().ProfilesFilePath, "[]");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(this.root))
                Directory.Delete(this.root, recursive: true);
        }

        private string BackupDirectory => Path.Combine(this.root, "Backups", AppSettings.AppDataBackupFolderName);

        private SettingsViewModel CreateSettingsViewModel()
        {
            return new SettingsViewModel(this.store, this.paths, this.dialogs, this.dialogs, this.dialogs, this.appDataBackup, this.shell, new FakeThemeService(), this.coordinator, this.output);
        }

        [Test]
        public async Task Settings_SaveKeepsTheAppDataBackupOptions()
        {
            var viewModel = this.CreateSettingsViewModel();
            await viewModel.LoadCommand.ExecuteAsync(null);

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.AutoAppDataBackup, Is.True, "on by default");
                Assert.That(viewModel.AppDataBackupIntervalDays, Is.EqualTo(7));
                Assert.That(viewModel.AppDataBackupKeepCount, Is.EqualTo(10));
                Assert.That(viewModel.AppDataBackupPathPlaceholder, Does.EndWith(AppSettings.AppDataBackupFolderName));
                Assert.That(viewModel.LastAppDataBackupText, Is.EqualTo("No backup yet."));
            });

            viewModel.AutoAppDataBackup = false;
            viewModel.AppDataBackupIntervalDays = 3;
            viewModel.AppDataBackupKeepCount = 0;
            viewModel.AppDataBackupPath = Path.Combine(this.paths.GetPaths().BaseDirectory, "DataBackups");
            await viewModel.SaveCommand.ExecuteAsync(null);

            var json = await File.ReadAllTextAsync(this.paths.GetPaths().SettingsFilePath);
            var saved = await this.store.LoadAsync(this.paths.GetPaths().SettingsFilePath);

            Assert.Multiple(() =>
            {
                Assert.That(saved.AutoAppDataBackup, Is.False);
                Assert.That(saved.AppDataBackupIntervalDays, Is.EqualTo(3));
                Assert.That(saved.AppDataBackupKeepCount, Is.Zero);
                Assert.That(json, Does.Contain("\"AppDataBackupPath\": \"DataBackups\""), "a folder inside the app folder is stored relative");
            });
        }

        [TestCase(0, 10)]
        [TestCase(366, 10)]
        [TestCase(7, -1)]
        [TestCase(1.5, 10)]
        public async Task Settings_InvalidAppDataBackupNumbers_AreNotSaved(double intervalDays, double keepCount)
        {
            var viewModel = this.CreateSettingsViewModel();
            await viewModel.LoadCommand.ExecuteAsync(null);

            viewModel.AppDataBackupIntervalDays = intervalDays;
            viewModel.AppDataBackupKeepCount = keepCount;
            await viewModel.SaveCommand.ExecuteAsync(null);

            var saved = await this.store.LoadAsync(this.paths.GetPaths().SettingsFilePath);

            Assert.Multiple(() =>
            {
                Assert.That(this.output.Entries.Any(entry => entry.Severity == OutputSeverity.Error), Is.True);
                Assert.That(saved.AppDataBackupIntervalDays, Is.EqualTo(7));
            });
        }

        [Test]
        public async Task Settings_BackupNow_WritesAZipAndShowsTheTime()
        {
            var viewModel = this.CreateSettingsViewModel();
            await viewModel.LoadCommand.ExecuteAsync(null);

            await viewModel.BackupAppDataNowCommand.ExecuteAsync(null);

            Assert.Multiple(() =>
            {
                Assert.That(Directory.GetFiles(this.BackupDirectory, "*.zip"), Has.Length.EqualTo(1));
                Assert.That(viewModel.LastAppDataBackupText, Is.EqualTo("Last backup: 2026-12-11 09:00"));
            });
        }

        [Test]
        public async Task Settings_WithoutAnyFolder_BackupNowAndOpenFolderAskForOne()
        {
            // A fresh install: no backup destination yet.
            await this.store.SaveAsync(this.paths.GetPaths().SettingsFilePath, AppSettings.Default(string.Empty));
            var viewModel = this.CreateSettingsViewModel();
            await viewModel.LoadCommand.ExecuteAsync(null);

            await viewModel.BackupAppDataNowCommand.ExecuteAsync(null);
            viewModel.OpenAppDataBackupFolderCommand.Execute(null);

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.AppDataBackupPathPlaceholder, Is.EqualTo("Default: a #Universal Backup Tool# folder in the backup destination"));
                Assert.That(this.output.Entries.Any(entry => entry.Severity == OutputSeverity.Error && entry.Message.Contains("backup path cannot be empty")), Is.True);
                Assert.That(this.output.Entries.Any(entry => entry.Severity == OutputSeverity.Error && entry.Message.Contains("no folder for app data backups")), Is.True);
                Assert.That(this.output.Entries.Any(entry => entry.Message.StartsWith("App data backup started")), Is.False);
                Assert.That(this.shell.OpenedFolders, Is.Empty);
            });
        }

        [Test]
        public async Task Settings_ExportThenImport_RestoresTheDataAndRestarts()
        {
            var viewModel = this.CreateSettingsViewModel();
            await viewModel.LoadCommand.ExecuteAsync(null);

            this.dialogs.NextZip = Path.Combine(this.root, "export.zip");
            await viewModel.ExportAppDataCommand.ExecuteAsync(null);

            File.WriteAllText(this.paths.GetPaths().ProfilesFilePath, "[ changed ]");
            await viewModel.ImportAppDataCommand.ExecuteAsync(null);

            Assert.Multiple(() =>
            {
                Assert.That(File.ReadAllText(this.paths.GetPaths().ProfilesFilePath), Is.EqualTo("[]"));
                Assert.That(this.dialogs.LastConfirmMessage, Does.Contain("export.zip"));
                Assert.That(this.shell.RestartCount, Is.EqualTo(1));
                Assert.That(this.coordinator.IsOperationRunning, Is.False, "the restart comes after the operation ended");
            });
        }

        [Test]
        public async Task Settings_ImportNotConfirmed_ChangesNothing()
        {
            var viewModel = this.CreateSettingsViewModel();
            await viewModel.LoadCommand.ExecuteAsync(null);

            this.dialogs.NextZip = Path.Combine(this.root, "export.zip");
            await viewModel.ExportAppDataCommand.ExecuteAsync(null);

            File.WriteAllText(this.paths.GetPaths().ProfilesFilePath, "[ changed ]");
            this.dialogs.ConfirmResult = false;
            await viewModel.ImportAppDataCommand.ExecuteAsync(null);

            Assert.Multiple(() =>
            {
                Assert.That(File.ReadAllText(this.paths.GetPaths().ProfilesFilePath), Is.EqualTo("[ changed ]"));
                Assert.That(this.shell.RestartCount, Is.Zero);
            });
        }

        [Test]
        public async Task Main_Startup_BacksUpTheAppDataInTheBackground()
        {
            var viewModel = new MainViewModel(
                this.store,
                this.paths,
                new FakeSafetyBackupService(),
                this.appDataBackup,
                new FakeJobStateService(),
                this.dialogs,
                new FakeThemeService(),
                this.coordinator,
                this.output);

            await viewModel.InitializeCommand.ExecuteAsync(null);
            await viewModel.AppDataBackupTask;

            Assert.Multiple(() =>
            {
                Assert.That(Directory.GetFiles(this.BackupDirectory, "*.zip"), Has.Length.EqualTo(1));
                Assert.That(this.output.Entries.Any(entry => entry.Message.StartsWith("App data backed up automatically")), Is.True);
            });
        }

        [Test]
        public async Task Main_Startup_WhenTheBackupFails_OnlyWarns()
        {
            // A file where the backup folder should be: the drive of the backup destination is "missing".
            Directory.CreateDirectory(Path.Combine(this.root, "Backups"));
            File.WriteAllText(this.BackupDirectory, "not a folder");

            var viewModel = new MainViewModel(
                this.store,
                this.paths,
                new FakeSafetyBackupService(),
                this.appDataBackup,
                new FakeJobStateService(),
                this.dialogs,
                new FakeThemeService(),
                this.coordinator,
                this.output);

            await viewModel.InitializeCommand.ExecuteAsync(null);
            await viewModel.AppDataBackupTask;

            Assert.That(this.output.Entries.Any(entry => entry.Severity == OutputSeverity.Warning && entry.Message.Contains("retried at the next start")), Is.True);
        }
    }
}