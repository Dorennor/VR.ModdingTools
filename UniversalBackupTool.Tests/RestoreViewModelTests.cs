using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Profiles;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Service.Services.Backups;
using UniversalBackupTool.Service.Services.Operations;
using UniversalBackupTool.Service.Services.Paths;
using UniversalBackupTool.Service.Services.Profiles;
using UniversalBackupTool.Service.Services.Settings;
using UniversalBackupTool.Tests.Commons;
using UniversalBackupTool.ViewModel.ViewModels.Restore;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class RestoreViewModelTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new JsonStringEnumConverter() } };

        private static readonly DateTimeOffset Older = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset Newer = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

        private string root = string.Empty;
        private string backups = string.Empty;
        private FakeStoragePathsProvider paths = null!;
        private OperationOutputService output = null!;
        private OperationCoordinator coordinator = null!;
        private FakeDialogs dialogs = null!;
        private FakeVortexProcess vortex = null!;

        [SetUp]
        public void SetUp()
        {
            this.root = TestDirectoryFactory.CreateTemporaryDirectory();
            this.backups = Path.Combine(this.root, "Backups");
            this.paths = new FakeStoragePathsProvider(this.root);
            this.output = new OperationOutputService();
            this.coordinator = new OperationCoordinator(this.output);
            this.dialogs = new FakeDialogs();
            this.vortex = new FakeVortexProcess();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(this.root))
                Directory.Delete(this.root, recursive: true);
        }

        private Task SaveSettingsAsync(string? backupRoot = null)
        {
            return new JsonSettingsStore().SaveAsync(this.paths.GetPaths().SettingsFilePath, AppSettings.Default(backupRoot ?? this.backups));
        }

        private async Task<RestoreViewModel> LoadAsync(params BackupProfile[] profiles)
        {
            await new JsonProfileStore().SaveAsync(this.paths.GetPaths().ProfilesFilePath, profiles);

            var viewModel = new RestoreViewModel(
                new JsonProfileStore(),
                new JsonSettingsStore(),
                this.paths,
                new RestoreService(new FakeSafetyBackupService()),
                this.dialogs,
                this.dialogs,
                new PathDriveService(new FakeDrives()),
                this.vortex,
                this.coordinator,
                this.output);

            await viewModel.LoadCommand.ExecuteAsync(null);
            await viewModel.BackupListLoad;

            return viewModel;
        }

        private BackupProfile Game(string name) => new() { GameName = name, GameRootPath = Path.Combine(this.root, "Installed", name) };

        private static async Task ChooseGameAsync(RestoreViewModel viewModel, string displayName)
        {
            viewModel.SelectedGame = viewModel.Games.Single(game => game.DisplayName == displayName);
            await viewModel.BackupListLoad;
        }

        /// <summary>
        /// Writes a dated backup folder the way the backup runner lays it out, with one archive holding <paramref name="fileName"/>.
        /// </summary>
        private string WriteBackup(string relativeFolder, DateTimeOffset createdAt, BackupComponent component = BackupComponent.GameConfigs, string gameName = "Skyrim", bool isComplete = true, string fileName = "settings.ini")
        {
            var folder = Path.Combine(this.backups, relativeFolder);
            var archiveName = Path.GetFileName(folder) + ".zip";
            var archivesFolder = Path.Combine(Path.GetDirectoryName(folder)!, "_archives");

            Directory.CreateDirectory(folder);
            Directory.CreateDirectory(archivesFolder);

            using (var archive = ZipFile.Open(Path.Combine(archivesFolder, archiveName), ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry(fileName).Open()))
                writer.Write("restored");

            var unit = new BackupManifestUnit(component, $"_archives/{archiveName}", string.Empty, Path.Combine(this.root, "Original"), string.Empty) { ArchiveRootRelativePath = ".." };
            var manifest = new BackupManifest { GameName = gameName, CreatedAt = createdAt, IsComplete = isComplete, Units = [unit] };

            File.WriteAllText(Path.Combine(folder, BackupManifest.FileName), JsonSerializer.Serialize(manifest, JsonOptions));

            return folder;
        }

        [Test]
        public async Task Games_ListEveryProfileSorted_ThenVortexAppData_AndNothingIsChosen()
        {
            await this.SaveSettingsAsync();

            var viewModel = await this.LoadAsync(this.Game("Witcher 3"), this.Game("Fallout 4"));

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.Games.Select(game => game.DisplayName), Is.EqualTo(["Fallout 4", "Witcher 3", "Vortex AppData (all games)"]));
                Assert.That(viewModel.SelectedGame, Is.Null);
                Assert.That(viewModel.BackupListMessage, Is.EqualTo("Choose a game to see its backups."));
            });
        }

        [Test]
        public async Task Games_WithoutVortexGames_DoNotOfferVortexAppData()
        {
            await this.SaveSettingsAsync();

            var viewModel = await this.LoadAsync(new BackupProfile { GameName = "ESO", UsesVortex = false });

            Assert.That(viewModel.Games.Select(game => game.DisplayName), Is.EqualTo(["ESO"]));
        }

        [Test]
        public async Task Games_ListGamesThatAreNotInstalled_EvenWithOnlyInstalledGamesOn()
        {
            await new JsonSettingsStore().SaveAsync(this.paths.GetPaths().SettingsFilePath, AppSettings.Default(this.backups) with { ShowOnlyInstalledGames = true });

            var viewModel = await this.LoadAsync(this.Game("Not On This PC"));

            Assert.That(viewModel.Games.Select(game => game.DisplayName), Does.Contain("Not On This PC"));
        }

        [Test]
        public async Task ChoosingGame_ListsItsBackupsPerComponent_NewestFirst()
        {
            await this.SaveSettingsAsync();
            this.WriteBackup(@"Skyrim\configs\2026-10-01_12-00-00", Older);
            var newest = this.WriteBackup(@"Skyrim\configs\2026-11-01_12-00-00", Newer);
            this.WriteBackup(@"Skyrim\staging\2026-10-01_12-00-00", Older, BackupComponent.StagingFolders);
            this.WriteBackup(@"Fallout 4\configs\2026-11-01_12-00-00", Newer, gameName: "Fallout 4");

            var viewModel = await this.LoadAsync(this.Game("Skyrim"), this.Game("Fallout 4"));
            await ChooseGameAsync(viewModel, "Skyrim");

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.BackupGroups.Select(group => group.Title), Is.EqualTo(["Staging folders", "Game configs"]));
                Assert.That(viewModel.BackupGroups[1].Backups, Has.Count.EqualTo(2));
                Assert.That(viewModel.BackupGroups[1].Backups[0].Folder, Is.EqualTo(newest));
                Assert.That(viewModel.BackupGroups[1].Backups[0].PartsText, Is.EqualTo("1 part"));
                Assert.That(viewModel.HasBackupListMessage, Is.False);
            });
        }

        [Test]
        public async Task ChoosingGame_LeavesOutWhatCannotBeRestored()
        {
            await this.SaveSettingsAsync();
            var complete = this.WriteBackup(@"Skyrim\configs\2026-11-01_12-00-00", Newer);
            this.WriteBackup(@"Skyrim\configs\2026-11-02_12-00-00", Newer, isComplete: false);
            Directory.CreateDirectory(Path.Combine(this.backups, @"Skyrim\configs\no-manifest"));
            var damaged = Path.Combine(this.backups, @"Skyrim\configs\damaged");
            Directory.CreateDirectory(damaged);
            File.WriteAllText(Path.Combine(damaged, BackupManifest.FileName), "{ not json");

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await ChooseGameAsync(viewModel, "Skyrim");

            Assert.That(viewModel.BackupGroups.Single().Backups.Select(backup => backup.Folder), Is.EqualTo([complete]));
        }

        [Test]
        public async Task ChoosingGame_FindsOlderBackupsWithoutAComponentFolder_AndSeveralComponents()
        {
            await this.SaveSettingsAsync();
            var folder = this.WriteBackup(@"Skyrim\2024-01-31_12-00-00", Older);
            var manifestPath = Path.Combine(folder, BackupManifest.FileName);
            var manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath), JsonOptions)!;
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(
                manifest with { IsMonolithic = true, Units = [manifest.Units[0], manifest.Units[0] with { Component = BackupComponent.StagingFolders }] },
                JsonOptions));
            this.WriteBackup(@"Skyrim\configs\2026-11-01_12-00-00", Newer);

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await ChooseGameAsync(viewModel, "Skyrim");

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.BackupGroups.Select(group => group.Title), Is.EqualTo(["Game configs", "Several components"]));
                Assert.That(viewModel.BackupGroups[1].Backups.Single().Folder, Is.EqualTo(folder));
                Assert.That(viewModel.BackupGroups[1].Backups.Single().PartsText, Is.EqualTo("2 parts"));
            });
        }

        [Test]
        public async Task ChoosingVortexAppData_ListsTheSharedBackups()
        {
            await this.SaveSettingsAsync();
            var shared = this.WriteBackup(@"#Vortex AppData#\2026-11-01_12-00-00", Newer, BackupComponent.VortexAppData, VortexAppDataBackup.FolderName);

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await ChooseGameAsync(viewModel, "Vortex AppData (all games)");

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.BackupGroups.Single().Title, Is.EqualTo("Vortex AppData"));
                Assert.That(viewModel.BackupGroups.Single().Backups.Single().Folder, Is.EqualTo(shared));
            });
        }

        [Test]
        public async Task ChoosingGame_WithoutBackups_SaysSo()
        {
            await this.SaveSettingsAsync();

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await ChooseGameAsync(viewModel, "Skyrim");

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.BackupGroups, Is.Empty);
                Assert.That(viewModel.BackupListMessage, Does.StartWith("No backups of Skyrim found"));
            });
        }

        [Test]
        public async Task ChoosingGame_WithoutDestination_PointsToSettings()
        {
            await this.SaveSettingsAsync(string.Empty);

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await ChooseGameAsync(viewModel, "Skyrim");

            Assert.That(viewModel.BackupListMessage, Does.Contain("Settings"));
        }

        [Test]
        public async Task SelectBackup_OpensItsOptions_WithEveryComponentOnAgain()
        {
            await this.SaveSettingsAsync();
            var folder = this.WriteBackup(@"Skyrim\configs\2026-11-01_12-00-00", Newer);

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await ChooseGameAsync(viewModel, "Skyrim");
            viewModel.RestoreGameConfigs = false;

            Assert.That(viewModel.HasRestoreManifest, Is.False, "nothing is chosen before the button is used");

            viewModel.SelectBackupCommand.Execute(viewModel.BackupGroups.Single().Backups.Single());

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.HasRestoreManifest, Is.True);
                Assert.That(viewModel.RestoreFolderPath, Is.EqualTo(folder));
                Assert.That(viewModel.RestoreHasGameConfigs, Is.True);
                Assert.That(viewModel.RestoreHasStaging, Is.False);
                Assert.That(viewModel.RestoreGameConfigs, Is.True);
                Assert.That(viewModel.RestorePlanLines.Single(), Does.StartWith("Game configs: 1 archive part(s)").And.Contain(Path.Combine(this.root, "Installed", "Skyrim")));
            });
        }

        [Test]
        public async Task ChoosingAnotherGame_ClosesTheOptions()
        {
            await this.SaveSettingsAsync();
            this.WriteBackup(@"Skyrim\configs\2026-11-01_12-00-00", Newer);

            var viewModel = await this.LoadAsync(this.Game("Skyrim"), this.Game("Fallout 4"));
            await ChooseGameAsync(viewModel, "Skyrim");
            viewModel.SelectBackupCommand.Execute(viewModel.BackupGroups.Single().Backups.Single());

            await ChooseGameAsync(viewModel, "Fallout 4");

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.HasRestoreManifest, Is.False);
                Assert.That(viewModel.RestoreFolderPath, Is.Null);
                Assert.That(viewModel.BackupGroups, Is.Empty);
            });
        }

        [Test]
        public async Task OpeningThePageAgain_KeepsTheChoice_AndFindsNewBackups()
        {
            await this.SaveSettingsAsync();
            var folder = this.WriteBackup(@"Skyrim\configs\2026-10-01_12-00-00", Older);

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await ChooseGameAsync(viewModel, "Skyrim");
            viewModel.SelectBackupCommand.Execute(viewModel.BackupGroups.Single().Backups.Single());

            this.WriteBackup(@"Skyrim\configs\2026-11-01_12-00-00", Newer);
            await viewModel.LoadCommand.ExecuteAsync(null);
            await viewModel.BackupListLoad;

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.SelectedGame?.GameName, Is.EqualTo("Skyrim"));
                Assert.That(viewModel.RestoreFolderPath, Is.EqualTo(folder));
                Assert.That(viewModel.BackupGroups.Single().Backups, Has.Count.EqualTo(2));
            });
        }

        [Test]
        public async Task OpeningThePageAgain_ClosesTheOptions_WhenTheBackupIsGone()
        {
            await this.SaveSettingsAsync();
            var folder = this.WriteBackup(@"Skyrim\configs\2026-10-01_12-00-00", Older);

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await ChooseGameAsync(viewModel, "Skyrim");
            viewModel.SelectBackupCommand.Execute(viewModel.BackupGroups.Single().Backups.Single());

            Directory.Delete(folder, recursive: true);
            await viewModel.LoadCommand.ExecuteAsync(null);
            await viewModel.BackupListLoad;

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.HasRestoreManifest, Is.False);
                Assert.That(viewModel.BackupGroups, Is.Empty);
            });
        }

        [Test]
        public async Task Restore_FromAListedBackup_ExtractsIntoTheProfileFolder()
        {
            await this.SaveSettingsAsync();
            this.WriteBackup(@"Skyrim\configs\2026-11-01_12-00-00", Newer);

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await ChooseGameAsync(viewModel, "Skyrim");
            viewModel.SelectBackupCommand.Execute(viewModel.BackupGroups.Single().Backups.Single());

            await viewModel.RestoreCommand.ExecuteAsync(null);

            var restored = Path.Combine(this.root, "Installed", "Skyrim", "settings.ini");

            Assert.That(File.ReadAllText(restored), Is.EqualTo("restored"));
        }

        [Test]
        public async Task Restore_NotConfirmed_ChangesNothing()
        {
            await this.SaveSettingsAsync();
            this.WriteBackup(@"Skyrim\configs\2026-11-01_12-00-00", Newer);
            this.dialogs.ConfirmResult = false;

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await ChooseGameAsync(viewModel, "Skyrim");
            viewModel.SelectBackupCommand.Execute(viewModel.BackupGroups.Single().Backups.Single());

            await viewModel.RestoreCommand.ExecuteAsync(null);

            Assert.That(Directory.Exists(Path.Combine(this.root, "Installed", "Skyrim")), Is.False);
        }

        [Test]
        public async Task Browse_StillOpensABackupThatIsNotListed()
        {
            await this.SaveSettingsAsync();
            var folder = this.WriteBackup(@"Renamed Game\configs\2026-11-01_12-00-00", Newer, gameName: "Renamed Game");
            this.dialogs.NextFolder = folder;

            var viewModel = await this.LoadAsync(this.Game("Skyrim"));
            await viewModel.BrowseRestoreFolderCommand.ExecuteAsync(null);

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.HasRestoreManifest, Is.True);
                Assert.That(viewModel.RestoreFolderPath, Is.EqualTo(folder));
                Assert.That(viewModel.RestoreSummary, Does.StartWith("Renamed Game"));
            });
        }
    }
}