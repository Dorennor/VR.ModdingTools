using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Service.Services.Backups;
using UniversalBackupTool.Service.Services.Settings;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class SafetyBackupServiceEdgeCasesTests
    {
        [Test]
        public async Task CreateSafetyBackupAsync_WithSpecialCharacterFilenames_CreatesArchive()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var sourceDir = Path.Combine(baseDirectory, "source");
            Directory.CreateDirectory(sourceDir);
            var specialFile = Path.Combine(sourceDir, "file-with-special_chars.txt");
            await File.WriteAllTextAsync(specialFile, "content");

            var storageProvider = new FakeStoragePathsProvider(Path.Combine(baseDirectory, "safety"));
            var service = new SafetyBackupService(storageProvider, new JsonSettingsStore());

            var archivePath = await service.CreateSafetyBackupAsync(sourceDir, "special-test");

            Assert.That(File.Exists(archivePath), Is.True);
        }

        [Test]
        public async Task CreateSafetyBackupAsync_GeneratesUniquePaths()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var sourceDir = Path.Combine(baseDirectory, "source");
            Directory.CreateDirectory(sourceDir);
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "file.txt"), "content");

            var storageProvider = new FakeStoragePathsProvider(baseDirectory);
            var service = new SafetyBackupService(storageProvider, new JsonSettingsStore());

            var path1 = await service.CreateSafetyBackupAsync(sourceDir, "backup");
            await Task.Delay(1100);
            var path2 = await service.CreateSafetyBackupAsync(sourceDir, "backup");

            Assert.That(path1, Is.Not.EqualTo(path2));
        }

        [Test]
        public async Task CleanupExpiredAsync_PreservesRecentBackups()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var storageProvider = new FakeStoragePathsProvider(baseDirectory);
            var safetyDir = storageProvider.GetPaths().SafetyBackupsDirectory;

            var recentFile = Path.Combine(safetyDir, "recent_backup.zip");
            await File.WriteAllTextAsync(recentFile, "recent");
            File.SetLastWriteTimeUtc(recentFile, DateTime.Now.AddDays(-1));

            var settings = AppSettings.Default(baseDirectory) with { SafetyBackupPath = safetyDir };
            var service = new SafetyBackupService(storageProvider, new JsonSettingsStore());

            await service.CleanupExpiredAsync(settings);

            Assert.That(File.Exists(recentFile), Is.True);
        }
    }
}