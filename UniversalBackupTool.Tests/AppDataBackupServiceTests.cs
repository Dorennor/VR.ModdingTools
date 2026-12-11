using System.IO.Compression;

using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Model.Models.Storage;
using UniversalBackupTool.Service.Services.Backups;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class AppDataBackupServiceTests
    {
        private static readonly DateTimeOffset Start = new(2026, 12, 11, 14, 30, 0, TimeSpan.Zero);

        private string root = string.Empty;
        private FakeStoragePathsProvider pathsProvider = null!;
        private AppStoragePaths paths = null!;
        private FakeSafetyBackupService safetyBackups = null!;
        private ManualTimeProvider clock = null!;
        private AppDataBackupService service = null!;
        private AppSettings settings = null!;

        [SetUp]
        public void SetUp()
        {
            this.root = TestDirectoryFactory.CreateTemporaryDirectory();
            this.pathsProvider = new FakeStoragePathsProvider(Path.Combine(this.root, "App"));
            this.paths = this.pathsProvider.GetPaths();
            this.safetyBackups = new FakeSafetyBackupService();
            this.clock = new ManualTimeProvider(Start);
            this.service = new AppDataBackupService(this.pathsProvider, this.safetyBackups, this.clock);
            this.settings = AppSettings.Default(Path.Combine(this.root, "Backups"));

            File.WriteAllText(this.paths.SettingsFilePath, "settings v1");
            File.WriteAllText(this.paths.ProfilesFilePath, "profiles v1");
            this.WriteData(Path.Combine("Snapshots", "Skyrim.json"), "skyrim snapshot");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(this.root))
                Directory.Delete(this.root, recursive: true);
        }

        private string BackupDirectory => Path.Combine(this.root, "Backups", AppSettings.AppDataBackupFolderName);

        [Test]
        public async Task BackupNow_StoresSettingsProfilesAndSnapshots_ButNotLogsTempOrSafetyBackups()
        {
            this.WriteData(Path.Combine("Snapshots", "Skyrim.json.tmp"), "half written");
            this.WriteData(Path.Combine("Logs", "2026-12-11.log"), "log");
            this.WriteData(Path.Combine("Temp", "active_backup_job.json"), "job");
            this.WriteData(Path.Combine("SafetyBackups", "General", "x.zip"), "zip");

            var result = await this.service.BackupNowAsync(this.settings);

            Assert.Multiple(() =>
            {
                Assert.That(result.Outcome, Is.EqualTo(AppDataBackupOutcome.Created));
                Assert.That(result.ArchivePath, Is.EqualTo(Path.Combine(this.BackupDirectory, "UniversalBackupTool-data-2026-12-11_14-30-00.zip")));
                Assert.That(ReadEntryNames(result.ArchivePath!), Is.EquivalentTo(["backup-info.json", "settings.json", "profiles.json", "Snapshots/Skyrim.json"]));
                Assert.That(Directory.GetFiles(this.BackupDirectory, "*.pending"), Is.Empty);
            });
        }

        [Test]
        public async Task BackupNow_UsesTheConfiguredFolderInsteadOfTheBackupDestination()
        {
            var folder = Path.Combine(this.root, "Elsewhere");

            var result = await this.service.BackupNowAsync(this.settings with { AppDataBackupPath = folder });

            Assert.That(Path.GetDirectoryName(result.ArchivePath), Is.EqualTo(folder));
        }

        [Test]
        public async Task BackupIfDue_WithoutAnyFolder_SkipsInsteadOfWritingToTheCurrentDirectory()
        {
            var fresh = this.settings with { GoogleDriveBackupPath = string.Empty, AppDataBackupPath = string.Empty };

            var result = await this.service.BackupIfDueAsync(fresh);

            Assert.Multiple(() =>
            {
                Assert.That(fresh.EffectiveAppDataBackupPath, Is.Empty);
                Assert.That(result.Outcome, Is.EqualTo(AppDataBackupOutcome.NoFolder));
                Assert.That(Directory.Exists(Path.Combine(Environment.CurrentDirectory, AppSettings.AppDataBackupFolderName)), Is.False);
            });
        }

        [Test]
        public async Task BackupNow_WithoutAnyFolder_Fails()
        {
            var fresh = this.settings with { GoogleDriveBackupPath = string.Empty, AppDataBackupPath = string.Empty };

            await Assert.ThatAsync(() => this.service.BackupNowAsync(fresh), Throws.TypeOf<InvalidOperationException>());
        }

        [Test]
        public async Task BackupIfDue_WhenSwitchedOff_WritesNothing()
        {
            var result = await this.service.BackupIfDueAsync(this.settings with { AutoAppDataBackup = false });

            Assert.Multiple(() =>
            {
                Assert.That(result.Outcome, Is.EqualTo(AppDataBackupOutcome.Disabled));
                Assert.That(Directory.Exists(this.BackupDirectory), Is.False);
            });
        }

        [Test]
        public async Task BackupIfDue_FollowsTheIntervalAndSkipsUnchangedData()
        {
            var first = await this.service.BackupIfDueAsync(this.settings);

            this.clock.Advance(TimeSpan.FromDays(6));
            File.WriteAllText(this.paths.ProfilesFilePath, "profiles v2");
            var beforeInterval = await this.service.BackupIfDueAsync(this.settings);

            this.clock.Advance(TimeSpan.FromDays(1));
            var changed = await this.service.BackupIfDueAsync(this.settings);

            this.clock.Advance(TimeSpan.FromDays(8));
            var unchanged = await this.service.BackupIfDueAsync(this.settings);

            Assert.Multiple(() =>
            {
                Assert.That(first.Outcome, Is.EqualTo(AppDataBackupOutcome.Created), "the first start backs up");
                Assert.That(beforeInterval.Outcome, Is.EqualTo(AppDataBackupOutcome.NotDue), "6 of 7 days");
                Assert.That(changed.Outcome, Is.EqualTo(AppDataBackupOutcome.Created), "due and the profiles changed");
                Assert.That(unchanged.Outcome, Is.EqualTo(AppDataBackupOutcome.Unchanged), "due, but nothing changed");
                Assert.That(Directory.GetFiles(this.BackupDirectory, "*.zip"), Has.Length.EqualTo(2));
            });
        }

        [Test]
        public async Task BackupIfDue_ANewSnapshotCountsAsAChange()
        {
            await this.service.BackupIfDueAsync(this.settings);

            this.clock.Advance(TimeSpan.FromDays(7));
            this.WriteData(Path.Combine("Snapshots", "Fallout4.json"), "fallout snapshot");

            var result = await this.service.BackupIfDueAsync(this.settings);

            Assert.That(result.Outcome, Is.EqualTo(AppDataBackupOutcome.Created));
        }

        [Test]
        public async Task BackupNow_KeepsOnlyTheNewestBackups()
        {
            var limited = this.settings with { AppDataBackupKeepCount = 2 };
            List<string> created = [];

            for (var i = 0; i < 4; i++)
            {
                created.Add((await this.service.BackupNowAsync(limited)).ArchivePath!);
                this.clock.Advance(TimeSpan.FromMinutes(1));
            }

            var unrelated = Path.Combine(this.BackupDirectory, "notes.zip");
            File.WriteAllText(unrelated, "kept");
            var last = await this.service.BackupNowAsync(limited);

            Assert.Multiple(() =>
            {
                Assert.That(Directory.GetFiles(this.BackupDirectory, "UniversalBackupTool-data-*.zip"), Is.EquivalentTo([created[3], last.ArchivePath]));
                Assert.That(last.RemovedArchives, Is.EquivalentTo([created[2]]));
                Assert.That(File.Exists(unrelated), Is.True, "only the tool's own backups are pruned");
            });
        }

        [Test]
        public async Task BackupNow_KeepCountZero_KeepsAll()
        {
            var unlimited = this.settings with { AppDataBackupKeepCount = 0 };

            for (var i = 0; i < 12; i++)
            {
                await this.service.BackupNowAsync(unlimited);
                this.clock.Advance(TimeSpan.FromMinutes(1));
            }

            Assert.That(Directory.GetFiles(this.BackupDirectory, "*.zip"), Has.Length.EqualTo(12));
        }

        [Test]
        public async Task Export_WritesTheChosenFile_AndLeavesTheScheduleAlone()
        {
            var target = Path.Combine(this.root, "Export", "my data.zip");

            await this.service.ExportAsync(target);
            var state = await this.service.LoadStateAsync();

            Assert.Multiple(() =>
            {
                Assert.That(ReadEntryNames(target), Does.Contain("profiles.json"));
                Assert.That(state.LastBackupAt, Is.Null);
                Assert.That(Directory.Exists(this.BackupDirectory), Is.False);
            });
        }

        [Test]
        public async Task Import_ReplacesTheData_AndSavesTheCurrentDataFirst()
        {
            var backup = (await this.service.BackupNowAsync(this.settings)).ArchivePath!;

            File.WriteAllText(this.paths.SettingsFilePath, "settings v2");
            File.WriteAllText(this.paths.ProfilesFilePath, "profiles v2");
            this.WriteData(Path.Combine("Snapshots", "Fallout4.json"), "made after the backup");

            var safetyBackup = await this.service.ImportAsync(backup);

            Assert.Multiple(() =>
            {
                Assert.That(File.ReadAllText(this.paths.SettingsFilePath), Is.EqualTo("settings v1"));
                Assert.That(File.ReadAllText(this.paths.ProfilesFilePath), Is.EqualTo("profiles v1"));
                Assert.That(Directory.GetFiles(this.paths.SnapshotsDirectory).Select(Path.GetFileName), Is.EquivalentTo(["Skyrim.json"]));
                Assert.That(safetyBackup, Is.Not.Null);
                Assert.That(this.safetyBackups.LastFiles.Select(file => file.EntryName), Does.Contain("Snapshots/Fallout4.json"));
                Assert.That(Directory.GetDirectories(this.paths.TempDirectory), Is.Empty, "the unpacked copy is removed");
            });
        }

        [Test]
        public async Task Import_OfAnotherZip_IsRefusedAndChangesNothing()
        {
            var foreign = Path.Combine(this.root, "foreign.zip");

            using (var archive = ZipFile.Open(foreign, ZipArchiveMode.Create))
                WriteEntry(archive, "settings.json", "evil");

            await Assert.ThatAsync(() => this.service.ImportAsync(foreign), Throws.TypeOf<InvalidDataException>());

            Assert.Multiple(() =>
            {
                Assert.That(File.ReadAllText(this.paths.SettingsFilePath), Is.EqualTo("settings v1"));
                Assert.That(this.safetyBackups.CallCount, Is.Zero);
            });
        }

        [TestCase("Snapshots/../../outside.txt")]
        [TestCase("Logs/2026-12-11.log")]
        public async Task Import_WithAnEntryOutsideTheData_IsRefused(string entryName)
        {
            var backup = (await this.service.BackupNowAsync(this.settings)).ArchivePath!;

            using (var archive = ZipFile.Open(backup, ZipArchiveMode.Update))
                WriteEntry(archive, entryName, "x");

            await Assert.ThatAsync(() => this.service.ImportAsync(backup), Throws.TypeOf<InvalidDataException>());

            Assert.Multiple(() =>
            {
                Assert.That(File.Exists(Path.Combine(this.root, "outside.txt")), Is.False);
                Assert.That(this.safetyBackups.CallCount, Is.Zero);
            });
        }

        private void WriteData(string relativePath, string content)
        {
            var path = Path.Combine(this.paths.BaseDirectory, relativePath);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        private static List<string> ReadEntryNames(string archivePath)
        {
            using var archive = ZipFile.OpenRead(archivePath);

            return [.. archive.Entries.Select(entry => entry.FullName)];
        }

        private static void WriteEntry(ZipArchive archive, string name, string content)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());

            writer.Write(content);
        }
    }
}