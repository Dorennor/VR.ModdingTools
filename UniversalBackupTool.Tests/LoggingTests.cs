using UniversalBackupTool.Model.Models.Operations;
using UniversalBackupTool.Service.Services.Logging;
using UniversalBackupTool.Service.Services.Operations;
using UniversalBackupTool.Tests.Commons;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class LoggingTests
    {
        private string root = string.Empty;
        private FileLogWriter writer = null!;

        [SetUp]
        public void SetUp()
        {
            this.root = TestDirectoryFactory.CreateTemporaryDirectory();
            this.writer = new FileLogWriter(new FakeStoragePathsProvider(this.root));
        }

        [TearDown]
        public void TearDown()
        {
            this.writer.Dispose();

            if (Directory.Exists(this.root))
                Directory.Delete(this.root, recursive: true);
        }

        [Test]
        public void Append_WritesToDailyLogFile()
        {
            var timestamp = new DateTime(2026, 10, 31, 20, 15, 0);

            this.writer.Append(new OutputEntry(timestamp, OutputSeverity.Warning, "Something to note"));

            var text = File.ReadAllText(this.writer.GetLogPath(timestamp));
            Assert.That(text, Does.Contain("[20:15:00] WARNING Something to note"));
        }

        [Test]
        public void AppendException_WritesFullDetails()
        {
            try
            {
                throw new InvalidOperationException("outer", new IOException("inner cause"));
            }
            catch (Exception exception)
            {
                this.writer.AppendException("Unhandled UI error", exception);
            }

            var text = File.ReadAllText(this.writer.GetLogPath(DateTime.Now));

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain("EXCEPTION Unhandled UI error"));
                Assert.That(text, Does.Contain("System.InvalidOperationException: outer"));
                Assert.That(text, Does.Contain("inner cause"));
            });
        }

        [Test]
        public void FirstWrite_DeletesLogsOlderThanRetention()
        {
            Directory.CreateDirectory(this.writer.LogsDirectory);
            var old = Path.Combine(this.writer.LogsDirectory, "log_2000-01-01.log");
            var recent = Path.Combine(this.writer.LogsDirectory, "log_recent.log");
            File.WriteAllText(old, "old");
            File.WriteAllText(recent, "recent");
            File.SetLastWriteTime(old, DateTime.Now.AddDays(-(FileLogWriter.RetentionDays + 5)));

            this.writer.Append(new OutputEntry(DateTime.Now, OutputSeverity.Info, "hello"));

            Assert.Multiple(() =>
            {
                Assert.That(File.Exists(old), Is.False);
                Assert.That(File.Exists(recent), Is.True);
            });
        }

        [Test]
        public void FirstWrite_RenamesLegacyTxtLogs_AndAppliesRetentionToThem()
        {
            Directory.CreateDirectory(this.writer.LogsDirectory);
            var expired = Path.Combine(this.writer.LogsDirectory, "log_2000-01-01.txt");
            var recent = Path.Combine(this.writer.LogsDirectory, "log_2000-01-02.txt");
            var unrelated = Path.Combine(this.writer.LogsDirectory, "notes.txt");
            File.WriteAllText(expired, "expired");
            File.WriteAllText(recent, "recent");
            File.WriteAllText(unrelated, "notes");
            File.SetLastWriteTime(expired, DateTime.Now.AddDays(-(FileLogWriter.RetentionDays + 5)));

            this.writer.Append(new OutputEntry(DateTime.Now, OutputSeverity.Info, "hello"));

            Assert.Multiple(() =>
            {
                Assert.That(File.Exists(expired), Is.False);
                Assert.That(File.Exists(Path.ChangeExtension(expired, ".log")), Is.False);
                Assert.That(File.Exists(recent), Is.False);
                Assert.That(File.ReadAllText(Path.ChangeExtension(recent, ".log")), Is.EqualTo("recent"));
                Assert.That(File.Exists(unrelated), Is.True);
                Assert.That(Path.GetExtension(this.writer.GetLogPath(DateTime.Now)), Is.EqualTo(".log"));
            });
        }

        [Test]
        public void FirstWrite_KeepsLegacyLog_WhenRenamedFileAlreadyExists()
        {
            Directory.CreateDirectory(this.writer.LogsDirectory);
            var legacy = Path.Combine(this.writer.LogsDirectory, "log_2000-01-01.txt");
            var current = Path.ChangeExtension(legacy, ".log");
            File.WriteAllText(legacy, "legacy");
            File.WriteAllText(current, "current");

            this.writer.Append(new OutputEntry(DateTime.Now, OutputSeverity.Info, "hello"));

            Assert.Multiple(() =>
            {
                Assert.That(File.ReadAllText(legacy), Is.EqualTo("legacy"));
                Assert.That(File.ReadAllText(current), Is.EqualTo("current"));
            });
        }

        [Test]
        public void AppendDetail_IsBatched_AndHasFullDateAndMilliseconds()
        {
            this.writer.AppendDetail("Archiving: C:\\mods\\a.esp (1.0 KB, level Optimal)");
            this.writer.Flush();

            var text = File.ReadAllText(this.writer.GetLogPath(DateTime.Now));

            Assert.That(text, Does.Match(@"\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}\] Archiving: C:\\mods\\a\.esp"));
        }

        [Test]
        public async Task ArchiveService_LogsStartAndFinishForEachFile()
        {
            var source = Path.Combine(this.root, "source");
            Directory.CreateDirectory(source);
            var small = Path.Combine(source, "small.txt");
            var locked = Path.Combine(source, "locked.bin");
            File.WriteAllText(small, new string('x', 4096));
            File.WriteAllText(locked, "locked");

            var archive = new UniversalBackupTool.Service.Services.Backups.ArchiveService(this.writer);

            using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                await archive.CreateArchiveAsync(
                    Path.Combine(this.root, "out.zip"),
                    [new(small, "small.txt"), new(locked, "locked.bin")],
                    UniversalBackupTool.Model.Models.Settings.AppSettings.Default(this.root));
            }

            this.writer.Flush();
            var lines = File.ReadAllLines(this.writer.GetLogPath(DateTime.Now));

            Assert.Multiple(() =>
            {
                Assert.That(lines, Has.Some.Contains($"Archiving: {small} (4.0 KB, level Optimal)"));
                Assert.That(lines, Has.Some.Match($@"Archived:  {System.Text.RegularExpressions.Regex.Escape(small)} in \d+\.\d{{3}} s \(4\.0 KB.*level Optimal\)"));
                Assert.That(lines, Has.Some.Contains($"Skipped (in use or access denied, will be retried by Continue Backup): {locked}"));
            });
        }

        [Test]
        public void OutputService_MirrorsEntriesToLog_AndClearKeepsTheLog()
        {
            var output = new OperationOutputService(this.writer);

            output.Write("Backup finished", OutputSeverity.Success);
            output.Clear();

            Assert.Multiple(() =>
            {
                Assert.That(output.Entries, Is.Empty);
                Assert.That(File.ReadAllText(this.writer.GetLogPath(DateTime.Now)), Does.Contain("SUCCESS Backup finished"));
            });
        }
    }
}