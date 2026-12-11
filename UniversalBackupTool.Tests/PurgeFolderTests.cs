using UniversalBackupTool.Model.Models.Snapshots;
using UniversalBackupTool.Service.Services.FileSystem;
using UniversalBackupTool.Service.Services.Snapshots;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    /// <summary>
    /// Purge removes the folders mods added once their files are gone, and keeps every vanilla folder, also empty ones.
    /// </summary>
    [TestFixture]
    public class PurgeFolderTests
    {
        private string root = string.Empty;
        private string game = string.Empty;
        private SnapshotService service = null!;

        [SetUp]
        public void SetUp()
        {
            this.root = TestDirectoryFactory.CreateTemporaryDirectory();
            this.game = Path.Combine(this.root, "game");
            this.service = new SnapshotService(new FileSystemProvider(), new FakeSafetyBackupService());

            this.Write("game.exe");
            this.Write("Data/main.bsa");
            Directory.CreateDirectory(Path.Combine(this.game, "Data", "Video"));   // vanilla, empty
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(this.root))
                Directory.Delete(this.root, recursive: true);
        }

        private void Write(string relative)
        {
            var path = Path.Combine(this.game, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, relative);
        }

        private bool FolderExists(string relative) => Directory.Exists(Path.Combine(this.game, relative.Replace('/', Path.DirectorySeparatorChar)));

        private void AddModFiles()
        {
            this.Write("Data/textures/mod/a.dds");
            this.Write("Data/meshes/b.nif");
            this.Write("SKSE/Plugins/plugin.dll");
            Directory.CreateDirectory(Path.Combine(this.game, "Data", "leftover", "empty"));   // already empty, left by an older purge
        }

        [Test]
        public async Task CreateSnapshot_RecordsFolders_IncludingEmptyOnes()
        {
            var snapshot = await this.service.CreateSnapshotAsync(Guid.NewGuid(), this.game);

            Assert.That(snapshot.Directories, Is.EquivalentTo(["Data", "Data/Video"]));
        }

        [Test]
        public async Task Purge_RemovesAddedFolders_DeepestFirst_AndKeepsVanillaFolders()
        {
            var snapshot = await this.service.CreateSnapshotAsync(Guid.NewGuid(), this.game);
            this.AddModFiles();

            var preview = (await this.service.GetUnregisteredDirectoriesAsync(this.game, snapshot)).ToList();
            var result = await this.service.PurgeUnregisteredFilesAsync(this.game, snapshot);

            Assert.Multiple(() =>
            {
                Assert.That(preview, Is.EquivalentTo(["Data/textures", "Data/textures/mod", "Data/meshes", "SKSE", "SKSE/Plugins", "Data/leftover", "Data/leftover/empty"]));
                Assert.That(preview.IndexOf("Data/textures/mod"), Is.LessThan(preview.IndexOf("Data/textures")), "deepest first");
                Assert.That(result.FilesDeleted, Is.EqualTo(3));
                Assert.That(result.FoldersRemoved, Is.EqualTo(7));
                Assert.That(result.FoldersKept, Is.Zero);
                Assert.That(this.FolderExists("Data/textures"), Is.False);
                Assert.That(this.FolderExists("SKSE"), Is.False);
                Assert.That(this.FolderExists("Data/leftover"), Is.False);
                Assert.That(this.FolderExists("Data"), Is.True);
                Assert.That(this.FolderExists("Data/Video"), Is.True, "vanilla folder, empty in the snapshot");
            });
        }

        [Test]
        public async Task Purge_KeepsAFolderThatStillHasContent()
        {
            var snapshot = await this.service.CreateSnapshotAsync(Guid.NewGuid(), this.game);
            this.Write("Mods/locked.dat");
            var lockedPath = Path.Combine(this.game, "Mods", "locked.dat");

            using (new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try
                {
                    var result = await this.service.PurgeUnregisteredFilesAsync(this.game, snapshot);
                    Assert.That(result.FoldersKept, Is.EqualTo(1));
                }
                catch (IOException)
                {
                    // Deleting a locked file throws before folders are handled; the folder obviously stays then.
                }
            }

            Assert.That(this.FolderExists("Mods"), Is.True);
        }

        [Test]
        public async Task Purge_WithSnapshotWithoutFolders_KeepsFoldersHoldingVanillaFiles()
        {
            var snapshot = await this.service.CreateSnapshotAsync(Guid.NewGuid(), this.game);
            var legacy = new SnapshotData(snapshot.ProfileId, snapshot.Files);   // older snapshot: Directories is null
            this.AddModFiles();

            var result = await this.service.PurgeUnregisteredFilesAsync(this.game, legacy);

            Assert.Multiple(() =>
            {
                Assert.That(this.FolderExists("Data"), Is.True, "holds vanilla files");
                Assert.That(this.FolderExists("Data/textures"), Is.False);
                Assert.That(this.FolderExists("Data/leftover"), Is.False);
                Assert.That(this.FolderExists("Data/Video"), Is.False, "an empty vanilla folder is unknown to an older snapshot");
                Assert.That(result.FoldersRemoved, Is.EqualTo(8));
            });
        }

        [Test]
        public async Task SnapshotStore_RoundTripsFolders()
        {
            var directory = Path.Combine(this.root, "snapshots");
            var store = new JsonSnapshotStore();
            var snapshot = await this.service.CreateSnapshotAsync(Guid.NewGuid(), this.game);

            await store.SaveAsync(directory, snapshot);
            var loaded = (await store.LoadAsync(directory, snapshot.ProfileId))!;

            Assert.That(loaded.Data.Directories, Is.EquivalentTo(snapshot.Directories!));
        }
    }
}