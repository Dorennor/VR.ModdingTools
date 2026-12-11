using UniversalBackupTool.Service.Services.Storage;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class AppStoragePathsProviderTests
    {
        [Test]
        public void Constructor_StoresBaseDirectoryAndDerivedPaths()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var provider = new AppStoragePathsProvider(baseDirectory);

            var paths = provider.GetPaths();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(paths.BaseDirectory, Is.EqualTo(baseDirectory));
                Assert.That(paths.SettingsFilePath, Is.EqualTo(Path.Combine(baseDirectory, "settings.json")));
                Assert.That(paths.SafetyBackupsDirectory, Is.EqualTo(Path.Combine(baseDirectory, "SafetyBackups")));
                Assert.That(paths.TempDirectory, Is.EqualTo(Path.Combine(baseDirectory, "Temp")));
                Assert.That(paths.SnapshotsDirectory, Is.EqualTo(Path.Combine(baseDirectory, "Snapshots")));
                Assert.That(paths.LogsDirectory, Is.EqualTo(Path.Combine(baseDirectory, "Logs")));
            }
        }

        [Test]
        public void GetPaths_ReturnsConsistentPaths()
        {
            var baseDirectory = TestDirectoryFactory.CreateTemporaryDirectory();
            var provider = new AppStoragePathsProvider(baseDirectory);

            var paths1 = provider.GetPaths();
            var paths2 = provider.GetPaths();

            Assert.That(paths1.BaseDirectory, Is.EqualTo(paths2.BaseDirectory));
            Assert.That(paths1.SettingsFilePath, Is.EqualTo(paths2.SettingsFilePath));
        }

        [Test]
        public void Constructor_WithDefaultDirectory_UsesAppContextBaseDirectory()
        {
            var provider = new AppStoragePathsProvider();

            var paths = provider.GetPaths();

            Assert.That(paths.BaseDirectory, Is.EqualTo(AppContext.BaseDirectory));
        }
    }
}