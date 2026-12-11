using System.IO.Compression;

using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Profiles;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Service.Services.Backups;
using UniversalBackupTool.Service.Services.FileSystem;
using UniversalBackupTool.Service.Services.Settings;
using UniversalBackupTool.Service.Services.Snapshots;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    /// <summary>
    /// End-to-end checks of the ignore list with a realistic Vortex layout. The list only filters the game folder
    /// components (Game configs and Changed game files): Vortex's own files there (deployment manifests, __folder_managed_by_vortex markers) are not backed up
    /// or restored. Staging, Vortex AppData and custom paths are always backed up completely, and Purge ignores the list.
    /// </summary>
    [TestFixture]
    public class IgnoreListTests
    {
        private string root = string.Empty;
        private string staging = string.Empty;
        private string appData = string.Empty;
        private string custom = string.Empty;
        private string game = string.Empty;
        private FakeStoragePathsProvider paths = null!;
        private BackupJobRunner runner = null!;
        private RestoreService restore = null!;

        [SetUp]
        public void SetUp()
        {
            this.root = TestDirectoryFactory.CreateTemporaryDirectory();
            this.staging = Path.Combine(this.root, "staging");
            this.appData = Path.Combine(this.root, "appdata");
            this.custom = Path.Combine(this.root, "custom");
            this.game = Path.Combine(this.root, "game");
            this.paths = new FakeStoragePathsProvider(Path.Combine(this.root, "app"));

            var fileSystem = new FileSystemProvider();
            this.runner = new BackupJobRunner(
                new ArchiveService(),
                fileSystem,
                new SnapshotService(fileSystem, new FakeSafetyBackupService()),
                new JsonSnapshotStore(),
                new IgnorePatternMatcher(),
                new FakeJobStateService(),
                this.paths);
            this.restore = new RestoreService(new FakeSafetyBackupService());

            // Vortex-like content outside the game folder: all of it must be backed up.
            Write(this.staging, "vortex.deployment.json", "{ staging manifest }");
            Write(this.staging, "__folder_managed_by_vortex", "");
            Write(this.staging, "ModA/plugin.esp", "mod A");
            Write(this.staging, "ModB/Data/textures/a.dds", "texture");
            Write(this.appData, "state.json", "{ vortex state }");
            Write(this.appData, "vortex.deployment.json", "{ manifest }");
            Write(this.custom, "AddOns/addon.lua", "lua");
            Write(this.custom, "AddOns/vortex.deployment.json", "{ manifest }");
            Write(this.game, "game.exe", "vanilla");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(this.root))
                Directory.Delete(this.root, recursive: true);
        }

        private static string Write(string root, string relative, string content)
        {
            var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);

            return path;
        }

        private BackupProfile CreateProfile(bool useIgnoreList = true) => new()
        {
            GameName = "Witcher",
            VortexStagingPath = this.staging,
            GameRootPath = this.game,
            CustomFolders = [Path.Combine(this.custom, "AddOns")],
            UseIgnoreList = useIgnoreList
        };

        private static readonly BackupOptions AllComponents = new(true, true, true, true);

        private static readonly BackupOptions ConfigsOnly = new(false, true, false, false);

        private AppSettings DefaultSettings() => AppSettings.Default(Path.Combine(this.root, "drive")) with { VortexAppDataPath = this.appData };

        /// <summary>
        /// Vanilla snapshot, then what a modded game folder gets afterwards: Vortex's files plus real leftovers and configs.
        /// </summary>
        private async Task PrepareModdedGameFolderAsync(BackupProfile profile)
        {
            var snapshotService = new SnapshotService(new FileSystemProvider(), new FakeSafetyBackupService());
            var baseline = await snapshotService.CreateSnapshotAsync(profile.Id, this.game);
            await new JsonSnapshotStore().SaveAsync(this.paths.GetPaths().SnapshotsDirectory, baseline);

            Write(this.game, "Data/vortex.deployment.json", "{ game manifest }");
            Write(this.game, "Data/vortex.deployment.dinput.json", "{ per-type manifest }");
            Write(this.game, "backup/Launcher/cs/__folder_managed_by_vortex", "");
            Write(this.game, "user.ini", "config");
            Write(this.game, "SKSE/Plugins/plugin.ini", "generated by a mod at runtime");
        }

        /// <summary>
        /// Every "component/relative path" stored in the archives of the given backup results.
        /// </summary>
        private async Task<List<string>> ArchivedPathsAsync(BackupBatchResult batch)
        {
            List<string> paths = [];

            foreach (var result in batch.Results)
            {
                var manifest = (await this.restore.ReadManifestAsync(result.BackupDirectory))!;

                foreach (var unit in manifest.Units)
                {
                    using var zip = ZipFile.OpenRead(Path.Combine(result.BackupDirectory, unit.ArchiveRootRelativePath, unit.ArchiveFile));
                    var prefix = string.Empty;

                    if (unit.RelativeDestination.Length > 0)
                        prefix = unit.RelativeDestination + "/";

                    paths.AddRange(zip.Entries.Select(entry => $"{unit.Component}/{prefix}{entry.FullName}"));
                }
            }

            return paths;
        }

        [Test]
        public void DefaultPatterns_MatchVortexFilesOnly()
        {
            var filter = new IgnorePatternMatcher().Create(this.DefaultSettings().GlobalIgnorePatterns);

            Assert.Multiple(() =>
            {
                Assert.That(this.DefaultSettings().GlobalIgnorePatterns, Is.EqualTo(["vortex.deployment*.json", "__folder_managed_by_vortex"]));
                Assert.That(filter.IsIgnored("vortex.deployment.json"), Is.True);
                Assert.That(filter.IsIgnored("Data/vortex.deployment.json"), Is.True);
                Assert.That(filter.IsIgnored("Data/vortex.deployment.dinput.json"), Is.True);
                Assert.That(filter.IsIgnored("VORTEX.DEPLOYMENT.JSON"), Is.True, "Windows paths are case-insensitive");
                Assert.That(filter.IsIgnored("backup/Launcher/cs/__folder_managed_by_vortex"), Is.True);
                Assert.That(filter.IsIgnored("myvortex.deployment.json"), Is.False);
                Assert.That(filter.IsIgnored("vortex.deployment.json.bak"), Is.False);
                Assert.That(filter.IsIgnored("user.ini"), Is.False);
                Assert.That(filter.IsIgnored("SKSE/Plugins/plugin.ini"), Is.False);
            });
        }

        [Test]
        public async Task SettingsWithoutDefaults_GetAllDefaultPatternsOnce()
        {
            var settingsPath = this.paths.GetPaths().SettingsFilePath;
            await File.WriteAllTextAsync(settingsPath, """{ "GoogleDriveBackupPath": "D:\\Backups", "GlobalIgnorePatterns": [ "*.log" ] }""");
            var store = new JsonSettingsStore();

            var migrated = await store.LoadAsync(settingsPath);

            Assert.Multiple(() =>
            {
                Assert.That(migrated.GlobalIgnorePatterns, Is.EqualTo(["*.log", "vortex.deployment*.json", "__folder_managed_by_vortex"]));
                Assert.That(migrated.DefaultsVersion, Is.EqualTo(AppSettings.CurrentDefaultsVersion));
            });

            // The user deletes a default in Settings; it must not come back.
            await store.SaveAsync(settingsPath, migrated with { GlobalIgnorePatterns = ["*.log", "__folder_managed_by_vortex"] });
            var reloaded = await store.LoadAsync(settingsPath);

            Assert.That(reloaded.GlobalIgnorePatterns, Is.EqualTo(["*.log", "__folder_managed_by_vortex"]));
        }

        [Test]
        public async Task SettingsFromDefaultsVersion1_OnlyGetTheNewerPattern()
        {
            // Version 1 already offered vortex.deployment*.json and the user removed it; only the version 2 pattern is added.
            var settingsPath = this.paths.GetPaths().SettingsFilePath;
            await File.WriteAllTextAsync(settingsPath, """{ "GoogleDriveBackupPath": "D:\\Backups", "GlobalIgnorePatterns": [ "*.log" ], "DefaultsVersion": 1 }""");

            var migrated = await new JsonSettingsStore().LoadAsync(settingsPath);

            Assert.That(migrated.GlobalIgnorePatterns, Is.EqualTo(["*.log", "__folder_managed_by_vortex"]));
        }

        [Test]
        public async Task Backup_StagingAppDataAndCustomPaths_AreBackedUpCompletely()
        {
            var batch = await this.runner.RunBackupAsync([this.CreateProfile()], new BackupOptions(true, false, true, true), this.DefaultSettings());
            var archived = await this.ArchivedPathsAsync(batch);

            Assert.Multiple(() =>
            {
                Assert.That(archived, Is.SupersetOf(
                [
                    "StagingFolders/vortex.deployment.json",
                    "StagingFolders/__folder_managed_by_vortex",
                    "StagingFolders/ModA/plugin.esp",
                    "StagingFolders/ModB/Data/textures/a.dds",
                    "VortexAppData/state.json",
                    "VortexAppData/vortex.deployment.json",
                    "CustomFolders/addon.lua",
                    "CustomFolders/vortex.deployment.json"
                ]));
                Assert.That(batch.Results.Sum(result => result.IgnoredFiles), Is.Zero);
            });
        }

        [Test]
        public async Task Backup_GameConfigs_SkipVortexFiles_AndKeepRealLeftoversAndConfigs()
        {
            var profile = this.CreateProfile();
            await this.PrepareModdedGameFolderAsync(profile);

            var batch = await this.runner.RunBackupAsync([profile], AllComponents, this.DefaultSettings());
            var archived = await this.ArchivedPathsAsync(batch);
            var configs = archived.Where(path => path.StartsWith("GameConfigs/", StringComparison.Ordinal)).ToList();
            var configsResult = batch.Results.Single(result => result.IgnoredFiles > 0);

            Assert.Multiple(() =>
            {
                Assert.That(configs, Is.EquivalentTo(["GameConfigs/user.ini", "GameConfigs/SKSE/Plugins/plugin.ini"]));
                Assert.That(configsResult.IgnoredFiles, Is.EqualTo(3));
                Assert.That(configsResult.IgnoredExamples, Has.Some.EqualTo("Data/vortex.deployment.json"));
                Assert.That(archived, Does.Contain("StagingFolders/__folder_managed_by_vortex"), "staging keeps Vortex's marker");
            });
        }

        [Test]
        public async Task Backup_GameConfigs_ProfileWithoutIgnoreList_KeepsVortexFiles()
        {
            var profile = this.CreateProfile(useIgnoreList: false);
            await this.PrepareModdedGameFolderAsync(profile);

            var batch = await this.runner.RunBackupAsync([profile], ConfigsOnly, this.DefaultSettings());
            var archived = await this.ArchivedPathsAsync(batch);

            Assert.Multiple(() =>
            {
                Assert.That(archived, Does.Contain("GameConfigs/Data/vortex.deployment.json"));
                Assert.That(archived, Does.Contain("GameConfigs/backup/Launcher/cs/__folder_managed_by_vortex"));
                Assert.That(batch.Results.Single().IgnoredFiles, Is.Zero);
            });
        }

        [Test]
        public async Task Restore_SkipsIgnoredGameConfigs_ButRestoresOtherComponentsCompletely()
        {
            // Backups made without the patterns contain Vortex files in every component.
            var profile = this.CreateProfile(useIgnoreList: false);
            await this.PrepareModdedGameFolderAsync(profile);
            var oldSettings = this.DefaultSettings() with { GlobalIgnorePatterns = [] };
            var batch = await this.runner.RunBackupAsync([profile], new BackupOptions(true, true, false, false), oldSettings);

            Directory.Delete(this.staging, recursive: true);
            Directory.Delete(this.game, recursive: true);

            var ignored = 0;

            foreach (var result in batch.Results)
            {
                var manifest = (await this.restore.ReadManifestAsync(result.BackupDirectory))!;
                var plan = this.restore.BuildPlan(manifest, [profile], [BackupComponent.StagingFolders, BackupComponent.GameConfigs]);
                var restored = await this.restore.RestoreAsync(result.BackupDirectory, plan, ignorePatterns: this.DefaultSettings().GlobalIgnorePatterns);
                ignored += restored.IgnoredFiles;
            }

            Assert.Multiple(() =>
            {
                Assert.That(ignored, Is.EqualTo(3));
                Assert.That(File.Exists(Path.Combine(this.game, "user.ini")), Is.True);
                Assert.That(File.Exists(Path.Combine(this.game, "SKSE", "Plugins", "plugin.ini")), Is.True);
                Assert.That(File.Exists(Path.Combine(this.game, "Data", "vortex.deployment.json")), Is.False);
                Assert.That(File.Exists(Path.Combine(this.game, "backup", "Launcher", "cs", "__folder_managed_by_vortex")), Is.False);
                Assert.That(File.Exists(Path.Combine(this.staging, "vortex.deployment.json")), Is.True, "staging is restored completely");
                Assert.That(File.Exists(Path.Combine(this.staging, "__folder_managed_by_vortex")), Is.True);
            });
        }

        [Test]
        public async Task Backup_GameConfigs_TakeOnlyNewFiles_ChangedGameFiles_AlsoTakeModifiedVanillaFiles()
        {
            var profile = this.CreateProfile();
            await this.PrepareModdedGameFolderAsync(profile);

            // A reinstall, file verification or game update rewrites vanilla files after the snapshot.
            Write(this.game, "game.exe", "vanilla, rewritten by a reinstall");

            var options = new BackupOptions(false, true, false, false, IncludeGameChanges: true);
            var batch = await this.runner.RunBackupAsync([profile], options, this.DefaultSettings());
            var archived = await this.ArchivedPathsAsync(batch);

            Assert.Multiple(() =>
            {
                Assert.That(archived.Where(path => path.StartsWith("GameConfigs/", StringComparison.Ordinal)),
                    Is.EquivalentTo(["GameConfigs/user.ini", "GameConfigs/SKSE/Plugins/plugin.ini"]));
                Assert.That(archived.Where(path => path.StartsWith("GameChanges/", StringComparison.Ordinal)),
                    Is.EquivalentTo(["GameChanges/game.exe", "GameChanges/user.ini", "GameChanges/SKSE/Plugins/plugin.ini"]),
                    "the ignore list filters Vortex's files from changed game files too");
                Assert.That(batch.Results.Select(result => Path.GetFileName(Path.GetDirectoryName(result.BackupDirectory))), Is.EquivalentTo(["configs", "changes"]));
            });
        }

        [Test]
        public async Task Restore_ChangedGameFiles_GoToTheGameFolder()
        {
            var profile = this.CreateProfile();
            await this.PrepareModdedGameFolderAsync(profile);
            Write(this.game, "game.exe", "patched vanilla");

            var batch = await this.runner.RunBackupAsync([profile], new BackupOptions(false, false, false, false, IncludeGameChanges: true), this.DefaultSettings());
            Directory.Delete(this.game, recursive: true);

            var result = batch.Results.Single();
            var manifest = (await this.restore.ReadManifestAsync(result.BackupDirectory))!;
            var plan = this.restore.BuildPlan(manifest, [profile], [BackupComponent.GameChanges]);
            await this.restore.RestoreAsync(result.BackupDirectory, plan, ignorePatterns: this.DefaultSettings().GlobalIgnorePatterns);

            Assert.Multiple(() =>
            {
                Assert.That(plan.Single().RootPath, Is.EqualTo(this.game));
                Assert.That(File.ReadAllText(Path.Combine(this.game, "game.exe")), Is.EqualTo("patched vanilla"));
                Assert.That(File.Exists(Path.Combine(this.game, "user.ini")), Is.True);
            });
        }

        [Test]
        public async Task Purge_RemovesVortexFiles_RegardlessOfTheIgnoreList()
        {
            var profile = this.CreateProfile();
            await this.PrepareModdedGameFolderAsync(profile);
            var baseline = (await new JsonSnapshotStore().LoadAsync(this.paths.GetPaths().SnapshotsDirectory, profile.Id))!.Data;

            var result = await new SnapshotService(new FileSystemProvider(), new FakeSafetyBackupService()).PurgeUnregisteredFilesAsync(this.game, baseline);

            Assert.Multiple(() =>
            {
                Assert.That(File.Exists(Path.Combine(this.game, "Data", "vortex.deployment.json")), Is.False);
                Assert.That(File.Exists(Path.Combine(this.game, "backup", "Launcher", "cs", "__folder_managed_by_vortex")), Is.False);
                Assert.That(File.Exists(Path.Combine(this.game, "user.ini")), Is.False);
                Assert.That(File.Exists(Path.Combine(this.game, "game.exe")), Is.True);
                Assert.That(result.FilesDeleted, Is.EqualTo(5));
            });
        }
    }
}