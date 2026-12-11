using UniversalBackupTool.Model.Models.Jobs;
using UniversalBackupTool.Service.Services.Jobs;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class BackupJobStateServiceTests
    {
        [Test]
        public async Task SaveAsync_AndLoadAsync_RoundTripsJobState()
        {
            var job = ActiveBackupJob.Create(Guid.NewGuid(), "C:/backup/archive.zip", "C:/mods/game");
            var filePath = Path.Combine(AppContext.BaseDirectory, "Temp", "active_backup_job.json");
            var service = new BackupJobStateService();

            try
            {
                await service.SaveAsync(job);
                var loaded = await service.LoadAsync(filePath);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(loaded, Is.Not.Null);
                    Assert.That(loaded!.JobId, Is.EqualTo(job.JobId));
                    Assert.That(loaded.ProfileId, Is.EqualTo(job.ProfileId));
                    Assert.That(loaded.ArchivePath, Is.EqualTo(job.ArchivePath));
                    Assert.That(loaded.IsCompleted, Is.EqualTo(job.IsCompleted));
                }
            }
            finally
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }

        [Test]
        public async Task DeleteAsync_RemovesExistingStateFile()
        {
            var filePath = Path.Combine(Path.GetTempPath(), $"job-{Guid.NewGuid():N}.json");

            await File.WriteAllTextAsync(filePath, "{}");

            var service = new BackupJobStateService();

            await service.DeleteAsync(filePath);

            Assert.That(File.Exists(filePath), Is.False);
        }

        [Test]
        public async Task LoadAsync_WithNonexistentFile_ReturnsNull()
        {
            var filePath = Path.Combine(Path.GetTempPath(), $"job-{Guid.NewGuid():N}.json");
            var service = new BackupJobStateService();

            var loaded = await service.LoadAsync(filePath);

            Assert.That(loaded, Is.Null);
        }

        [Test]
        public async Task SaveAsync_CreatesDirectoryIfMissing()
        {
            var job = ActiveBackupJob.Create(Guid.NewGuid(), "C:/archive.zip", "C:/root");
            var baseDir = Path.Combine(AppContext.BaseDirectory, "Temp");
            var service = new BackupJobStateService();

            try
            {
                await service.SaveAsync(job);

                var filePath = Path.Combine(baseDir, "active_backup_job.json");

                Assert.That(File.Exists(filePath), Is.True);
            }
            finally
            {
                var filePath = Path.Combine(baseDir, "active_backup_job.json");

                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }
    }
}