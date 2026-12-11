using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Service.Services.Settings;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class JsonSettingsStoreTests
    {
        [Test]
        public async Task SaveAsync_ThenLoadAsync_RoundTripsSettings()
        {
            var filePath = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}.json");
            var expected = AppSettings.Default(Path.Combine(Path.GetTempPath(), "backup-root"));
            var service = new JsonSettingsStore();

            try
            {
                await service.SaveAsync(filePath, expected);
                var actual = await service.LoadAsync(filePath);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(actual, Is.Not.Null);
                    Assert.That(actual.GoogleDriveBackupPath, Is.EqualTo(expected.GoogleDriveBackupPath));
                    Assert.That(actual.SafetyBackupPath, Is.EqualTo(expected.SafetyBackupPath));
                    Assert.That(actual.SafetyBackupRetentionDays, Is.EqualTo(expected.SafetyBackupRetentionDays));
                    Assert.That(actual.MaxPreservedBackupsPerGame, Is.EqualTo(expected.MaxPreservedBackupsPerGame));
                    Assert.That(actual.CompressionRules.Count, Is.EqualTo(expected.CompressionRules.Count));
                }
            }
            finally
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }

        [Test]
        public async Task LoadAsync_WhenFileMissing_CreatesNewDefaultSettingsFile()
        {
            var directory = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}");
            var filePath = Path.Combine(directory, "settings.json");
            var service = new JsonSettingsStore();

            try
            {
                var settings = await service.LoadAsync(filePath);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(File.Exists(filePath), Is.True);
                    Assert.That(settings, Is.Not.Null);
                    Assert.That(settings.GoogleDriveBackupPath, Is.EqualTo(Path.Combine(AppContext.BaseDirectory, "Backups")));
                    Assert.That(settings.MaxPreservedBackupsPerGame, Is.EqualTo(3));
                    Assert.That(string.IsNullOrWhiteSpace(settings.SafetyBackupPath), Is.False);
                }
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Test]
        public async Task SaveAsync_CreatesDirectoryIfMissing()
        {
            var baseDir = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}");
            var filePath = Path.Combine(baseDir, "subdir", "settings.json");
            var settings = AppSettings.Default(Path.Combine(baseDir, "backups"));
            var service = new JsonSettingsStore();

            try
            {
                await service.SaveAsync(filePath, settings);

                Assert.That(File.Exists(filePath), Is.True);
            }
            finally
            {
                if (Directory.Exists(baseDir))
                    Directory.Delete(baseDir, true);
            }
        }

        [Test]
        public async Task SaveAsync_OverwritesExistingFile()
        {
            var filePath = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}.json");
            var service = new JsonSettingsStore();

            try
            {
                var settings1 = AppSettings.Default(Path.Combine(Path.GetTempPath(), "backup1"));
                var settings2 = AppSettings.Default(Path.Combine(Path.GetTempPath(), "backup2"));

                await service.SaveAsync(filePath, settings1);
                await service.SaveAsync(filePath, settings2);

                var loaded = await service.LoadAsync(filePath);

                Assert.That(loaded.GoogleDriveBackupPath, Is.EqualTo(settings2.GoogleDriveBackupPath));
            }
            finally
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }

        [Test]
        public async Task LoadAsync_WithThrowOnEmptyPath_Throws()
        {
            var service = new JsonSettingsStore();

            await Assert.ThrowsAsync<ArgumentException>(async () => await service.LoadAsync(""));
        }
    }
}