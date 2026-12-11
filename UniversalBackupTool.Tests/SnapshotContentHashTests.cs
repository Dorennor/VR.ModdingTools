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
    /// The baseline snapshot stores SHA-256 hashes, so a vanilla file rewritten with the same content (reinstall, file
    /// verification) is not a "changed game file"; its new timestamp is then saved into the snapshot.
    /// </summary>
    [TestFixture]
    public class SnapshotContentHashTests
    {
        private string root = string.Empty;
        private string game = string.Empty;
        private FakeStoragePathsProvider paths = null!;
        private SnapshotService service = null!;
        private JsonSnapshotStore store = null!;

        [SetUp]
        public void SetUp()
        {
            this.root = TestDirectoryFactory.CreateTemporaryDirectory();
            this.game = Path.Combine(this.root, "game");
            this.paths = new FakeStoragePathsProvider(Path.Combine(this.root, "app"));
            this.service = new SnapshotService(new FileSystemProvider(), new FakeSafetyBackupService());
            this.store = new JsonSnapshotStore();

            this.Write("game.exe", "vanilla exe");
            this.Write("Data/main.bsa", "vanilla archive");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(this.root))
                Directory.Delete(this.root, recursive: true);
        }

        private string Write(string relative, string content)
        {
            var path = Path.Combine(this.game, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);

            return path;
        }

        /// <summary>
        /// Same bytes, new timestamp: what a reinstall of the same game version leaves behind.
        /// </summary>
        private void Rewrite(string relative, string content)
        {
            var path = this.Write(relative, content);
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddHours(1));
        }

        [Test]
        public async Task CreateSnapshot_HashesRegularFiles()
        {
            var snapshot = await this.service.CreateSnapshotAsync(Guid.NewGuid(), this.game);

            Assert.Multiple(() =>
            {
                Assert.That(snapshot.Files["game.exe"].Sha256, Has.Length.EqualTo(64));
                Assert.That(snapshot.Files["Data/main.bsa"].Sha256, Is.Not.EqualTo(snapshot.Files["game.exe"].Sha256));
            });
        }

        [Test]
        public async Task Compare_WithContentCheck_IgnoresRewrittenIdenticalFiles_AndReportsRealChanges()
        {
            var baseline = await this.service.CreateSnapshotAsync(Guid.NewGuid(), this.game);
            this.Rewrite("game.exe", "vanilla exe");
            this.Rewrite("Data/main.bsa", "patched archive"); // same size, different content
            this.Write("user.ini", "new");

            var comparison = await this.service.CompareAsync(this.game, baseline, verifyContent: true);

            Assert.Multiple(() =>
            {
                Assert.That(comparison.Changes.Keys, Is.EquivalentTo(["Data/main.bsa", "user.ini"]));
                Assert.That(comparison.Reanchored.Select(file => file.RelativePath), Is.EqualTo(["game.exe"]));
                Assert.That(comparison.Reanchored[0].LastWriteTimeUtc, Is.EqualTo(File.GetLastWriteTimeUtc(Path.Combine(this.game, "game.exe"))));
                Assert.That(comparison.Reanchored[0].Sha256, Is.EqualTo(baseline.Files["game.exe"].Sha256));
                Assert.That(comparison.UnverifiedFiles, Is.Zero);
            });
        }

        [Test]
        public async Task Compare_WithoutContentCheck_JudgesByMetadataOnly()
        {
            var baseline = await this.service.CreateSnapshotAsync(Guid.NewGuid(), this.game);
            this.Rewrite("game.exe", "vanilla exe");

            var changes = await this.service.GetChangesAsync(this.game, baseline);

            Assert.That(changes.Keys, Is.EquivalentTo(["game.exe"]));
        }

        [Test]
        public async Task Compare_SnapshotWithoutHashes_ReportsFilesAsModifiedAndUnverified()
        {
            var hashed = await this.service.CreateSnapshotAsync(Guid.NewGuid(), this.game);
            var legacy = hashed with
            {
                Files = hashed.Files.ToDictionary(pair => pair.Key, pair => pair.Value with { Sha256 = null }, StringComparer.OrdinalIgnoreCase)
            };
            this.Rewrite("game.exe", "vanilla exe");

            var comparison = await this.service.CompareAsync(this.game, legacy, verifyContent: true);

            Assert.Multiple(() =>
            {
                Assert.That(comparison.Changes.Keys, Is.EquivalentTo(["game.exe"]));
                Assert.That(comparison.UnverifiedFiles, Is.EqualTo(1));
                Assert.That(comparison.Reanchored, Is.Empty);
            });
        }

        [Test]
        public async Task UpdateEntries_ChangesKnownEntries_KeepsCreationTime_AndAddsNothing()
        {
            var directory = this.paths.GetPaths().SnapshotsDirectory;
            var snapshot = await this.service.CreateSnapshotAsync(Guid.NewGuid(), this.game);
            await this.store.SaveAsync(directory, snapshot);
            var snapshotFile = Path.Combine(directory, snapshot.ProfileId.ToString("D") + ".json");
            var createdAt = new DateTime(2025, 5, 6, 7, 8, 9, DateTimeKind.Local);
            File.SetLastWriteTime(snapshotFile, createdAt);

            var newTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            await this.store.UpdateEntriesAsync(directory, snapshot.ProfileId,
            [
                snapshot.Files["game.exe"] with { LastWriteTimeUtc = newTime },
                new FileMetadata("not-in-snapshot.txt", 1, newTime, false)
            ]);

            var loaded = (await this.store.LoadAsync(directory, snapshot.ProfileId))!;

            Assert.Multiple(() =>
            {
                Assert.That(loaded.Data.Files["game.exe"].LastWriteTimeUtc, Is.EqualTo(newTime));
                Assert.That(loaded.Data.Files["game.exe"].Sha256, Is.EqualTo(snapshot.Files["game.exe"].Sha256));
                Assert.That(loaded.Data.Files.ContainsKey("not-in-snapshot.txt"), Is.False);
                Assert.That(loaded.CreatedAt, Is.EqualTo(createdAt));
            });
        }

        [Test]
        public async Task Backup_ChangedGameFiles_AfterSameVersionReinstall_SkipsIdenticalFiles_AndUpdatesTheSnapshot()
        {
            var profile = new BackupProfile { GameName = "Witcher", GameRootPath = this.game };
            var directory = this.paths.GetPaths().SnapshotsDirectory;
            await this.store.SaveAsync(directory, await this.service.CreateSnapshotAsync(profile.Id, this.game));

            this.Rewrite("game.exe", "vanilla exe");
            this.Write("user.ini", "config");

            var runner = new BackupJobRunner(
                new ArchiveService(),
                new FileSystemProvider(),
                this.service,
                this.store,
                new IgnorePatternMatcher(),
                new FakeJobStateService(),
                this.paths);
            var settings = AppSettings.Default(Path.Combine(this.root, "drive"));
            var options = new BackupOptions(false, false, false, false, IncludeGameChanges: true);

            var first = await runner.RunBackupAsync([profile], options, settings);
            var stored = (await this.store.LoadAsync(directory, profile.Id))!;
            var second = await runner.RunBackupAsync([profile], options, settings);

            Assert.Multiple(() =>
            {
                Assert.That(first.FilesArchived, Is.EqualTo(1), "only user.ini; game.exe has the vanilla content");
                Assert.That(first.Results.Single().Warnings, Has.Some.Contains("same content as in the snapshot"));
                Assert.That(stored.Data.Files["game.exe"].LastWriteTimeUtc, Is.EqualTo(File.GetLastWriteTimeUtc(Path.Combine(this.game, "game.exe"))));
                Assert.That(second.Results.Single().Warnings, Has.None.Contains("same content as in the snapshot"), "the new timestamp was saved, so nothing is hashed again");
            });
        }
    }
}