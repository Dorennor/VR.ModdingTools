using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Profiles;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Service.Services.Backups;
using UniversalBackupTool.Service.Services.Settings;
using UniversalBackupTool.Service.Services.Snapshots;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class BackupAndRestoreTests
    {
        private string root = string.Empty;
        private string staging = string.Empty;
        private string drive = string.Empty;
        private FakeJobStateService jobState = null!;
        private ArchiveService archive = null!;
        private BackupJobRunner runner = null!;
        private RestoreService restore = null!;
        private AppSettings settings = null!;

        [SetUp]
        public void SetUp()
        {
            this.root = TestDirectoryFactory.CreateTemporaryDirectory();
            this.staging = Path.Combine(this.root, "staging");
            this.drive = Path.Combine(this.root, "drive");
            Directory.CreateDirectory(this.staging);
            Directory.CreateDirectory(this.drive);

            var fileSystem = new FakeFileSystemProvider();
            var paths = new FakeStoragePathsProvider(Path.Combine(this.root, "app"));
            this.jobState = new FakeJobStateService();
            this.archive = new ArchiveService();
            this.runner = new BackupJobRunner(
                this.archive,
                fileSystem,
                new SnapshotService(fileSystem, new FakeSafetyBackupService()),
                new JsonSnapshotStore(),
                new IgnorePatternMatcher(),
                this.jobState,
                paths);
            this.restore = new RestoreService(new SafetyBackupService(paths, new JsonSettingsStore()));
            // Never the real %APPDATA%\Vortex of the machine running the tests.
            this.settings = AppSettings.Default(this.drive) with { VortexAppDataPath = Path.Combine(this.root, "vortex-appdata") };
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(this.root))
                Directory.Delete(this.root, recursive: true);
        }

        private BackupProfile CreateProfile(bool useIgnore = true) => new()
        {
            GameName = "Test Game",
            VortexStagingPath = this.staging,
            UseIgnoreList = useIgnore
        };

        private void Write(string relative, string content)
        {
            var path = Path.Combine(this.staging, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        private static BackupOptions StagingOnly(bool monolithic = false) => new(true, false, false, false, monolithic);

        [Test]
        public async Task Backup_Staging_CreatesArchivePerModAndManifest()
        {
            this.Write("ModA/a.txt", "A");
            this.Write("ModB/sub/b.txt", "B");
            this.Write("root.txt", "R");

            var batch = await this.runner.RunBackupAsync([this.CreateProfile()], StagingOnly(), this.settings);
            var dir = batch.Results.Single().BackupDirectory;

            var manifest = await this.restore.ReadManifestAsync(dir);
            var archiveRoot = Path.Combine(dir, "..");

            Assert.Multiple(() =>
            {
                Assert.That(batch.IsComplete, Is.True);
                Assert.That(batch.FilesArchived, Is.EqualTo(3));
                Assert.That(manifest!.Units, Has.Count.EqualTo(3));
                Assert.That(manifest.Units.SelectMany(unit => unit.FileFingerprints).All(file => file.Sha256.Length == 64), Is.True);
                Assert.That(manifest.Units.Single(unit => unit.RelativeDestination == "ModA").FileFingerprints.Single().Sha256, Is.EqualTo(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("A")))));
                Assert.That(manifest.Units.All(unit => File.Exists(Path.GetFullPath(Path.Combine(archiveRoot, unit.ArchiveFile)))), Is.True);
                Assert.That(manifest.Units.All(unit => unit.ArchiveRootRelativePath == ".."), Is.True);
                Assert.That(manifest.Units.Single(unit => unit.RelativeDestination == "ModA").ArchiveFile, Does.Match(@"^_archives/ModA__[A-F0-9]{12}\.zip$"));
                Assert.That(manifest.Units.Single(unit => unit.RelativeDestination == "ModB").ArchiveFile, Does.Match(@"^_archives/ModB__[A-F0-9]{12}\.zip$"));
                Assert.That(manifest.Units.Single(unit => unit.RelativeDestination == string.Empty).ArchiveFile, Does.Match(@"^_archives/_root_files__[A-F0-9]{12}\.zip$"));
                Assert.That(File.Exists(Path.Combine(dir, BackupManifest.FileName)), Is.True);
                Assert.That(Path.GetDirectoryName(dir), Does.StartWith(this.drive));
            });
        }

        [Test]
        public async Task Backup_ModWithVeryLongName_ShortensArchiveNameAndRestores()
        {
            const string longName = "DSR - Better Bonfires merge, Souls 2.5x, Drops 2x, Humanity 5x, Slabs, Black Knights respawn, Gargoyle and Solaire gear, Offline Covenants, Sunlight Maggot shop, Fire Keeper Souls, bonfire respawn, all boss weapons";
            this.Write($"{longName}/a.txt", "A");

            var batch = await this.runner.RunBackupAsync([this.CreateProfile()], StagingOnly(), this.settings);
            var manifest = (await this.restore.ReadManifestAsync(batch.Results.Single().BackupDirectory))!;
            var unit = manifest.Units.Single();

            Assert.Multiple(() =>
            {
                Assert.That(batch.IsComplete, Is.True);
                Assert.That(unit.RelativeDestination, Is.EqualTo(longName));
                Assert.That(Path.GetFileName(unit.ArchiveFile).Length, Is.LessThan(120));
                Assert.That(unit.ArchiveFile, Does.Match(@"^_archives/DSR - Better Bonfires merge.*__[A-F0-9]{12}\.zip$"));
            });
        }

        [Test]
        public async Task Backup_UnchangedSecondRun_ReusesModArchivesWithoutWritingFiles()
        {
            this.Write("ModA/a.txt", "A");
            this.Write("ModB/b.txt", "B");
            var profile = this.CreateProfile();

            var first = await this.runner.RunBackupAsync([profile], StagingOnly(), this.settings);
            var firstManifest = (await this.restore.ReadManifestAsync(first.Results.Single().BackupDirectory))!;
            var second = await this.runner.RunBackupAsync([profile], StagingOnly(), this.settings);
            var secondManifest = (await this.restore.ReadManifestAsync(second.Results.Single().BackupDirectory))!;

            Assert.Multiple(() =>
            {
                Assert.That(second.FilesArchived, Is.Zero);
                Assert.That(second.ModsArchived, Is.Zero);
                Assert.That(second.ModsReused, Is.EqualTo(2));
                Assert.That(secondManifest.Units.Select(unit => unit.ArchiveFile), Is.EquivalentTo(firstManifest.Units.Select(unit => unit.ArchiveFile)));
                Assert.That(Directory.GetFiles(Path.Combine(this.drive, "Test Game", "staging", "_archives"), "*.zip"), Has.Length.EqualTo(2));
            });

            File.WriteAllText(Path.Combine(this.staging, "ModA", "a.txt"), "changed");
            var plan = this.restore.BuildPlan(secondManifest, [profile], [BackupComponent.StagingFolders]);
            await this.restore.RestoreAsync(second.Results.Single().BackupDirectory, plan);
            Assert.That(File.ReadAllText(Path.Combine(this.staging, "ModA", "a.txt")), Is.EqualTo("A"));
        }

        [Test]
        public async Task Backup_MetadataChangedButContentSame_ReusesArchiveAfterHashing()
        {
            this.Write("ModA/a.txt", "same bytes");
            var profile = this.CreateProfile();
            var first = await this.runner.RunBackupAsync([profile], StagingOnly(), this.settings);
            var firstManifest = (await this.restore.ReadManifestAsync(first.Results.Single().BackupDirectory))!;
            var filePath = Path.Combine(this.staging, "ModA", "a.txt");
            var originalCreationTime = File.GetCreationTimeUtc(filePath);

            File.SetCreationTimeUtc(filePath, originalCreationTime.AddMinutes(-2));
            var second = await this.runner.RunBackupAsync([profile], StagingOnly(), this.settings);
            var secondManifest = (await this.restore.ReadManifestAsync(second.Results.Single().BackupDirectory))!;

            Assert.Multiple(() =>
            {
                Assert.That(second.FilesArchived, Is.Zero);
                Assert.That(second.ModsArchived, Is.Zero);
                Assert.That(second.ModsReused, Is.EqualTo(1));
                Assert.That(secondManifest.Units.Single().ArchiveFile, Is.EqualTo(firstManifest.Units.Single().ArchiveFile));
                Assert.That(secondManifest.Units.Single().FileFingerprints.Single().Sha256, Is.EqualTo(firstManifest.Units.Single().FileFingerprints.Single().Sha256));
            });
        }

        [Test]
        public async Task Backup_MultiComponent_UsesSeparateComponentFoldersAndRetentionPerComponent()
        {
            var appData = this.settings.VortexAppDataPath;
            Directory.CreateDirectory(appData);

            this.Write("ModA/a.txt", "A1");
            File.WriteAllText(Path.Combine(appData, "state.json"), "S1");

            var profile = this.CreateProfile();
            var options = new BackupOptions(true, false, true, false);
            var settings = this.settings with { MaxPreservedBackupsPerGame = 1 };

            await this.runner.RunBackupAsync([profile], options, settings);

            this.Write("ModA/a.txt", "A2");
            File.WriteAllText(Path.Combine(appData, "state.json"), "S2");

            await this.runner.RunBackupAsync([profile], options, settings);

            var gameRoot = Path.Combine(this.drive, "Test Game");
            var stagingRoot = Path.Combine(gameRoot, "staging");
            var sharedAppDataRoot = Path.Combine(this.drive, VortexAppDataBackup.FolderName);
            var stagingSnapshots = SnapshotFolders(stagingRoot);
            var appDataSnapshots = SnapshotFolders(sharedAppDataRoot);

            Assert.Multiple(() =>
            {
                Assert.That(Directory.Exists(stagingRoot), Is.True);
                Assert.That(Directory.Exists(Path.Combine(gameRoot, "appdata")), Is.False, "AppData is no longer backed up per game");
                Assert.That(stagingSnapshots, Has.Count.EqualTo(1));
                Assert.That(appDataSnapshots, Has.Count.EqualTo(1), "retention also applies to the shared AppData folder");
                Assert.That(Directory.GetFiles(Path.Combine(sharedAppDataRoot, "_archives")), Has.Length.EqualTo(1), "the archive of the removed snapshot is deleted too");
            });
        }

        private static List<string> SnapshotFolders(string componentRoot) => [.. Directory.GetDirectories(componentRoot).Where(path => !string.Equals(Path.GetFileName(path), "_archives", StringComparison.OrdinalIgnoreCase))];

        [Test]
        public async Task Backup_VortexAppData_IsBackedUpOncePerRun_IntoTheSharedFolder()
        {
            Directory.CreateDirectory(this.settings.VortexAppDataPath);
            File.WriteAllText(Path.Combine(this.settings.VortexAppDataPath, "state.json"), "S1");
            this.Write("ModA/a.txt", "A");

            var skyrim = this.CreateProfile() with { GameName = "Skyrim" };
            var fallout = this.CreateProfile() with { GameName = "Fallout 4" };
            var eso = this.CreateProfile() with { GameName = "ESO", UsesVortex = false, VortexStagingPath = null };

            // Only AppData selected: one shared backup, no per-game folders and no "skipped" warnings for Vortex games.
            var batch = await this.runner.RunBackupAsync([skyrim, fallout, eso], new BackupOptions(false, false, true, false), this.settings);
            var result = batch.Results.Single();
            var manifest = (await this.restore.ReadManifestAsync(result.BackupDirectory))!;

            Assert.Multiple(() =>
            {
                Assert.That(Path.GetDirectoryName(result.BackupDirectory), Is.EqualTo(Path.Combine(this.drive, VortexAppDataBackup.FolderName)));
                Assert.That(manifest.ProfileId, Is.EqualTo(VortexAppDataBackup.ProfileId));
                Assert.That(manifest.Units.Single().Component, Is.EqualTo(BackupComponent.VortexAppData));
                Assert.That(manifest.Units.Single().OriginalRootPath, Is.EqualTo(this.settings.VortexAppDataPath));
                Assert.That(Directory.Exists(Path.Combine(this.drive, "Skyrim")), Is.False);
                Assert.That(Directory.Exists(Path.Combine(this.drive, "Fallout 4")), Is.False);
                Assert.That(batch.Warnings, Has.Count.EqualTo(1));
                Assert.That(batch.Warnings.Single(), Does.Contain("\"ESO\" was skipped"));
            });

            // Staging + AppData for two games: two staging backups and still one AppData backup.
            var both = await this.runner.RunBackupAsync([skyrim, fallout], new BackupOptions(true, false, true, false), this.settings);

            Assert.Multiple(() =>
            {
                Assert.That(both.Results, Has.Count.EqualTo(3));
                Assert.That(both.Results.Count(item => item.BackupDirectory.Contains(VortexAppDataBackup.FolderName)), Is.EqualTo(1));
                Assert.That(SnapshotFolders(Path.Combine(this.drive, VortexAppDataBackup.FolderName)), Has.Count.EqualTo(2));
            });
        }

        [Test]
        public async Task Backup_EmptyStaging_WithVortexAppData_WarnsAndStillBacksUpAppData()
        {
            Directory.CreateDirectory(this.settings.VortexAppDataPath);
            File.WriteAllText(Path.Combine(this.settings.VortexAppDataPath, "state.json"), "S1");

            var batch = await this.runner.RunBackupAsync([this.CreateProfile()], new BackupOptions(true, false, true, false), this.settings);

            Assert.Multiple(() =>
            {
                Assert.That(batch.Results.Single().BackupDirectory, Does.Contain(VortexAppDataBackup.FolderName));
                Assert.That(batch.Warnings.Single(), Does.Contain("Nothing to back up for \"Test Game\""));
            });
        }

        [Test]
        public async Task Backup_VortexAppData_NotRun_WhenNoSelectedGameUsesVortex()
        {
            Directory.CreateDirectory(this.settings.VortexAppDataPath);
            File.WriteAllText(Path.Combine(this.settings.VortexAppDataPath, "state.json"), "S1");
            var addOns = Directory.CreateDirectory(Path.Combine(this.root, "AddOns")).FullName;
            File.WriteAllText(Path.Combine(addOns, "addon.lua"), "lua");
            var eso = this.CreateProfile() with { GameName = "ESO", UsesVortex = false, CustomFolders = [addOns] };

            var batch = await this.runner.RunBackupAsync([eso], new BackupOptions(false, false, true, true), this.settings);

            Assert.Multiple(() =>
            {
                Assert.That(batch.Results.Single().GameName, Is.EqualTo("ESO"));
                Assert.That(Directory.Exists(Path.Combine(this.drive, VortexAppDataBackup.FolderName)), Is.False);
            });
        }

        [Test]
        public async Task Backup_VortexAppData_LockedFile_PausesJobForTheSharedBackup()
        {
            Directory.CreateDirectory(this.settings.VortexAppDataPath);
            var locked = Path.Combine(this.settings.VortexAppDataPath, "state.log");
            File.WriteAllText(locked, "L");
            File.WriteAllText(Path.Combine(this.settings.VortexAppDataPath, "state.json"), "S1");

            BackupBatchResult batch;

            using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                batch = await this.runner.RunBackupAsync([this.CreateProfile()], new BackupOptions(false, false, true, false), this.settings);

            Assert.Multiple(() =>
            {
                Assert.That(batch.FailedFiles.Single().SourcePath, Is.EqualTo(locked));
                Assert.That(this.jobState.Saved, Is.Not.Null);
                Assert.That(this.jobState.Saved!.ProfileId, Is.EqualTo(VortexAppDataBackup.ProfileId));
            });
        }

        [Test]
        public async Task Restore_VortexAppData_GoesToTheFolderFromSettings_ForSharedAndOlderPerGameBackups()
        {
            Directory.CreateDirectory(this.settings.VortexAppDataPath);
            File.WriteAllText(Path.Combine(this.settings.VortexAppDataPath, "state.json"), "S1");

            var batch = await this.runner.RunBackupAsync([this.CreateProfile()], new BackupOptions(false, false, true, false), this.settings);
            var shared = (await this.restore.ReadManifestAsync(batch.Results.Single().BackupDirectory))!;
            var target = Path.Combine(this.root, "moved-appdata");

            // A backup made before AppData became global: the game's own profile id and its old AppData path.
            var profile = this.CreateProfile();
            var perGame = new BackupManifest
            {
                ProfileId = profile.Id,
                GameName = profile.GameName,
                IsComplete = true,
                Units = [new BackupManifestUnit(BackupComponent.VortexAppData, "vortex_appdata.zip", string.Empty, @"C:\Old\Vortex", string.Empty)]
            };

            var sharedPlan = this.restore.BuildPlan(shared, [profile], [BackupComponent.VortexAppData], target).Single();
            var perGamePlan = this.restore.BuildPlan(perGame, [profile], [BackupComponent.VortexAppData], target).Single();
            var withoutSetting = this.restore.BuildPlan(perGame, [profile], [BackupComponent.VortexAppData]).Single();

            Assert.Multiple(() =>
            {
                Assert.That(sharedPlan.RootPath, Is.EqualTo(target));
                Assert.That(sharedPlan.UsesOriginalPath, Is.False);
                Assert.That(perGamePlan.RootPath, Is.EqualTo(target));
                Assert.That(withoutSetting.RootPath, Is.EqualTo(@"C:\Old\Vortex"));
                Assert.That(withoutSetting.UsesOriginalPath, Is.True);
            });

            var result = await this.restore.RestoreAsync(batch.Results.Single().BackupDirectory, [sharedPlan]);

            Assert.That(File.ReadAllText(Path.Combine(target, "state.json")), Is.EqualTo("S1"));
            Assert.That(result.FailedPaths, Is.Empty);
        }

        [Test]
        public async Task Retention_KeepsPausedSnapshotWithoutUsingASlot_AndResumeStillCompletesIt()
        {
            this.Write("ModA/locked.txt", "L");
            this.Write("ModB/b.txt", "B");
            var lockedPath = Path.Combine(this.staging, "ModA", "locked.txt");
            var profile = this.CreateProfile();
            var settings = this.settings with { MaxPreservedBackupsPerGame = 1 };

            BackupBatchResult paused;

            using (new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                paused = await this.runner.RunBackupAsync([profile], StagingOnly(), settings);

            var pausedDirectory = paused.Results.Single().BackupDirectory;
            var pausedJob = this.jobState.Saved!;
            var pausedManifest = await ReadAnyManifestAsync(pausedDirectory);
            var pausedModB = pausedManifest.Units.Single(unit => unit.RelativeDestination == "ModB");
            var pausedModBArchive = Path.GetFullPath(Path.Combine(pausedDirectory, pausedModB.ArchiveRootRelativePath, pausedModB.ArchiveFile));

            var second = await this.runner.RunBackupAsync([profile], StagingOnly(), settings);
            var secondDirectory = second.Results.Single().BackupDirectory;

            Assert.Multiple(() =>
            {
                Assert.That(Directory.Exists(pausedDirectory), Is.True, "paused snapshot must not take or lose a retention slot");
                Assert.That(Directory.Exists(secondDirectory), Is.True);
            });

            this.Write("ModB/b.txt", "B2");
            var third = await this.runner.RunBackupAsync([profile], StagingOnly(), settings);

            Assert.Multiple(() =>
            {
                Assert.That(Directory.Exists(pausedDirectory), Is.True);
                Assert.That(Directory.Exists(secondDirectory), Is.False, "only the newest complete snapshot is kept");
                Assert.That(Directory.Exists(third.Results.Single().BackupDirectory), Is.True);
                Assert.That(File.Exists(pausedModBArchive), Is.True, "archives used by the paused snapshot must be kept");
            });

            var resumed = await this.runner.ResumeBackupAsync(pausedJob, settings);

            Assert.Multiple(async () =>
            {
                Assert.That(resumed.IsComplete, Is.True);
                Assert.That(await this.restore.ReadManifestAsync(pausedDirectory), Is.Not.Null);
            });
        }

        [Test]
        public async Task Retention_DeletesIncompleteSnapshotOfDiscardedJob()
        {
            this.Write("ModA/locked.txt", "L");
            var lockedPath = Path.Combine(this.staging, "ModA", "locked.txt");
            var profile = this.CreateProfile();
            var settings = this.settings with { MaxPreservedBackupsPerGame = 1 };

            BackupBatchResult paused;

            using (new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                paused = await this.runner.RunBackupAsync([profile], StagingOnly(), settings);

            await this.jobState.DeleteAsync(string.Empty);

            var complete = await this.runner.RunBackupAsync([profile], StagingOnly(), settings);

            Assert.Multiple(() =>
            {
                Assert.That(Directory.Exists(paused.Results.Single().BackupDirectory), Is.False);
                Assert.That(Directory.Exists(complete.Results.Single().BackupDirectory), Is.True);
            });
        }

        [Test]
        public async Task Retention_LeavesFoldersWithoutManifestUntouched()
        {
            this.Write("ModA/a.txt", "A");
            var profile = this.CreateProfile();
            var settings = this.settings with { MaxPreservedBackupsPerGame = 1 };
            var stray = Path.Combine(this.drive, "Test Game", "staging", "user folder");
            Directory.CreateDirectory(stray);
            File.WriteAllText(Path.Combine(stray, "notes.txt"), "keep me");

            await this.runner.RunBackupAsync([profile], StagingOnly(), settings);
            this.Write("ModA/a.txt", "A2");
            await this.runner.RunBackupAsync([profile], StagingOnly(), settings);

            Assert.That(File.Exists(Path.Combine(stray, "notes.txt")), Is.True);
        }

        private static async Task<BackupManifest> ReadAnyManifestAsync(string directory)
        {
            await using var stream = File.OpenRead(Path.Combine(directory, BackupManifest.FileName));
            var options = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());

            return (await System.Text.Json.JsonSerializer.DeserializeAsync<BackupManifest>(stream, options))!;
        }

        [Test]
        public async Task Backup_ChangedOneMod_ArchivesOnlyThatMod()
        {
            this.Write("ModA/a.txt", "A");
            this.Write("ModB/b.txt", "B");
            var profile = this.CreateProfile();
            var first = await this.runner.RunBackupAsync([profile], StagingOnly(), this.settings);
            var firstManifest = (await this.restore.ReadManifestAsync(first.Results.Single().BackupDirectory))!;

            this.Write("ModB/b.txt", "updated B");
            var second = await this.runner.RunBackupAsync([profile], StagingOnly(), this.settings);
            var secondManifest = (await this.restore.ReadManifestAsync(second.Results.Single().BackupDirectory))!;
            var oldA = firstManifest.Units.Single(unit => unit.RelativeDestination == "ModA");
            var newA = secondManifest.Units.Single(unit => unit.RelativeDestination == "ModA");
            var oldB = firstManifest.Units.Single(unit => unit.RelativeDestination == "ModB");
            var newB = secondManifest.Units.Single(unit => unit.RelativeDestination == "ModB");

            Assert.Multiple(() =>
            {
                Assert.That(second.FilesArchived, Is.EqualTo(1));
                Assert.That(second.ModsArchived, Is.EqualTo(1));
                Assert.That(second.ModsReused, Is.EqualTo(1));
                Assert.That(newA.ArchiveFile, Is.EqualTo(oldA.ArchiveFile));
                Assert.That(newB.ArchiveFile, Is.Not.EqualTo(oldB.ArchiveFile));
            });
        }

        [Test]
        public async Task Backup_RemovedMod_IsOmittedFromNewSnapshotButOldSnapshotRemainsRestorable()
        {
            this.Write("ModA/a.txt", "A");
            this.Write("ModB/b.txt", "B");
            var profile = this.CreateProfile();
            var first = await this.runner.RunBackupAsync([profile], StagingOnly(), this.settings);
            var firstDirectory = first.Results.Single().BackupDirectory;
            File.Delete(Path.Combine(this.staging, "ModB", "b.txt"));
            Directory.Delete(Path.Combine(this.staging, "ModB"));

            var second = await this.runner.RunBackupAsync([profile], StagingOnly(), this.settings);
            var secondManifest = (await this.restore.ReadManifestAsync(second.Results.Single().BackupDirectory))!;
            var firstManifest = await this.restore.ReadManifestAsync(firstDirectory);

            Assert.Multiple(() =>
            {
                Assert.That(second.ModsRemoved, Is.EqualTo(1));
                Assert.That(secondManifest.Units.Select(unit => unit.RelativeDestination), Is.EqualTo(["ModA"]));
                Assert.That(firstManifest!.Units, Has.Count.EqualTo(2));
            });
        }

        [Test]
        public async Task Backup_Monolithic_CreatesSingleArchive()
        {
            this.Write("ModA/a.txt", "A");
            this.Write("ModB/b.txt", "B");

            var batch = await this.runner.RunBackupAsync([this.CreateProfile()], StagingOnly(monolithic: true), this.settings);
            var dir = batch.Results.Single().BackupDirectory;
            var manifest = await this.restore.ReadManifestAsync(dir);

            Assert.Multiple(() =>
            {
                Assert.That(Directory.GetFiles(dir, "*.zip", SearchOption.AllDirectories), Has.Length.EqualTo(1));
                Assert.That(manifest!.IsMonolithic, Is.True);
            });

            var profile = this.CreateProfile();
            File.WriteAllText(Path.Combine(this.staging, "ModA", "a.txt"), "changed");
            var plan = this.restore.BuildPlan(manifest!, [profile], [BackupComponent.StagingFolders]);
            await this.restore.RestoreAsync(dir, plan);
            Assert.That(File.ReadAllText(Path.Combine(this.staging, "ModA", "a.txt")), Is.EqualTo("A"));
        }

        [Test]
        public async Task Backup_Staging_IsNeverFilteredByTheIgnoreList()
        {
            // The ignore list only applies to Game configs; staging is always backed up completely.
            this.Write("ModA/a.txt", "A");
            this.Write("ModA/skip.log", "L");
            var settings = this.settings with { GlobalIgnorePatterns = ["*.log"] };

            var batch = await this.runner.RunBackupAsync([this.CreateProfile(true)], StagingOnly(), settings);

            Assert.Multiple(() =>
            {
                Assert.That(batch.FilesArchived, Is.EqualTo(2));
                Assert.That(batch.Results.Single().IgnoredFiles, Is.Zero);
            });
        }

        [Test]
        public async Task Backup_GameConfigsWithoutSnapshot_AddsWarning()
        {
            this.Write("ModA/a.txt", "A");
            var profile = this.CreateProfile() with { GameRootPath = Path.Combine(this.root, "game") };
            Directory.CreateDirectory(profile.GameRootPath!);

            var batch = await this.runner.RunBackupAsync([profile], new BackupOptions(true, true, false, false), this.settings);

            Assert.That(batch.Results.Single().Warnings, Is.Not.Empty);
        }

        [Test]
        public async Task Backup_ProfileWithoutVortex_GetsNoVortexComponents_AndIsSkippedWhenNothingElseApplies()
        {
            this.Write("ModA/a.txt", "A");
            var addOns = Directory.CreateDirectory(Path.Combine(this.root, "AddOns")).FullName;
            File.WriteAllText(Path.Combine(addOns, "addon.lua"), "lua");

            // A stale staging path must be ignored once the profile is not managed by Vortex.
            var eso = this.CreateProfile() with { GameName = "ESO", UsesVortex = false, CustomFolders = [addOns] };
            var skyrim = this.CreateProfile() with { GameName = "Skyrim" };

            var withCustom = await this.runner.RunBackupAsync([eso], new BackupOptions(true, false, true, true), this.settings);
            var stagingOnly = await this.runner.RunBackupAsync([eso, skyrim], StagingOnly(), this.settings);

            Assert.Multiple(() =>
            {
                Assert.That(withCustom.Results.Single().BackupDirectory, Does.Contain(Path.Combine("ESO", "custom")));
                Assert.That(Directory.Exists(Path.Combine(this.settings.GoogleDriveBackupPath, "ESO", "staging")), Is.False);
                Assert.That(stagingOnly.Results.Single().GameName, Is.EqualTo("Skyrim"));
                Assert.That(stagingOnly.Warnings.Single(), Does.Contain("\"ESO\" was skipped"));
                Assert.That(async () => await this.runner.RunBackupAsync([eso], StagingOnly(), this.settings),
                    Throws.InstanceOf<InvalidOperationException>().With.Message.Contains("not managed by Vortex"));
            });
        }

        [Test]
        public void Backup_WithoutBackupPath_Throws()
        {
            this.Write("ModA/a.txt", "A");

            Assert.That(
                async () => await this.runner.RunBackupAsync([this.CreateProfile()], StagingOnly(), this.settings with { GoogleDriveBackupPath = "" }),
                Throws.InstanceOf<InvalidOperationException>());
        }

        [Test]
        public void Backup_NothingToBackUp_Throws()
        {
            Assert.That(async () => await this.runner.RunBackupAsync([this.CreateProfile()], StagingOnly(), this.settings), Throws.InstanceOf<InvalidOperationException>());
        }

        [Test]
        public async Task Backup_Cancelled_RemovesPartialBackupFolder()
        {
            this.Write("ModA/a.txt", "A");
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.That(
                async () => await this.runner.RunBackupAsync([this.CreateProfile()], StagingOnly(), this.settings, null, cts.Token),
                Throws.InstanceOf<OperationCanceledException>());

            await Task.Yield();
            Assert.That(Directory.EnumerateFiles(this.drive, "*", SearchOption.AllDirectories), Is.Empty);
        }

        [Test]
        public async Task Backup_LockedFile_SavesJobState_AndResumeCompletesIt()
        {
            this.Write("ModA/a.txt", "A");
            this.Write("ModA/locked.txt", "L");
            var lockedPath = Path.Combine(this.staging, "ModA", "locked.txt");

            BackupBatchResult batch;

            using (new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                batch = await this.runner.RunBackupAsync([this.CreateProfile()], StagingOnly(), this.settings);

            Assert.Multiple(() =>
            {
                Assert.That(batch.IsComplete, Is.False);
                Assert.That(this.jobState.Saved, Is.Not.Null);
                Assert.That(this.jobState.Saved!.FailedFiles, Has.Count.EqualTo(1));
            });

            var pendingMove = this.jobState.Saved!.PendingArchiveMoves.Single();
            File.Move(pendingMove.TemporaryPath, pendingMove.FinalPath);

            var snapshotDirectory = batch.Results.Single().BackupDirectory;
            Assert.That(await this.restore.ReadManifestAsync(snapshotDirectory), Is.Null);

            var resumed = await this.runner.ResumeBackupAsync(this.jobState.Saved!, this.settings);
            var manifest = await this.restore.ReadManifestAsync(snapshotDirectory);
            var unit = manifest!.Units.Single();
            var archiveRoot = Path.GetFullPath(Path.Combine(snapshotDirectory, unit.ArchiveRootRelativePath));

            Assert.Multiple(() =>
            {
                Assert.That(resumed.IsComplete, Is.True);
                Assert.That(this.jobState.Saved, Is.Null);
                Assert.That(this.jobState.DeleteCount, Is.EqualTo(1));
                Assert.That(manifest.IsComplete, Is.True);
                Assert.That(manifest.Units.SelectMany(item => item.FileFingerprints).All(file => file.Sha256.Length == 64), Is.True);
            });

            using var zip = ZipFile.OpenRead(Path.Combine(archiveRoot, unit.ArchiveFile));
            Assert.That(zip.Entries.Select(e => e.FullName), Is.EquivalentTo(["a.txt", "locked.txt"]));
        }

        [Test]
        public async Task Restore_RoundTrip_RestoresFilesAndCreatesSafetyBackup()
        {
            this.Write("ModA/a.txt", "original");
            this.Write("ModB/b.txt", "B");
            var profile = this.CreateProfile();
            var batch = await this.runner.RunBackupAsync([profile], StagingOnly(), this.settings);
            var dir = batch.Results.Single().BackupDirectory;

            File.WriteAllText(Path.Combine(this.staging, "ModA", "a.txt"), "changed");
            File.Delete(Path.Combine(this.staging, "ModB", "b.txt"));

            var manifest = await this.restore.ReadManifestAsync(dir);
            var plan = this.restore.BuildPlan(manifest!, [profile], [BackupComponent.StagingFolders]);
            var result = await this.restore.RestoreAsync(dir, plan);

            Assert.Multiple(() =>
            {
                Assert.That(File.ReadAllText(Path.Combine(this.staging, "ModA", "a.txt")), Is.EqualTo("original"));
                Assert.That(File.ReadAllText(Path.Combine(this.staging, "ModB", "b.txt")), Is.EqualTo("B"));
                Assert.That(result.FilesRestored, Is.EqualTo(2));
                Assert.That(result.SafetyBackupPath, Is.Not.Null);
                Assert.That(File.Exists(result.SafetyBackupPath), Is.True);
            });

            using var safety = ZipFile.OpenRead(result.SafetyBackupPath!);
            Assert.That(safety.Entries, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task BuildPlan_ProfileMatchedByNameOrFallsBackToOriginalPath()
        {
            this.Write("ModA/a.txt", "A");
            var profile = this.CreateProfile();
            var batch = await this.runner.RunBackupAsync([profile], StagingOnly(), this.settings);
            var manifest = (await this.restore.ReadManifestAsync(batch.Results.Single().BackupDirectory))!;

            var movedStaging = Path.Combine(this.root, "moved");
            var renamed = profile with { Id = Guid.NewGuid(), VortexStagingPath = movedStaging };

            var byName = this.restore.BuildPlan(manifest, [renamed], [BackupComponent.StagingFolders]);
            var fallback = this.restore.BuildPlan(manifest, [], [BackupComponent.StagingFolders]);

            Assert.Multiple(() =>
            {
                Assert.That(byName.Single().RootPath, Is.EqualTo(movedStaging));
                Assert.That(byName.Single().UsesOriginalPath, Is.False);
                Assert.That(fallback.Single().RootPath, Is.EqualTo(this.staging));
                Assert.That(fallback.Single().UsesOriginalPath, Is.True);
            });
        }

        [Test]
        public async Task ReadManifest_MissingOrInvalid_ReturnsNull()
        {
            var empty = Path.Combine(this.root, "empty");
            Directory.CreateDirectory(empty);
            Assert.That(await this.restore.ReadManifestAsync(empty), Is.Null);

            await File.WriteAllTextAsync(Path.Combine(empty, BackupManifest.FileName), "{ not json");
            Assert.That(await this.restore.ReadManifestAsync(empty), Is.Null);
        }

        [Test]
        public async Task Restore_ZipSlipEntry_IsRejected()
        {
            var backupDir = Path.Combine(this.root, "evil");
            Directory.CreateDirectory(backupDir);

            using (var zip = ZipFile.Open(Path.Combine(backupDir, "evil.zip"), ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("../../escaped.txt");
                await using var stream = entry.Open();
                await stream.WriteAsync("x"u8.ToArray());
            }

            var destination = Path.Combine(this.root, "dest", "inner");
            var unit = new BackupManifestUnit(BackupComponent.StagingFolders, "evil.zip", string.Empty, destination, string.Empty);
            var plan = new[] { new RestorePlanItem(unit, destination, destination, true) };

            Assert.That(async () => await this.restore.RestoreAsync(backupDir, plan), Throws.Exception);
            Assert.That(File.Exists(Path.Combine(this.root, "escaped.txt")), Is.False);
        }

        [Test]
        public async Task Restore_MissingArchive_Throws()
        {
            var backupDir = Path.Combine(this.root, "none");
            Directory.CreateDirectory(backupDir);
            var destination = Path.Combine(this.root, "dest");
            var unit = new BackupManifestUnit(BackupComponent.StagingFolders, "missing.zip", string.Empty, destination, string.Empty);

            Assert.That(async () => await this.restore.RestoreAsync(backupDir, [new RestorePlanItem(unit, destination, destination, true)]), Throws.Exception);
            await Task.CompletedTask;
        }

        [Test]
        public void Restore_ArchiveRootTraversal_IsRejected()
        {
            var backupDir = Path.Combine(this.root, "snapshot");
            Directory.CreateDirectory(backupDir);
            var destination = Path.Combine(this.root, "dest");
            var unit = new BackupManifestUnit(BackupComponent.StagingFolders, "outside.zip", string.Empty, destination, string.Empty)
            {
                ArchiveRootRelativePath = "..\\.."
            };

            Assert.That(
                async () => await this.restore.RestoreAsync(backupDir, [new RestorePlanItem(unit, destination, destination, true)]),
                Throws.InstanceOf<InvalidDataException>());
        }
    }
}