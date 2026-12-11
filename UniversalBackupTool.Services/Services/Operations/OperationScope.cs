using UniversalBackupTool.Interface.Interfaces.Operations;
using UniversalBackupTool.Model.Models.Backups;

namespace UniversalBackupTool.Service.Services.Operations
{
    internal class OperationScope : IOperationScope
    {
        private readonly OperationCoordinator owner;
        private readonly CancellationTokenSource cancellation = new();
        private readonly object progressGate = new();

        private BackupProgress? pending;
        private bool postQueued;
        private string? lastPhase;
        private int disposed;

        public OperationScope(OperationCoordinator owner, string operationName, SynchronizationContext? context)
        {
            this.owner = owner;
            this.OperationName = operationName;
            this.Context = new ContextDispatcher(context);
        }

        public string OperationName { get; }

        public CancellationToken CancellationToken => this.cancellation.Token;

        public ContextDispatcher Context { get; }

        public BackupProgress? AppliedProgress { get; private set; }

        public void Report(BackupProgress value)
        {
            ArgumentNullException.ThrowIfNull(value);

            if (Volatile.Read(ref this.disposed) != 0)
                return;

            bool queue;

            lock (this.progressGate)
            {
                if (!string.Equals(this.lastPhase, value.Phase, StringComparison.Ordinal))
                {
                    this.lastPhase = value.Phase;
                    this.owner.Output.Write($"{this.OperationName}: {value.Phase}");
                }

                // Coalesce bursts of reports (restore reports every file) into one UI update.
                this.pending = value;
                queue = !this.postQueued;
                this.postQueued = true;
            }

            if (queue)
                this.Context.Dispatch(this.ApplyPending);
        }

        public void Cancel()
        {
            this.cancellation.Cancel();
        }

        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!disposing || Interlocked.Exchange(ref this.disposed, 1) != 0)
                return;

            // The token source is intentionally not disposed: callers may still observe the token after the scope ends.
            this.owner.End(this);
        }

        private void ApplyPending()
        {
            lock (this.progressGate)
            {
                this.postQueued = false;

                if (this.pending is null || Volatile.Read(ref this.disposed) != 0)
                    return;

                this.AppliedProgress = this.pending;
                this.pending = null;
            }

            this.owner.RaiseStateChanged();
        }
    }
}