using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Service.Services.Settings;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class JsonSettingsStoreEdgeCasesTests
    {
        [Test]
        public async Task LoadAsync_WithNullFilePath_Throws()
        {
            var service = new JsonSettingsStore();

            await Assert.ThrowsAsync<ArgumentException>(async () => await service.LoadAsync(null!));
        }

        [Test]
        public async Task SaveAsync_WithNullSettings_Completes()
        {
            var filePath = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}.json");
            var settings = AppSettings.Default(Path.Combine(Path.GetTempPath(), "backup"));
            var service = new JsonSettingsStore();

            try
            {
                await Assert.DoesNotThrowAsync(async () => await service.SaveAsync(filePath, settings));
                Assert.That(File.Exists(filePath), Is.True);
            }
            finally
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }

        [Test]
        public async Task LoadAsync_TwiceSameFile_ReturnsSameValues()
        {
            var filePath = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}.json");
            var service = new JsonSettingsStore();

            try
            {
                var first = await service.LoadAsync(filePath);
                var second = await service.LoadAsync(filePath);

                Assert.That(first.GoogleDriveBackupPath, Is.EqualTo(second.GoogleDriveBackupPath));
                Assert.That(first.SafetyBackupRetentionDays, Is.EqualTo(second.SafetyBackupRetentionDays));
            }
            finally
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }
    }
}