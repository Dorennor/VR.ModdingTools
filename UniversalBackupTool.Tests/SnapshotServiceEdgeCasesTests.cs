using UniversalBackupTool.Model.Models.Snapshots;
using UniversalBackupTool.Service.Services.Snapshots;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class SnapshotServiceEdgeCasesTests
    {
        [Test]
        public async Task CreateSnapshotAsync_WithDeeplyNestedDirectories_CapturesAllFiles()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var deepPath = Path.Combine(rootPath, "a", "b", "c", "d", "e");
            Directory.CreateDirectory(deepPath);
            var filePath = Path.Combine(deepPath, "deep.txt");
            await File.WriteAllTextAsync(filePath, "deeply nested");

            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), new FakeSafetyBackupService());

            var snapshot = await snapshotService.CreateSnapshotAsync(Guid.NewGuid(), rootPath);

            Assert.That(snapshot.Files.ContainsKey("a/b/c/d/e/deep.txt"), Is.True);
        }

        [Test]
        public async Task CreateSnapshotAsync_WithLargeFileCount_CapturesAll()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var fileCount = 50;

            for (int i = 0; i < fileCount; i++)
            {
                var filePath = Path.Combine(rootPath, $"file-{i:D3}.txt");
                await File.WriteAllTextAsync(filePath, $"content {i}");
            }

            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), new FakeSafetyBackupService());

            var snapshot = await snapshotService.CreateSnapshotAsync(Guid.NewGuid(), rootPath);

            Assert.That(snapshot.Files.Count, Is.EqualTo(fileCount));
        }

        [Test]
        public async Task GetChangesAsync_WithFileSizeChange_DetectsModification()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var filePath = Path.Combine(rootPath, "file.txt");
            await File.WriteAllTextAsync(filePath, "original");

            var fileInfo = new FileInfo(filePath);
            var baseline = new SnapshotData(
                Guid.NewGuid(),
                new Dictionary<string, FileMetadata>(StringComparer.OrdinalIgnoreCase)
                {
                    ["file.txt"] = new("file.txt", 100, fileInfo.LastWriteTimeUtc, false)
                });

            await File.WriteAllTextAsync(filePath, "x");

            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), new FakeSafetyBackupService());
            var changes = await snapshotService.GetChangesAsync(rootPath, baseline);

            Assert.That(changes.ContainsKey("file.txt"), Is.True);
        }

        [Test]
        public async Task PurgeUnregisteredFilesAsync_SkipsRegisteredFilesInNestedDirs()
        {
            var rootPath = TestDirectoryFactory.CreateTemporaryDirectory();
            var nestedDir = Path.Combine(rootPath, "nested");
            Directory.CreateDirectory(nestedDir);
            var keepFile = Path.Combine(nestedDir, "keep.txt");
            var removeFile = Path.Combine(rootPath, "remove.txt");

            await File.WriteAllTextAsync(keepFile, "keep");
            await File.WriteAllTextAsync(removeFile, "remove");

            var baseline = new SnapshotData(
                Guid.NewGuid(),
                new Dictionary<string, FileMetadata>(StringComparer.OrdinalIgnoreCase)
                {
                    ["nested/keep.txt"] = new("nested/keep.txt", 4, File.GetLastWriteTimeUtc(keepFile), false)
                });

            var fakeSafetyBackup = new FakeSafetyBackupService();
            var snapshotService = new SnapshotService(new FakeFileSystemProvider(), fakeSafetyBackup);

            await snapshotService.PurgeUnregisteredFilesAsync(rootPath, baseline);

            Assert.That(File.Exists(keepFile), Is.True);
            Assert.That(File.Exists(removeFile), Is.False);
        }
    }
}