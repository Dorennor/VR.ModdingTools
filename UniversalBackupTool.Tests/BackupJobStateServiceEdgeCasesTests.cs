using UniversalBackupTool.Model.Models.Jobs;
using UniversalBackupTool.Service.Services.Jobs;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class BackupJobStateServiceEdgeCasesTests
    {
        [Test]
        public async Task SaveAsync_WithMultipleJobs_OverwritesPrevious()
        {
            var job1 = ActiveBackupJob.Create(Guid.NewGuid(), "C:/archive1.zip", "C:/source");
            var job2 = ActiveBackupJob.Create(Guid.NewGuid(), "C:/archive2.zip", "C:/source");
            var filePath = Path.Combine(AppContext.BaseDirectory, "Temp", "active_backup_job.json");
            var service = new BackupJobStateService();

            try
            {
                await service.SaveAsync(job1);
                await service.SaveAsync(job2);
                var loaded = await service.LoadAsync(filePath);

                Assert.That(loaded!.JobId, Is.EqualTo(job2.JobId));
            }
            finally
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }

        [Test]
        public async Task DeleteAsync_WithNonexistentFile_DoesNotThrow()
        {
            var filePath = Path.Combine(Path.GetTempPath(), $"job-{Guid.NewGuid():N}.json");
            var service = new BackupJobStateService();

            await Assert.DoesNotThrowAsync(async () => await service.DeleteAsync(filePath));
        }

        [Test]
        public async Task LoadAsync_ReturnsJobWithCorrectProperties()
        {
            var profileId = Guid.NewGuid();
            var archivePath = "C:/test/archive.zip";
            var sourceRoot = "C:/test/source";
            var job = ActiveBackupJob.Create(profileId, archivePath, sourceRoot);
            var filePath = Path.Combine(AppContext.BaseDirectory, "Temp", "active_backup_job.json");
            var service = new BackupJobStateService();

            try
            {
                await service.SaveAsync(job);
                var loaded = await service.LoadAsync(filePath);

                Assert.That(loaded, Is.Not.Null);
                Assert.That(loaded!.ProfileId, Is.EqualTo(profileId));
                Assert.That(loaded.ArchivePath, Is.EqualTo(archivePath));
                Assert.That(loaded.RootPath, Is.EqualTo(sourceRoot));
            }
            finally
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }
    }
}