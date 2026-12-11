using System.IO.Compression;

using UniversalBackupTool.Model.Models.Settings;
using UniversalBackupTool.Service.Services.Backups;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class ArchiveServiceTests
    {
        private string dir = string.Empty;
        private readonly ArchiveService service = new();
        private readonly AppSettings settings = AppSettings.Default("x");

        [SetUp]
        public void SetUp() => this.dir = TestDirectoryFactory.CreateTemporaryDirectory();

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(this.dir))
                Directory.Delete(this.dir, recursive: true);
        }

        private string WriteFile(string name, string content)
        {
            var path = Path.Combine(this.dir, name);
            File.WriteAllText(path, content);

            return path;
        }

        private static string ReadEntry(string archive, string entry)
        {
            using var zip = ZipFile.OpenRead(archive);
            using var reader = new StreamReader(zip.GetEntry(entry)!.Open());

            return reader.ReadToEnd();
        }

        [Test]
        public async Task Create_WritesAllFiles()
        {
            var a = this.WriteFile("a.txt", "A");
            var b = this.WriteFile("b.txt", "B");
            var archive = Path.Combine(this.dir, "out", "x.zip");

            var result = await this.service.CreateArchiveAsync(archive, [new(a, "a.txt"), new(b, "sub/b.txt")], this.settings);

            Assert.Multiple(() =>
            {
                Assert.That(result.FilesWritten, Is.EqualTo(2));
                Assert.That(result.Failed, Is.Empty);
                Assert.That(ReadEntry(archive, "sub/b.txt"), Is.EqualTo("B"));
            });
        }

        [Test]
        public async Task Create_LockedFile_IsReportedAsFailedAndOthersAreWritten()
        {
            var a = this.WriteFile("a.txt", "A");
            var locked = this.WriteFile("locked.txt", "L");
            var archive = Path.Combine(this.dir, "x.zip");

            using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var result = await this.service.CreateArchiveAsync(archive, [new(a, "a.txt"), new(locked, "locked.txt")], this.settings);

                Assert.Multiple(() =>
                {
                    Assert.That(result.FilesWritten, Is.EqualTo(1));
                    Assert.That(result.Failed.Select(f => f.EntryName), Is.EqualTo(["locked.txt"]));
                });
            }
        }

        [Test]
        public async Task Create_MissingFile_IsSkippedWithoutFailure()
        {
            var a = this.WriteFile("a.txt", "A");
            var archive = Path.Combine(this.dir, "x.zip");

            var result = await this.service.CreateArchiveAsync(archive, [new(a, "a.txt"), new(Path.Combine(this.dir, "nope.txt"), "nope.txt")], this.settings);

            Assert.Multiple(() =>
            {
                Assert.That(result.FilesWritten, Is.EqualTo(1));
                Assert.That(result.Failed, Is.Empty);
            });
        }

        [Test]
        public async Task Append_ReplacesEntryWithSameName()
        {
            var a = this.WriteFile("a.txt", "old");
            var archive = Path.Combine(this.dir, "x.zip");
            await this.service.CreateArchiveAsync(archive, [new(a, "a.txt")], this.settings);

            File.WriteAllText(a, "new");
            var extra = this.WriteFile("c.txt", "C");
            await this.service.AppendToArchiveAsync(archive, [new(a, "a.txt"), new(extra, "c.txt")], this.settings);

            using var zip = ZipFile.OpenRead(archive);
            Assert.That(zip.Entries.Count, Is.EqualTo(2));
            zip.Dispose();
            Assert.That(ReadEntry(archive, "a.txt"), Is.EqualTo("new"));
        }

        [Test]
        public void Create_Cancelled_Throws()
        {
            var a = this.WriteFile("a.txt", "A");
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.That(
                async () => await this.service.CreateArchiveAsync(Path.Combine(this.dir, "x.zip"), [new(a, "a.txt")], this.settings, null, cts.Token),
                Throws.InstanceOf<OperationCanceledException>());
        }
    }
}