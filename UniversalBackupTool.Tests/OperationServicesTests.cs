using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Operations;
using UniversalBackupTool.Service.Services.Operations;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class OperationServicesTests
    {
        private OperationOutputService output = null!;
        private OperationCoordinator coordinator = null!;

        [SetUp]
        public void SetUp()
        {
            // No SynchronizationContext in tests, so both services work synchronously.
            this.output = new OperationOutputService();
            this.coordinator = new OperationCoordinator(this.output);
        }

        [Test]
        public void Output_Write_AddsEntryWithSeverity()
        {
            this.output.Write("  Backup finished.  ", OutputSeverity.Success);

            Assert.That(this.output.Entries, Has.Count.EqualTo(1));
            Assert.That(this.output.Entries[0].Message, Is.EqualTo("Backup finished."));
            Assert.That(this.output.Entries[0].Severity, Is.EqualTo(OutputSeverity.Success));
        }

        [Test]
        public void Output_Write_IgnoresEmptyMessages()
        {
            this.output.Write("   ");

            Assert.That(this.output.Entries, Is.Empty);
        }

        [Test]
        public void Output_KeepsOnlyNewestEntries()
        {
            for (var index = 0; index < OperationOutputService.MaxEntries + 10; index++)
                this.output.Write($"line {index}");

            Assert.That(this.output.Entries, Has.Count.EqualTo(OperationOutputService.MaxEntries));
            Assert.That(this.output.Entries[0].Message, Is.EqualTo("line 10"));
        }

        [Test]
        public void Output_Clear_RemovesEntries()
        {
            this.output.Write("a");
            this.output.Clear();

            Assert.That(this.output.Entries, Is.Empty);
        }

        [Test]
        public void TryBegin_WhileRunning_ReturnsNull()
        {
            using var first = this.coordinator.TryBegin("Backup");

            Assert.That(first, Is.Not.Null);
            Assert.That(this.coordinator.TryBegin("Restore"), Is.Null);
            Assert.That(this.coordinator.CurrentOperationName, Is.EqualTo("Backup"));
        }

        [Test]
        public void DisposingScope_EndsOperation()
        {
            var scope = this.coordinator.TryBegin("Backup")!;
            scope.Dispose();

            Assert.That(this.coordinator.IsOperationRunning, Is.False);
            Assert.That(this.coordinator.CurrentOperationName, Is.Null);

            using var next = this.coordinator.TryBegin("Restore");
            Assert.That(next, Is.Not.Null);
        }

        [Test]
        public void DisposingScopeTwice_DoesNotEndNextOperation()
        {
            var scope = this.coordinator.TryBegin("Backup")!;
            scope.Dispose();

            using var next = this.coordinator.TryBegin("Restore");
            scope.Dispose();

            Assert.That(this.coordinator.CurrentOperationName, Is.EqualTo("Restore"));
        }

        [Test]
        public void CancelCurrent_CancelsScopeTokenAndWritesWarning()
        {
            using var scope = this.coordinator.TryBegin("Backup")!;

            this.coordinator.CancelCurrent();

            Assert.That(scope.CancellationToken.IsCancellationRequested, Is.True);
            Assert.That(this.coordinator.IsCancellationRequested, Is.True);
            Assert.That(this.output.Entries.Any(entry => entry.Severity == OutputSeverity.Warning), Is.True);
        }

        [Test]
        public void CancelCurrent_WithoutOperation_DoesNothing()
        {
            Assert.DoesNotThrow(this.coordinator.CancelCurrent);
            Assert.That(this.output.Entries, Is.Empty);
        }

        [Test]
        public void Report_UpdatesProgressAndLogsEachPhaseOnce()
        {
            var changes = 0;
            this.coordinator.StateChanged += (_, _) => changes++;

            using var scope = this.coordinator.TryBegin("Backup")!;

            scope.Report(new BackupProgress("scanning", null, 0, 0, 0, 0));
            scope.Report(new BackupProgress("archiving", "a.esp", 10, 100, 1, 10));
            scope.Report(new BackupProgress("archiving", "b.esp", 50, 100, 5, 10));

            Assert.That(this.coordinator.CurrentProgress?.BytesProcessed, Is.EqualTo(50));
            Assert.That(this.output.Entries.Select(entry => entry.Message), Is.EqualTo(["Backup: scanning", "Backup: archiving"]));
            Assert.That(changes, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void Report_AfterScopeEnded_IsIgnored()
        {
            var scope = this.coordinator.TryBegin("Backup")!;
            scope.Dispose();

            scope.Report(new BackupProgress("late", null, 0, 0, 0, 0));

            Assert.That(this.coordinator.CurrentProgress, Is.Null);
            Assert.That(this.output.Entries, Is.Empty);
        }
    }
}