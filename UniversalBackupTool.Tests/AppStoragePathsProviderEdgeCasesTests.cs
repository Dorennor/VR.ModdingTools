using UniversalBackupTool.Service.Services.Storage;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class AppStoragePathsProviderEdgeCasesTests
    {
        [Test]
        public void GetPaths_PropertiesNotNull()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var provider = new AppStoragePathsProvider(baseDirectory);

            var paths = provider.GetPaths();

            Assert.That(paths.BaseDirectory, Is.Not.Null);
            Assert.That(paths.SettingsFilePath, Is.Not.Null);
            Assert.That(paths.SafetyBackupsDirectory, Is.Not.Null);
            Assert.That(paths.TempDirectory, Is.Not.Null);
            Assert.That(paths.SnapshotsDirectory, Is.Not.Null);
            Assert.That(paths.LogsDirectory, Is.Not.Null);
        }

        [Test]
        public void GetPaths_AllPathsUnderBaseDirectory()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var provider = new AppStoragePathsProvider(baseDirectory);

            var paths = provider.GetPaths();

            Assert.That(paths.SettingsFilePath.StartsWith(baseDirectory), Is.True);
            Assert.That(paths.SafetyBackupsDirectory.StartsWith(baseDirectory), Is.True);
            Assert.That(paths.TempDirectory.StartsWith(baseDirectory), Is.True);
            Assert.That(paths.SnapshotsDirectory.StartsWith(baseDirectory), Is.True);
            Assert.That(paths.LogsDirectory.StartsWith(baseDirectory), Is.True);
        }
    }
}