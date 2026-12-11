using UniversalBackupTool.Model.Models.Snapshots;
using UniversalBackupTool.Service.Services.Snapshots;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class SnapshotServiceTests
    {
        [Test]
        public async Task CreateSnapshotAsync_CollectsFilesFromRootDirectory()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var fileA = Path.Combine(rootPath, "file-a.txt");
            var subDirectory = Path.Combine(rootPath, "nested");

            Directory.CreateDirectory(subDirectory);

            var fileB = Path.Combine(subDirectory, "file-b.txt");

            await File.WriteAllTextAsync(fileA, "alpha");
            await File.WriteAllTextAsync(fileB, "beta");

            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), new FakeSafetyBackupService());
            var snapshot = await snapshotService.CreateSnapshotAsync(Guid.NewGuid(), rootPath);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(snapshot.Files.Count, Is.EqualTo(2));
                Assert.That(snapshot.Files.ContainsKey("file-a.txt"), Is.True);
                Assert.That(snapshot.Files.ContainsKey("nested/file-b.txt"), Is.True);
            }
        }

        [Test]
        public async Task CreateSnapshotAsync_WithEmptyDirectory_ReturnsEmptySnapshot()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var profileId = Guid.NewGuid();

            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), new FakeSafetyBackupService());
            var snapshot = await snapshotService.CreateSnapshotAsync(profileId, rootPath);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(snapshot.ProfileId, Is.EqualTo(profileId));
                Assert.That(snapshot.Files.Count, Is.EqualTo(0));
            }
        }

        [Test]
        public async Task CreateSnapshotAsync_WithNonexistentPath_ReturnsEmptySnapshot()
        {
            var rootPath = Path.Combine(Path.GetTempPath(), "nonexistent-" + Guid.NewGuid().ToString("N"));
            var profileId = Guid.NewGuid();

            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), new FakeSafetyBackupService());
            var snapshot = await snapshotService.CreateSnapshotAsync(profileId, rootPath);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(snapshot.ProfileId, Is.EqualTo(profileId));
                Assert.That(snapshot.Files.Count, Is.EqualTo(0));
            }
        }

        [Test]
        public async Task CreateSnapshotAsync_CapturesFileMetadata()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var filePath = Path.Combine(rootPath, "test.txt");

            await File.WriteAllTextAsync(filePath, "content");

            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), new FakeSafetyBackupService());
            var snapshot = await snapshotService.CreateSnapshotAsync(Guid.NewGuid(), rootPath);

            Assert.That(snapshot.Files.ContainsKey("test.txt"), Is.True);

            var metadata = snapshot.Files["test.txt"];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(metadata.RelativePath, Is.EqualTo("test.txt"));
                Assert.That(metadata.SizeBytes, Is.GreaterThan(0));
                Assert.That(metadata.LastWriteTimeUtc, Is.GreaterThan(DateTime.MinValue));
                Assert.That(metadata.IsSymlink, Is.False);
            }
        }

        [Test]
        public async Task GetChangesAsync_DetectsAddedModifiedAndRemovedFiles()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var original = Path.Combine(rootPath, "keep.txt");
            var modified = Path.Combine(rootPath, "modified.txt");
            var deletedPath = Path.Combine(rootPath, "deleted.txt");

            await File.WriteAllTextAsync(original, "keep");

            var keepTimestamp = File.GetLastWriteTimeUtc(original);

            await File.WriteAllTextAsync(modified, "before");
            await File.WriteAllTextAsync(deletedPath, "remove");

            var baseline = new SnapshotData(
                Guid.NewGuid(),
                new Dictionary<string, FileMetadata>(StringComparer.OrdinalIgnoreCase)
                {
                    ["keep.txt"] = new("keep.txt", 4, keepTimestamp, false),
                    ["modified.txt"] = new("modified.txt", 6, DateTime.Now.AddMinutes(-10), false),
                    ["deleted.txt"] = new("deleted.txt", 6, DateTime.Now.AddMinutes(-20), false)
                });

            await File.WriteAllTextAsync(modified, "after-changed");
            File.Delete(deletedPath);

            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), new FakeSafetyBackupService());
            var changes = await snapshotService.GetChangesAsync(rootPath, baseline);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(changes.ContainsKey("modified.txt"), Is.True);
                Assert.That(changes.ContainsKey("deleted.txt"), Is.True);
                Assert.That(changes.ContainsKey("keep.txt"), Is.False);
            }
        }

        [Test]
        public async Task GetChangesAsync_WithNoChanges_ReturnsEmpty()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var filePath = Path.Combine(rootPath, "file.txt");

            await File.WriteAllTextAsync(filePath, "content");

            var fileInfo = new FileInfo(filePath);
            var baseline = new SnapshotData(
                Guid.NewGuid(),
                new Dictionary<string, FileMetadata>(StringComparer.OrdinalIgnoreCase)
                {
                    ["file.txt"] = new("file.txt", fileInfo.Length, fileInfo.LastWriteTimeUtc, false)
                });

            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), new FakeSafetyBackupService());
            var changes = await snapshotService.GetChangesAsync(rootPath, baseline);

            Assert.That(changes.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task GetChangesAsync_DetectsNewlyAddedFiles()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var newFile = Path.Combine(rootPath, "new.txt");

            await File.WriteAllTextAsync(newFile, "new content");

            var baseline = new SnapshotData(Guid.NewGuid(), [with(StringComparer.OrdinalIgnoreCase)]);

            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), new FakeSafetyBackupService());
            var changes = await snapshotService.GetChangesAsync(rootPath, baseline);

            Assert.That(changes.ContainsKey("new.txt"), Is.True);
        }

        [Test]
        public async Task PurgeUnregisteredFilesAsync_DeletesUnexpectedFilesAndCreatesSafetyBackup()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var keepFile = Path.Combine(rootPath, "keep.txt");
            var removeFile = Path.Combine(rootPath, "remove.txt");

            await File.WriteAllTextAsync(keepFile, "keep");
            await File.WriteAllTextAsync(removeFile, "remove");

            var baseline = new SnapshotData(
                Guid.NewGuid(),
                new Dictionary<string, FileMetadata>(StringComparer.OrdinalIgnoreCase)
                {
                    ["keep.txt"] = new("keep.txt", 4, DateTime.UtcNow, false)
                });

            var fakeSafetyBackup = new FakeSafetyBackupService();
            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), fakeSafetyBackup);

            var result = await snapshotService.PurgeUnregisteredFilesAsync(rootPath, baseline);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(fakeSafetyBackup.CallCount, Is.EqualTo(1));
                Assert.That(fakeSafetyBackup.LastCategory, Is.EqualTo("Purge"));
                Assert.That(fakeSafetyBackup.LastFiles.Select(file => file.EntryName), Is.EqualTo(["remove.txt"]));
                Assert.That(result.FilesDeleted, Is.EqualTo(1));
                Assert.That(File.Exists(removeFile), Is.False);
                Assert.That(File.Exists(keepFile), Is.True);
            }
        }

        [Test]
        public async Task PurgeUnregisteredFilesAsync_WithEmptyBaseline_DeletesAllFiles()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var file1 = Path.Combine(rootPath, "file1.txt");
            var file2 = Path.Combine(rootPath, "file2.txt");

            await File.WriteAllTextAsync(file1, "content1");
            await File.WriteAllTextAsync(file2, "content2");

            var baseline = new SnapshotData(Guid.NewGuid(), [with(StringComparer.OrdinalIgnoreCase)]);

            var fakeSafetyBackup = new FakeSafetyBackupService();
            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), fakeSafetyBackup);

            await snapshotService.PurgeUnregisteredFilesAsync(rootPath, baseline);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(fakeSafetyBackup.CallCount, Is.EqualTo(1));
                Assert.That(File.Exists(file1), Is.False);
                Assert.That(File.Exists(file2), Is.False);
            }
        }

        [Test]
        public async Task PurgeUnregisteredFilesAsync_WithNonexistentPath_DoesNotThrow()
        {
            var rootPath = Path.Combine(Path.GetTempPath(), "nonexistent-" + Guid.NewGuid().ToString("N"));
            var baseline = new SnapshotData(Guid.NewGuid(), [with(StringComparer.OrdinalIgnoreCase)]);

            var fakeSafetyBackup = new FakeSafetyBackupService();
            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), fakeSafetyBackup);

            await Assert.DoesNotThrowAsync(async () => await snapshotService.PurgeUnregisteredFilesAsync(rootPath, baseline));
            Assert.That(fakeSafetyBackup.CallCount, Is.EqualTo(0));
        }
    }
}