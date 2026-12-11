using System.IO.Compression;

using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Service.Services.Backups;
using UniversalBackupTool.Service.Services.Settings;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class SafetyBackupServiceTests
    {
        [Test]
        public async Task CreateSafetyBackupAsync_CreatesZipArchiveForDirectory()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var musicRoot = Path.Combine(baseDirectory, "music");

            Directory.CreateDirectory(musicRoot);

            var fileA = Path.Combine(musicRoot, "track1.txt");
            var fileB = Path.Combine(musicRoot, "nested", "track2.txt");

            Directory.CreateDirectory(Path.GetDirectoryName(fileB)!);

            await File.WriteAllTextAsync(fileA, "first");
            await File.WriteAllTextAsync(fileB, "second");

            var storageProvider = new FakeStoragePathsProvider(Path.Combine(baseDirectory, "safety-root"));
            var service = new SafetyBackupService(storageProvider, new JsonSettingsStore());

            var archivePath = await service.CreateSafetyBackupAsync(musicRoot, "pre-purge");

            Assert.That(File.Exists(archivePath), Is.True);

            using var zip = ZipFile.OpenRead(archivePath);

            Assert.That(zip.Entries.Select(e => e.FullName), Does.Contain("track1.txt"));
            Assert.That(zip.Entries.Select(e => e.FullName), Does.Contain("nested/track2.txt"));
        }

        [Test]
        public async Task CreateSafetyBackupAsync_WithEmptyDirectory_CreatesEmptyArchive()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var emptyRoot = Path.Combine(baseDirectory, "empty");
            Directory.CreateDirectory(emptyRoot);

            var storageProvider = new FakeStoragePathsProvider(Path.Combine(baseDirectory, "safety-root"));
            var service = new SafetyBackupService(storageProvider, new JsonSettingsStore());

            var archivePath = await service.CreateSafetyBackupAsync(emptyRoot, "empty-backup");

            Assert.That(File.Exists(archivePath), Is.True);

            using var zip = ZipFile.OpenRead(archivePath);

            Assert.That(zip.Entries.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task CreateSafetyBackupAsync_UsesConfiguredSafetyBackupPath()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var source = Path.Combine(baseDirectory, "source");
            Directory.CreateDirectory(source);
            await File.WriteAllTextAsync(Path.Combine(source, "file.txt"), "x");

            var storageProvider = new FakeStoragePathsProvider(Path.Combine(baseDirectory, "app"));
            var settingsStore = new JsonSettingsStore();
            var customSafetyPath = Path.Combine(baseDirectory, "custom-safety");
            var settingsPath = storageProvider.GetPaths().SettingsFilePath;
            var settings = AppSettings.Default(Path.Combine(baseDirectory, "backups")) with { SafetyBackupPath = customSafetyPath };
            await settingsStore.SaveAsync(settingsPath, settings);

            var service = new SafetyBackupService(storageProvider, settingsStore);
            var archivePath = await service.CreateSafetyBackupAsync(source, "configured");

            Assert.Multiple(() =>
            {
                Assert.That(File.Exists(archivePath), Is.True);
                Assert.That(archivePath.StartsWith(customSafetyPath, StringComparison.OrdinalIgnoreCase), Is.True);
                Assert.That(archivePath.Contains($"{Path.DirectorySeparatorChar}General{Path.DirectorySeparatorChar}"), Is.True);
            });
        }

        [Test]
        public async Task CreateSafetyBackupAsync_WhenSafetyPathEqualsBackupRoot_UsesSafetyBackupsSubfolder()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var source = Path.Combine(baseDirectory, "source");
            Directory.CreateDirectory(source);
            await File.WriteAllTextAsync(Path.Combine(source, "file.txt"), "x");

            var backupRoot = Path.Combine(baseDirectory, "Google Drive");
            var storageProvider = new FakeStoragePathsProvider(Path.Combine(baseDirectory, "app"));
            var settingsStore = new JsonSettingsStore();
            var settingsPath = storageProvider.GetPaths().SettingsFilePath;
            var settings = AppSettings.Default(backupRoot) with { SafetyBackupPath = backupRoot };
            await settingsStore.SaveAsync(settingsPath, settings);

            var service = new SafetyBackupService(storageProvider, settingsStore);
            var archivePath = await service.CreateSafetyBackupAsync(source, "configured");

            var expectedRoot = Path.Combine(backupRoot, "SafetyBackups");

            Assert.Multiple(() =>
            {
                Assert.That(File.Exists(archivePath), Is.True);
                Assert.That(archivePath.StartsWith(expectedRoot, StringComparison.OrdinalIgnoreCase), Is.True);
                Assert.That(archivePath.Contains($"{Path.DirectorySeparatorChar}General{Path.DirectorySeparatorChar}"), Is.True);
            });
        }

        [Test]
        public async Task CreateSafetyBackupAsync_WithNonexistentPath_ReturnsPathWithoutError()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var nonexistent = Path.Combine(baseDirectory, "nonexistent");

            var storageProvider = new FakeStoragePathsProvider(Path.Combine(baseDirectory, "safety-root"));
            var service = new SafetyBackupService(storageProvider, new JsonSettingsStore());

            var archivePath = await service.CreateSafetyBackupAsync(nonexistent, "no-source");

            Assert.That(archivePath, Is.Not.Null);
        }

        [Test]
        public async Task CleanupExpiredAsync_RemovesOldBackups()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var storageProvider = new FakeStoragePathsProvider(baseDirectory);
            var safetyDir = storageProvider.GetPaths().SafetyBackupsDirectory;

            var oldFile = Path.Combine(safetyDir, "old_backup.zip");
            var newFile = Path.Combine(safetyDir, "new_backup.zip");

            await File.WriteAllTextAsync(oldFile, "old");
            await File.WriteAllTextAsync(newFile, "new");

            File.SetLastWriteTimeUtc(oldFile, DateTime.Now.AddDays(-20));
            File.SetLastWriteTimeUtc(newFile, DateTime.Now.AddDays(-5));

            var settings = AppSettings.Default(baseDirectory) with { SafetyBackupPath = safetyDir };
            var service = new SafetyBackupService(storageProvider, new JsonSettingsStore());

            await service.CleanupExpiredAsync(settings);

            Assert.That(File.Exists(oldFile), Is.False);
            Assert.That(File.Exists(newFile), Is.True);
        }
    }
}