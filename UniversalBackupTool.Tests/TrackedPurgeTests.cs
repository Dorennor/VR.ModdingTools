using System.Runtime.InteropServices;

using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Profiles;
using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Model.Models.Snapshots;
using UniversalBackupTool.Service.Services.Backups;
using UniversalBackupTool.Service.Services.FileSystem;
using UniversalBackupTool.Service.Services.Snapshots;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    /// <summary>
    /// Purge after a game update: the snapshot no longer matches, so the files of the game's own backups are removed,
    /// but only while their content still matches the backup.
    /// </summary>
    [TestFixture]
    public class TrackedPurgeTests
    {
        private string root = string.Empty;
        private string game = string.Empty;
        private string staging = string.Empty;
        private string drive = string.Empty;
        private FakeStoragePathsProvider paths = null!;
        private FileSystemProvider fileSystem = null!;
        private FakeSafetyBackupService safety = null!;
        private BackupJobRunner runner = null!;
        private TrackedFilesPurgeService purge = null!;
        private AppSettings settings = null!;
        private BackupProfile profile = null!;
        private SnapshotData baseline = null!;

        [SetUp]
        public async Task SetUp()
        {
            this.root = TestDirectoryFactory.CreateTemporaryDirectory();
            this.game = Path.Combine(this.root, "game");
            this.staging = Path.Combine(this.root, "staging");
            this.drive = Path.Combine(this.root, "drive");
            this.paths = new FakeStoragePathsProvider(Path.Combine(this.root, "app"));
            this.fileSystem = new FileSystemProvider();
            this.safety = new FakeSafetyBackupService();
            this.runner = new BackupJobRunner(
                new ArchiveService(),
                this.fileSystem,
                new SnapshotService(this.fileSystem, new FakeSafetyBackupService()),
                new JsonSnapshotStore(),
                new IgnorePatternMatcher(),
                new FakeJobStateService(),
                this.paths);
            this.purge = new TrackedFilesPurgeService(this.fileSystem, this.safety);
            this.settings = AppSettings.Default(this.drive) with { VortexAppDataPath = Path.Combine(this.root, "vortex-appdata") };
            this.profile = new BackupProfile { GameName = "Witcher", GameRootPath = this.game, VortexStagingPath = this.staging };

            // Vanilla game, then its snapshot.
            Write(this.game, "game.exe", "v1");
            Write(this.game, "Data/base.pak", "vanilla");
            Directory.CreateDirectory(Path.Combine(this.game, "Saves"));

            this.baseline = await new SnapshotService(this.fileSystem, new FakeSafetyBackupService()).CreateSnapshotAsync(this.profile.Id, this.game);
            await new JsonSnapshotStore().SaveAsync(this.paths.GetPaths().SnapshotsDirectory, this.baseline);

            // Modding: new files and folders, a config, an overwritten original file and a Vortex hardlink.
            Write(this.game, "Mods/MyMod/script.lua", "mod script");
            Write(this.game, "Mods/MyMod/Sub/data.bin", "mod data");
            Write(this.game, "Data/mod.pak", "mod pak");
            Write(this.game, "user.ini", "config");
            Write(this.game, "Data/base.pak", "modded vanilla");
            HardLink(Path.Combine(this.game, "Data/vortex.pak"), Write(this.staging, "SomeMod/vortex.pak", "vortex deployed"));

            await this.runner.RunBackupAsync([this.profile], new BackupOptions(false, true, false, false, IncludeGameChanges: true), this.settings);

            // The game updates: it replaces an original file and a file a mod had added, and writes a log.
            Write(this.game, "game.exe", "v2");
            Write(this.game, "Data/mod.pak", "updated by the game");
            Write(this.game, "Logs/new.log", "written after the backup");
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

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateHardLinkW(string newFileName, string existingFileName, IntPtr securityAttributes);

        private static void HardLink(string link, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link)!);

            if (!CreateHardLinkW(link, target, IntPtr.Zero))
                Assert.Ignore($"Hardlinks are not supported here (error {Marshal.GetLastWin32Error()}).");
        }

        private Task<TrackedPurgePlan> PlanAsync() => this.purge.BuildPlanAsync(this.profile, this.game, this.baseline, this.drive);

        private static TrackedFileStatus StatusOf(TrackedPurgePlan plan, string path) => plan.Files.Single(file => file.RelativePath == path).Status;

        [Test]
        public async Task Plan_RemovesOnlyUnchangedFilesOfTheBackups_AndKeepsTheRest()
        {
            var plan = await this.PlanAsync();

            Assert.Multiple(() =>
            {
                Assert.That(plan.Backups, Has.Count.EqualTo(2), "newest Changed game files and Game configs backups");
                Assert.That(StatusOf(plan, "Mods/MyMod/script.lua"), Is.EqualTo(TrackedFileStatus.Remove));
                Assert.That(StatusOf(plan, "Mods/MyMod/Sub/data.bin"), Is.EqualTo(TrackedFileStatus.Remove));
                Assert.That(StatusOf(plan, "user.ini"), Is.EqualTo(TrackedFileStatus.Remove));
                Assert.That(StatusOf(plan, "Data/mod.pak"), Is.EqualTo(TrackedFileStatus.ChangedSinceBackup));
                Assert.That(StatusOf(plan, "Data/base.pak"), Is.EqualTo(TrackedFileStatus.OriginalGameFile));
                Assert.That(StatusOf(plan, "Data/vortex.pak"), Is.EqualTo(TrackedFileStatus.VortexLink));
                Assert.That(plan.Files.Select(file => file.RelativePath), Does.Not.Contain("game.exe"), "not in any backup");
                Assert.That(plan.Files.Select(file => file.RelativePath), Does.Not.Contain("Logs/new.log"), "created after the backup");
                Assert.That(plan.Folders, Is.EqualTo(["Mods/MyMod/Sub", "Mods/MyMod", "Mods"]), "deepest first, vanilla folders excluded");
                Assert.That(plan.FilesAlreadyGone, Is.Zero);
            });
        }

        [Test]
        public async Task Purge_DeletesThePlannedFilesAndEmptyModFolders_WithASafetyBackup()
        {
            var plan = await this.PlanAsync();
            var result = await this.purge.PurgeAsync(plan);

            Assert.Multiple(() =>
            {
                Assert.That(result.FilesDeleted, Is.EqualTo(3));
                Assert.That(result.FoldersRemoved, Is.EqualTo(3));
                Assert.That(result.FilesKept, Is.Empty);
                Assert.That(this.safety.LastFiles.Select(file => file.EntryName), Is.EquivalentTo(["Mods/MyMod/script.lua", "Mods/MyMod/Sub/data.bin", "user.ini"]));
                Assert.That(this.safety.LastCategory, Is.EqualTo("Purge"));
                Assert.That(Directory.Exists(Path.Combine(this.game, "Mods")), Is.False);
                Assert.That(File.Exists(Path.Combine(this.game, "user.ini")), Is.False);
                Assert.That(File.ReadAllText(Path.Combine(this.game, "Data", "mod.pak")), Is.EqualTo("updated by the game"));
                Assert.That(File.ReadAllText(Path.Combine(this.game, "Data", "base.pak")), Is.EqualTo("modded vanilla"));
                Assert.That(File.Exists(Path.Combine(this.game, "Data", "vortex.pak")), Is.True, "Vortex links are left to Vortex");
                Assert.That(File.Exists(Path.Combine(this.staging, "SomeMod", "vortex.pak")), Is.True);
                Assert.That(File.ReadAllText(Path.Combine(this.game, "game.exe")), Is.EqualTo("v2"));
                Assert.That(File.Exists(Path.Combine(this.game, "Logs", "new.log")), Is.True);
                Assert.That(Directory.Exists(Path.Combine(this.game, "Saves")), Is.True, "empty vanilla folders stay");
            });
        }

        [Test]
        public async Task Purge_KeepsAFileThatChangedAfterThePreview_AndItsFolder()
        {
            var plan = await this.PlanAsync();
            var script = Path.Combine(this.game, "Mods", "MyMod", "script.lua");
            File.WriteAllText(script, "edited after the preview, longer than before");

            var result = await this.purge.PurgeAsync(plan);

            Assert.Multiple(() =>
            {
                Assert.That(result.FilesKept, Is.EqualTo(["Mods/MyMod/script.lua"]));
                Assert.That(File.Exists(script), Is.True);
                Assert.That(Directory.Exists(Path.Combine(this.game, "Mods", "MyMod", "Sub")), Is.False);
                Assert.That(result.FoldersKept, Is.EqualTo(2), "Mods/MyMod and Mods still hold the kept file");
            });
        }

        [Test]
        public async Task Plan_UsesTheNewestCompleteBackup()
        {
            // Newer backups of both components without the mod folder: their files are what counts now.
            Directory.Delete(Path.Combine(this.game, "Mods"), recursive: true);
            await this.runner.RunBackupAsync([this.profile], new BackupOptions(false, true, false, false, IncludeGameChanges: true), this.settings);
            Write(this.game, "Mods/MyMod/script.lua", "mod script");

            var plan = await this.PlanAsync();

            Assert.Multiple(() =>
            {
                Assert.That(plan.Backups.SelectMany(backup => backup.Manifest.Units).SelectMany(unit => unit.FileFingerprints).Select(file => file.RelativePath),
                    Does.Not.Contain("Mods/MyMod/script.lua"));
                Assert.That(plan.Files.Select(file => file.RelativePath), Does.Not.Contain("Mods/MyMod/script.lua"));
                Assert.That(StatusOf(plan, "Logs/new.log"), Is.EqualTo(TrackedFileStatus.Remove), "in the newer backups");
                Assert.That(StatusOf(plan, "game.exe"), Is.EqualTo(TrackedFileStatus.OriginalGameFile));
            });
        }

        [Test]
        public async Task Plan_WithoutBackups_HasNothingToDo()
        {
            var other = this.profile with { Id = Guid.NewGuid(), GameName = "Other Game" };

            var plan = await this.purge.BuildPlanAsync(other, this.game, this.baseline, this.drive);

            Assert.Multiple(() =>
            {
                Assert.That(plan.HasBackups, Is.False);
                Assert.That(plan.Files, Is.Empty);
                Assert.That(plan.Folders, Is.Empty);
            });
        }

        [Test]
        public async Task Plan_ReportsFilesAlreadyGone()
        {
            File.Delete(Path.Combine(this.game, "user.ini"));

            var plan = await this.PlanAsync();

            Assert.Multiple(() =>
            {
                Assert.That(plan.FilesAlreadyGone, Is.EqualTo(1));
                Assert.That(plan.Files.Select(file => file.RelativePath), Does.Not.Contain("user.ini"));
            });
        }
    }
}