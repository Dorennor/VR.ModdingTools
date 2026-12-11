using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;

using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.FileSystem;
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
    /// Real hardlinks, symlinks and junctions. Symlink tests are skipped when the machine does not allow creating them
    /// (Developer Mode off and not elevated); hardlinks and junctions need no privileges.
    /// </summary>
    [TestFixture]
    public class LinkHandlingTests
    {
        private string root = string.Empty;
        private string game = string.Empty;
        private string staging = string.Empty;
        private string outside = string.Empty;
        private FileSystemProvider fileSystem = null!;

        [SetUp]
        public void SetUp()
        {
            this.root = TestDirectoryFactory.CreateTemporaryDirectory();
            this.game = Path.Combine(this.root, "game");
            this.staging = Path.Combine(this.root, "staging");
            this.outside = Path.Combine(this.root, "outside");
            Directory.CreateDirectory(this.game);
            Directory.CreateDirectory(this.staging);
            Directory.CreateDirectory(this.outside);
            this.fileSystem = new FileSystemProvider();
        }

        [TearDown]
        public void TearDown()
        {
            // Remove links first so the recursive delete never walks into link targets.
            if (!Directory.Exists(this.root))
                return;

            foreach (var entry in this.fileSystem.ScanWithoutFollowingLinks(this.root))
            {
                if (entry.Kind is FileEntryKind.DirectoryLink or FileEntryKind.FileSymlink)
                    this.fileSystem.DeleteEntry(entry);
            }

            if (Directory.Exists(this.root))
                Directory.Delete(this.root, recursive: true);
        }

        private static string Write(string path, string content)
        {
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

        private static void Junction(string link, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link)!);
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            })!;
            process.WaitForExit();

            if (process.ExitCode != 0 || !Directory.Exists(link))
                Assert.Ignore("Junctions could not be created here.");
        }

        private static void FileSymlink(string link, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link)!);

            try
            {
                File.CreateSymbolicLink(link, target);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Assert.Ignore("Symbolic links need Developer Mode or elevation on this machine.");
            }
        }

        [Test]
        public void ScanWithoutFollowingLinks_ClassifiesEntries_AndNeverEntersDirectoryLinks()
        {
            var stagingFile = Write(Path.Combine(this.staging, "mod", "plugin.esp"), "mod data");
            Write(Path.Combine(this.game, "game.exe"), "vanilla");
            HardLink(Path.Combine(this.game, "Data", "plugin.esp"), stagingFile);
            Junction(Path.Combine(this.game, "LinkedDir"), this.outside);
            Write(Path.Combine(this.outside, "inside-target.txt"), "outside");
            FileSymlink(Path.Combine(this.game, "linked.ini"), stagingFile);

            var entries = this.fileSystem.ScanWithoutFollowingLinks(this.game).ToDictionary(entry => entry.RelativePath, StringComparer.OrdinalIgnoreCase);

            Assert.Multiple(() =>
            {
                Assert.That(entries["game.exe"].Kind, Is.EqualTo(FileEntryKind.File));
                Assert.That(entries["Data/plugin.esp"].Kind, Is.EqualTo(FileEntryKind.HardLink));
                Assert.That(entries["Data/plugin.esp"].LinkCount, Is.EqualTo(2));
                Assert.That(entries["LinkedDir"].Kind, Is.EqualTo(FileEntryKind.DirectoryLink));
                Assert.That(entries["linked.ini"].Kind, Is.EqualTo(FileEntryKind.FileSymlink));
                Assert.That(entries.Keys, Has.None.StartsWith("LinkedDir/"), "files behind a directory link must not be listed");
            });
        }

        [Test]
        public async Task Purge_RemovesUnregisteredLinks_WithoutTouchingTheirTargets()
        {
            var stagingFile = Write(Path.Combine(this.staging, "mod", "plugin.esp"), "mod data");
            var outsideFile = Write(Path.Combine(this.outside, "keep.txt"), "outside");
            var symlinkTarget = Write(Path.Combine(this.staging, "mod", "settings.ini"), "ini");
            Write(Path.Combine(this.game, "game.exe"), "vanilla");

            var snapshotService = new SnapshotService(this.fileSystem, new FakeSafetyBackupService());
            var baseline = await snapshotService.CreateSnapshotAsync(Guid.NewGuid(), this.game);

            HardLink(Path.Combine(this.game, "Data", "plugin.esp"), stagingFile);
            Junction(Path.Combine(this.game, "LinkedDir"), this.outside);
            FileSymlink(Path.Combine(this.game, "settings.ini"), symlinkTarget);
            Write(Path.Combine(this.game, "generated.log"), "new file");

            var safety = new FakeSafetyBackupService();
            var result = await new SnapshotService(this.fileSystem, safety).PurgeUnregisteredFilesAsync(this.game, baseline);

            Assert.Multiple(() =>
            {
                Assert.That(result.FilesDeleted, Is.EqualTo(4));
                Assert.That(result.LinksRemoved, Is.EqualTo(3));
                Assert.That(Directory.EnumerateFileSystemEntries(this.game, "*", SearchOption.AllDirectories)
                    .Select(path => Path.GetRelativePath(this.game, path)), Is.EquivalentTo(["game.exe"]), "Data was created after the snapshot for the hardlink, so it is removed once empty");
                Assert.That(result.FoldersRemoved, Is.EqualTo(1));

                // Targets are untouched.
                Assert.That(File.ReadAllText(stagingFile), Is.EqualTo("mod data"));
                Assert.That(File.ReadAllText(outsideFile), Is.EqualTo("outside"));
                Assert.That(File.ReadAllText(symlinkTarget), Is.EqualTo("ini"));

                // Only the real file needed a safety copy; link data still exists elsewhere.
                Assert.That(safety.LastFiles.Select(file => file.EntryName), Is.EquivalentTo(["generated.log"]));
            });
        }

        [Test]
        public async Task Purge_CopiesHardlinkedFile_WhenEveryNameIsDeleted()
        {
            Write(Path.Combine(this.game, "game.exe"), "vanilla");
            var snapshotService = new SnapshotService(this.fileSystem, new FakeSafetyBackupService());
            var baseline = await snapshotService.CreateSnapshotAsync(Guid.NewGuid(), this.game);

            var first = Write(Path.Combine(this.game, "a.dat"), "only copy");
            HardLink(Path.Combine(this.game, "b.dat"), first);

            var safety = new FakeSafetyBackupService();
            await new SnapshotService(this.fileSystem, safety).PurgeUnregisteredFilesAsync(this.game, baseline);

            Assert.That(safety.LastFiles, Has.Count.EqualTo(1), "both names were deleted, so one copy must be kept");
        }

        [Test]
        public async Task GetChanges_ReportsLinkKinds_SoConfigBackupCanSkipThem()
        {
            Write(Path.Combine(this.game, "game.exe"), "vanilla");
            var snapshotService = new SnapshotService(this.fileSystem, new FakeSafetyBackupService());
            var baseline = await snapshotService.CreateSnapshotAsync(Guid.NewGuid(), this.game);

            HardLink(Path.Combine(this.game, "Data", "plugin.esp"), Write(Path.Combine(this.staging, "mod", "plugin.esp"), "mod"));
            Write(Path.Combine(this.game, "user.ini"), "config");

            var changes = await snapshotService.GetChangesAsync(this.game, baseline);

            Assert.Multiple(() =>
            {
                Assert.That(changes["Data/plugin.esp"].IsLink, Is.True);
                Assert.That(changes["user.ini"].IsLink, Is.False);
            });
        }

        [Test]
        public void ScanFollowingLinks_IncludesLinkTargets_AndSkipsLoops()
        {
            Write(Path.Combine(this.staging, "mod", "a.txt"), "A");
            Write(Path.Combine(this.outside, "b.txt"), "B");
            Junction(Path.Combine(this.staging, "linked"), this.outside);
            Junction(Path.Combine(this.staging, "mod", "loop"), this.staging);

            var scan = this.fileSystem.ScanFollowingLinks(this.staging);

            Assert.Multiple(() =>
            {
                Assert.That(scan.Files.Select(file => file.RelativePath), Is.EquivalentTo(["mod/a.txt", "linked/b.txt"]));
                Assert.That(scan.LinksFollowed, Is.EqualTo(1));
                Assert.That(scan.Warnings, Has.Some.Contains("already included"));
            });
        }

        [Test]
        public void ScanFollowingLinks_ReportsBrokenFileLinks()
        {
            var target = Write(Path.Combine(this.outside, "gone.txt"), "x");
            FileSymlink(Path.Combine(this.staging, "broken.txt"), target);
            File.Delete(target);

            var scan = this.fileSystem.ScanFollowingLinks(this.staging);

            Assert.Multiple(() =>
            {
                Assert.That(scan.Files, Is.Empty);
                Assert.That(scan.Warnings, Has.Some.Contains("broken"));
            });
        }

        [Test]
        public async Task Backup_ChangedGameFiles_ArchivesDeployedLinksWithRealContent_InOneArchive_ConfigsLeaveThemOut()
        {
            var stagingFile = Write(Path.Combine(this.staging, "mod", "plugin.esp"), "mod data");
            Write(Path.Combine(this.outside, "textures", "a.dds"), "texture");
            Write(Path.Combine(this.game, "game.exe"), "vanilla");

            var paths = new FakeStoragePathsProvider(Path.Combine(this.root, "app"));
            var snapshotService = new SnapshotService(this.fileSystem, new FakeSafetyBackupService());
            var profile = new BackupProfile { GameName = "Links", GameRootPath = this.game };
            await new JsonSnapshotStore().SaveAsync(paths.GetPaths().SnapshotsDirectory, await snapshotService.CreateSnapshotAsync(profile.Id, this.game));

            HardLink(Path.Combine(this.game, "Data", "plugin.esp"), stagingFile);
            Junction(Path.Combine(this.game, "Data", "Textures"), this.outside);
            Write(Path.Combine(this.game, "user.ini"), "config");

            var runner = new BackupJobRunner(
                new ArchiveService(),
                this.fileSystem,
                snapshotService,
                new JsonSnapshotStore(),
                new IgnorePatternMatcher(),
                new FakeJobStateService(),
                paths);
            var restore = new RestoreService(new FakeSafetyBackupService());
            var options = new BackupOptions(false, true, false, false, IncludeGameChanges: true);

            var batch = await runner.RunBackupAsync([profile], options, AppSettings.Default(Path.Combine(this.root, "drive")));

            async Task<(List<string> Entries, string? Plugin)> ReadAsync(BackupComponent component)
            {
                var folderName = BackupLocations.GetComponentFolderName(component);
                var result = batch.Results.Single(candidate => Path.GetFileName(Path.GetDirectoryName(candidate.BackupDirectory)) == folderName);
                var unit = (await restore.ReadManifestAsync(result.BackupDirectory))!.Units.Single();
                using var zip = ZipFile.OpenRead(Path.Combine(result.BackupDirectory, unit.ArchiveRootRelativePath, unit.ArchiveFile));
                string? plugin = null;

                if (zip.GetEntry("Data/plugin.esp") is { } entry)
                    plugin = new StreamReader(entry.Open()).ReadToEnd();

                return (zip.Entries.Select(entry => entry.FullName).ToList(), plugin);
            }

            var changes = await ReadAsync(BackupComponent.GameChanges);
            var configs = await ReadAsync(BackupComponent.GameConfigs);

            Assert.Multiple(() =>
            {
                Assert.That(changes.Entries, Is.EquivalentTo(["Data/plugin.esp", "Data/Textures/textures/a.dds", "user.ini"]));
                Assert.That(changes.Plugin, Is.EqualTo("mod data"), "the hardlink's real content is archived");
                Assert.That(configs.Entries, Is.EquivalentTo(["user.ini"]));
                Assert.That(batch.Results.SelectMany(result => result.Warnings).Where(warning => warning.StartsWith("Changed game files", StringComparison.Ordinal)), Is.Empty,
                    "nothing is skipped from changed game files");
            });
        }

        [Test]
        public async Task Backup_NewGameFiles_TakeNewFilesAndLinks_NeverRewrittenOrModifiedVanillaFiles()
        {
            var stagingFile = Write(Path.Combine(this.staging, "mod", "base.esm"), "modded base");
            Write(Path.Combine(this.outside, "textures", "a.dds"), "texture");
            Write(Path.Combine(this.game, "game.exe"), "vanilla");
            Write(Path.Combine(this.game, "patch.dll"), "patch");
            Write(Path.Combine(this.game, "Data", "base.esm"), "vanilla base");

            var paths = new FakeStoragePathsProvider(Path.Combine(this.root, "app"));
            var snapshotService = new SnapshotService(this.fileSystem, new FakeSafetyBackupService());
            var profile = new BackupProfile { GameName = "Additions", GameRootPath = this.game };
            await new JsonSnapshotStore().SaveAsync(paths.GetPaths().SnapshotsDirectory, await snapshotService.CreateSnapshotAsync(profile.Id, this.game));

            // A reinstall gives a vanilla file a new timestamp, a game patch changes another one, and Vortex deploys a mod
            // over a vanilla file plus a new folder.
            File.SetLastWriteTimeUtc(Path.Combine(this.game, "game.exe"), DateTime.UtcNow.AddDays(-30));
            Write(Path.Combine(this.game, "patch.dll"), "PATCH");
            File.Delete(Path.Combine(this.game, "Data", "base.esm"));
            HardLink(Path.Combine(this.game, "Data", "base.esm"), stagingFile);
            Junction(Path.Combine(this.game, "Data", "Textures"), this.outside);
            Write(Path.Combine(this.game, "user.ini"), "config");

            var runner = new BackupJobRunner(
                new ArchiveService(),
                this.fileSystem,
                snapshotService,
                new JsonSnapshotStore(),
                new IgnorePatternMatcher(),
                new FakeJobStateService(),
                paths);
            List<string> progressSteps = [];
            var batch = await runner.RunBackupAsync(
                [profile],
                new BackupOptions(false, false, false, false, IncludeGameAdditions: true),
                AppSettings.Default(Path.Combine(this.root, "drive")),
                new SynchronousProgress<BackupProgress>(value => progressSteps.Add(value.Phase)));

            var result = batch.Results.Single();
            var unit = (await new RestoreService(new FakeSafetyBackupService()).ReadManifestAsync(result.BackupDirectory))!.Units.Single();
            using var zip = ZipFile.OpenRead(Path.Combine(result.BackupDirectory, unit.ArchiveRootRelativePath, unit.ArchiveFile));

            Assert.Multiple(() =>
            {
                Assert.That(Path.GetFileName(Path.GetDirectoryName(result.BackupDirectory)), Is.EqualTo("additions"));
                Assert.That(unit.Component, Is.EqualTo(BackupComponent.GameAdditions));
                Assert.That(zip.Entries.Select(entry => entry.FullName), Is.EquivalentTo(["Data/base.esm", "Data/Textures/textures/a.dds", "user.ini"]));
                Assert.That(new StreamReader(zip.GetEntry("Data/base.esm")!.Open()).ReadToEnd(), Is.EqualTo("modded base"), "the link over a vanilla file is archived with the mod's content");
                Assert.That(progressSteps, Has.None.Contains("Checking vanilla files"), "no vanilla file is read");
            });
        }

        [Test]
        public async Task Backup_ChangedGameFiles_Cancelled_KeepsTheContentChecksAlreadyDone()
        {
            Write(Path.Combine(this.game, "a.bin"), "vanilla a");
            Write(Path.Combine(this.game, "b.bin"), "vanilla b");

            var paths = new FakeStoragePathsProvider(Path.Combine(this.root, "app"));
            var store = new JsonSnapshotStore();
            var snapshotService = new SnapshotService(this.fileSystem, new FakeSafetyBackupService());
            var profile = new BackupProfile { GameName = "Cancel", GameRootPath = this.game };
            await store.SaveAsync(paths.GetPaths().SnapshotsDirectory, await snapshotService.CreateSnapshotAsync(profile.Id, this.game));

            var newTime = DateTime.UtcNow.AddDays(-30);
            File.SetLastWriteTimeUtc(Path.Combine(this.game, "a.bin"), newTime);
            File.SetLastWriteTimeUtc(Path.Combine(this.game, "b.bin"), newTime);

            var runner = new BackupJobRunner(new ArchiveService(), this.fileSystem, snapshotService, store, new IgnorePatternMatcher(), new FakeJobStateService(), paths);
            using var cancellation = new CancellationTokenSource();

            // Cancel as soon as the first file has been checked.
            var progress = new SynchronousProgress<BackupProgress>(value =>
            {
                if (value.Phase.Contains("Checking vanilla files", StringComparison.Ordinal) && value.FilesProcessed >= 1)
                    cancellation.Cancel();
            });

            Assert.That(
                async () => await runner.RunBackupAsync([profile], new BackupOptions(false, false, false, false, IncludeGameChanges: true), AppSettings.Default(Path.Combine(this.root, "drive")), progress, cancellation.Token),
                Throws.InstanceOf<OperationCanceledException>());

            var stored = (await store.LoadAsync(paths.GetPaths().SnapshotsDirectory, profile.Id))!.Data.Files;

            Assert.That(stored.Values.Count(file => file.LastWriteTimeUtc == newTime), Is.EqualTo(1), "the file checked before the cancel keeps its new timestamp");
        }

        [Test]
        public async Task Backup_CustomPaths_ArchivesSymlinkTargetBytes_SingleFiles_AndRestoresThem()
        {
            var appRoot = Path.Combine(this.root, "app");
            var drive = Path.Combine(this.root, "drive");
            var custom = Path.Combine(this.root, "custom");
            var realIni = Write(Path.Combine(this.outside, "real.ini"), "real content");
            FileSymlink(Path.Combine(custom, "AddOns", "linked.ini"), realIni);
            Write(Path.Combine(custom, "AddOns", "addon.lua"), "lua");
            var singleFile = Write(Path.Combine(custom, "Prefs", "UserSettings.txt"), "settings v1");
            Write(Path.Combine(custom, "Prefs", "NotIncluded.txt"), "other file in the same folder");

            var paths = new FakeStoragePathsProvider(appRoot);
            var runner = new BackupJobRunner(
                new ArchiveService(),
                this.fileSystem,
                new SnapshotService(this.fileSystem, new FakeSafetyBackupService()),
                new JsonSnapshotStore(),
                new IgnorePatternMatcher(),
                new FakeJobStateService(),
                paths);
            var restore = new RestoreService(new SafetyBackupService(paths, new JsonSettingsStore()));
            var settings = AppSettings.Default(drive);
            var profile = new BackupProfile
            {
                GameName = "Links",
                CustomFolders = [Path.Combine(custom, "AddOns"), singleFile]
            };
            var options = new BackupOptions(false, false, false, true);

            var batch = await runner.RunBackupAsync([profile], options, settings);
            var directory = batch.Results.Single().BackupDirectory;
            var manifest = (await restore.ReadManifestAsync(directory))!;

            var fileUnit = manifest.Units.Single(unit => unit.CustomPath == singleFile);

            using (var zip = ZipFile.OpenRead(Path.Combine(directory, fileUnit.ArchiveRootRelativePath, fileUnit.ArchiveFile)))
                Assert.That(zip.Entries.Select(entry => entry.FullName), Is.EqualTo(["UserSettings.txt"]));

            var folderUnit = manifest.Units.Single(unit => unit.CustomPath == Path.Combine(custom, "AddOns"));

            using (var zip = ZipFile.OpenRead(Path.Combine(directory, folderUnit.ArchiveRootRelativePath, folderUnit.ArchiveFile)))
            using (var reader = new StreamReader(zip.GetEntry("linked.ini")!.Open()))
                Assert.That(reader.ReadToEnd(), Is.EqualTo("real content"), "the symlink's target bytes must be archived");

            // Restore puts the single file back in place and leaves its folder neighbours alone.
            File.WriteAllText(singleFile, "changed");
            var plan = restore.BuildPlan(manifest, [profile], [BackupComponent.CustomFolders]);
            await restore.RestoreAsync(directory, plan);

            Assert.Multiple(() =>
            {
                Assert.That(File.ReadAllText(singleFile), Is.EqualTo("settings v1"));
                Assert.That(File.ReadAllText(Path.Combine(custom, "Prefs", "NotIncluded.txt")), Is.EqualTo("other file in the same folder"));
                Assert.That(plan.Single(item => item.Unit.CustomPath == singleFile).DestinationPath, Is.EqualTo(Path.Combine(custom, "Prefs")));
            });
        }

        [Test]
        public async Task Backup_ProgressTotal_IncludesSymlinkTargetBytes()
        {
            var custom = Path.Combine(this.root, "custom");
            var realFile = Write(Path.Combine(this.outside, "real.bin"), "real content");
            FileSymlink(Path.Combine(custom, "linked.bin"), realFile);
            Write(Path.Combine(custom, "plain.bin"), "abc");

            var runner = new BackupJobRunner(
                new ArchiveService(),
                this.fileSystem,
                new SnapshotService(this.fileSystem, new FakeSafetyBackupService()),
                new JsonSnapshotStore(),
                new IgnorePatternMatcher(),
                new FakeJobStateService(),
                new FakeStoragePathsProvider(Path.Combine(this.root, "app")));
            var profile = new BackupProfile { GameName = "Links", CustomFolders = [custom] };
            List<BackupProgress> reports = [];

            await runner.RunBackupAsync(
                [profile],
                new BackupOptions(false, false, false, true),
                AppSettings.Default(Path.Combine(this.root, "drive")),
                new SynchronousProgress<BackupProgress>(reports.Add));

            var archiving = reports.Where(report => report.Phase.Contains("archiving", StringComparison.Ordinal)).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(archiving.Select(report => report.TotalBytes).Distinct(), Is.EqualTo([15L]), "the link counts as its target's size");
                Assert.That(archiving.Max(report => report.BytesProcessed), Is.LessThanOrEqualTo(15));
            });
        }

        [Test]
        public async Task Backup_SymlinkTargetChange_IsDetectedOnNextRun()
        {
            var appRoot = Path.Combine(this.root, "app");
            var custom = Path.Combine(this.root, "custom");
            var realIni = Write(Path.Combine(this.outside, "real.ini"), "v1");
            FileSymlink(Path.Combine(custom, "linked.ini"), realIni);

            var runner = new BackupJobRunner(
                new ArchiveService(),
                this.fileSystem,
                new SnapshotService(this.fileSystem, new FakeSafetyBackupService()),
                new JsonSnapshotStore(),
                new IgnorePatternMatcher(),
                new FakeJobStateService(),
                new FakeStoragePathsProvider(appRoot));
            var settings = AppSettings.Default(Path.Combine(this.root, "drive"));
            var profile = new BackupProfile { GameName = "Links", CustomFolders = [custom] };
            var options = new BackupOptions(false, false, false, true);

            await runner.RunBackupAsync([profile], options, settings);
            File.WriteAllText(realIni, "version 2 is longer");
            var second = await runner.RunBackupAsync([profile], options, settings);

            Assert.That(second.FilesArchived, Is.EqualTo(1), "editing the link target must re-archive the unit");
        }

        [Test]
        public void DeleteEntry_DirectoryLink_RemovesOnlyTheLink()
        {
            var keep = Write(Path.Combine(this.outside, "deep", "keep.txt"), "keep");
            var link = Path.Combine(this.game, "LinkedDir");
            Junction(link, this.outside);

            var entry = this.fileSystem.ScanWithoutFollowingLinks(this.game).Single();
            this.fileSystem.DeleteEntry(entry);

            Assert.Multiple(() =>
            {
                Assert.That(Directory.Exists(link), Is.False);
                Assert.That(File.ReadAllText(keep), Is.EqualTo("keep"));
            });
        }
    }
}