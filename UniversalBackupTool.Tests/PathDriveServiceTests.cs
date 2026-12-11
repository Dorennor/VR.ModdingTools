using UniversalBackupTool.Service.Services.Paths;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class PathDriveServiceTests
    {
        private FakeSystemPathsProvider system = null!;
        private PathDriveService service = null!;

        [SetUp]
        public void SetUp()
        {
            this.system = new FakeSystemPathsProvider();
            this.service = new PathDriveService(this.system);
        }

        [Test]
        public void Constructor_NullProvider_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new PathDriveService(null!));
        }

        [TestCase(@"D:\Mods", "D:")]
        [TestCase(@"d:\Mods", "D:")]
        [TestCase("D:", "D:")]
        [TestCase(@"D:\", "D:")]
        [TestCase("D:/Mods", "D:")]
        public void GetDrive_RootedPath_ReturnsUpperCaseDrive(string path, string expected)
        {
            Assert.That(this.service.GetDrive(path), Is.EqualTo(expected));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("D")]
        [TestCase(@"Documents\Mods")]
        [TestCase(@"\\server\share")]
        [TestCase(@"DD:\x")]
        [TestCase("D:Mods")]
        [TestCase(@"1:\x")]
        public void GetDrive_NoDrive_ReturnsNull(string? path)
        {
            Assert.That(this.service.GetDrive(path), Is.Null);
        }

        [TestCase("E")]
        [TestCase("e:")]
        [TestCase(@"E:\")]
        [TestCase(" E ")]
        public void ReplaceDrive_AcceptsDifferentDriveFormats(string newDrive)
        {
            Assert.That(this.service.ReplaceDrive(@"D:\Mods\skyrim", newDrive), Is.EqualTo(@"E:\Mods\skyrim"));
        }

        [Test]
        public void ReplaceDrive_KeepsRestOfPathUntouched()
        {
            Assert.That(this.service.ReplaceDrive(@"d:\Some D:\Folder With Spaces\", "C"), Is.EqualTo(@"C:\Some D:\Folder With Spaces\"));
        }

        [Test]
        public void ReplaceDrive_DriveRootOnly_Works()
        {
            Assert.That(this.service.ReplaceDrive("D:", "E"), Is.EqualTo("E:"));
            Assert.That(this.service.ReplaceDrive(@"D:\", "E"), Is.EqualTo(@"E:\"));
        }

        [Test]
        public void ReplaceDrive_SameDrive_ReturnsEquivalentPath()
        {
            Assert.That(this.service.ReplaceDrive(@"D:\Mods", "D"), Is.EqualTo(@"D:\Mods"));
        }

        [TestCase(@"Documents\Mods")]
        [TestCase(@"\\server\share")]
        [TestCase("")]
        public void ReplaceDrive_PathWithoutDrive_Throws(string path)
        {
            Assert.Throws<ArgumentException>(() => this.service.ReplaceDrive(path, "E"));
        }

        [TestCase("")]
        [TestCase("  ")]
        [TestCase("EF")]
        [TestCase("1")]
        [TestCase(@"E:\Mods")]
        public void ReplaceDrive_InvalidNewDrive_Throws(string newDrive)
        {
            Assert.Throws<ArgumentException>(() => this.service.ReplaceDrive(@"D:\Mods", newDrive));
        }

        [Test]
        public void FindOnOtherDrives_ReturnsDrivesWhereThePathExists()
        {
            this.system.ExistingPaths.Add(@"E:\Vortex Mods\skyrimse");

            var found = this.service.FindOnOtherDrives(@"D:\Vortex Mods\skyrimse");

            Assert.That(found, Is.EqualTo([@"E:\Vortex Mods\skyrimse"]));
        }

        [Test]
        public void FindOnOtherDrives_ReturnsAllMatches_InDriveOrder()
        {
            this.system.ExistingPaths.Add(@"C:\Mods");
            this.system.ExistingPaths.Add(@"E:\Mods");

            var found = this.service.FindOnOtherDrives(@"D:\Mods");

            Assert.That(found, Is.EqualTo([@"C:\Mods", @"E:\Mods"]));
        }

        [Test]
        public void FindOnOtherDrives_NotFoundAnywhere_ReturnsEmpty()
        {
            Assert.That(this.service.FindOnOtherDrives(@"D:\Mods"), Is.Empty);
        }

        [Test]
        public void FindOnOtherDrives_DoesNotCheckTheCurrentDrive()
        {
            this.system.ExistingPaths.Add(@"D:\Mods");

            var found = this.service.FindOnOtherDrives(@"D:\Mods");

            Assert.That(found, Is.Empty);
            Assert.That(this.system.ExistsCallCount, Is.EqualTo(2));
        }

        [Test]
        public void FindOnOtherDrives_PathWithoutDrive_ReturnsEmptyWithoutChecking()
        {
            Assert.That(this.service.FindOnOtherDrives(@"Documents\Mods"), Is.Empty);
            Assert.That(this.system.ExistsCallCount, Is.Zero);
        }

        [Test]
        public void FindOnOtherDrives_IsCaseInsensitiveForCurrentDrive()
        {
            this.system.ExistingPaths.Add(@"E:\Mods");

            Assert.That(this.service.FindOnOtherDrives(@"d:\Mods"), Is.EqualTo([@"E:\Mods"]));
        }

        [Test]
        public void FindOnOtherDrives_NoDrivesAvailable_ReturnsEmpty()
        {
            this.system.Drives.Clear();

            Assert.That(this.service.FindOnOtherDrives(@"D:\Mods"), Is.Empty);
        }

        [Test]
        public void FindOnOtherDrives_DuplicateDrivesInProvider_AreReportedOnce()
        {
            this.system.Drives.Add("e:");
            this.system.ExistingPaths.Add(@"E:\Mods");

            Assert.That(this.service.FindOnOtherDrives(@"D:\Mods"), Is.EqualTo([@"E:\Mods"]));
        }

        [Test]
        public void FindOnOtherDrives_DriveRoot_ChecksRootOfOtherDrives()
        {
            this.system.ExistingPaths.Add(@"E:\");

            Assert.That(this.service.FindOnOtherDrives("D:"), Is.EqualTo([@"E:\"]));
        }
    }
}