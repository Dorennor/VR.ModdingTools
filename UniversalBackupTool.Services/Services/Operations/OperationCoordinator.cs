using UniversalBackupTool.Interface.Interfaces.Operations;
using UniversalBackupTool.Model.Models.Backups;
using UniversalBackupTool.Model.Models.Operations;

namespace UniversalBackupTool.Service.Services.Operations
{
    public class OperationCoordinator : IOperationCoordinator
    {
        private readonly object gate = new();
        private readonly IOperationOutputService output;

        private OperationScope? current;

        public OperationCoordinator(IOperationOutputService output)
        {
            this.output = output ?? throw new ArgumentNullException(nameof(output));
        }

        public event EventHandler? StateChanged;

        /// <summary>
        /// Where operation scopes write their messages.
        /// </summary>
        internal IOperationOutputService Output => this.output;

        public bool IsOperationRunning
        {
            get
            {
                lock (this.gate)
                    return this.current is not null;
            }
        }

        public string? CurrentOperationName
        {
            get
            {
                lock (this.gate)
                    return this.current?.OperationName;
            }
        }

        public BackupProgress? CurrentProgress
        {
            get
            {
                lock (this.gate)
                    return this.current?.AppliedProgress;
            }
        }

        public bool IsCancellationRequested
        {
            get
            {
                lock (this.gate)
                    return this.current?.CancellationToken.IsCancellationRequested ?? false;
            }
        }

        public IOperationScope? TryBegin(string operationName)
        {
            if (string.IsNullOrWhiteSpace(operationName))
                throw new ArgumentException("Operation name cannot be empty.", nameof(operationName));

            OperationScope scope;

            lock (this.gate)
            {
                if (this.current is not null)
                    return null;

                scope = new OperationScope(this, operationName.Trim(), SynchronizationContext.Current);
                this.current = scope;
            }

            this.RaiseStateChanged();

            return scope;
        }

        public void CancelCurrent()
        {
            OperationScope? scope;

            lock (this.gate)
                scope = this.current;

            if (scope is null || scope.CancellationToken.IsCancellationRequested)
                return;

            this.output.Write($"{scope.OperationName}: cancellation requested, finishing the current step...", OutputSeverity.Warning);
            scope.Cancel();
            this.RaiseStateChanged();
        }

        internal void End(OperationScope scope)
        {
            lock (this.gate)
            {
                if (!ReferenceEquals(this.current, scope))
                    return;

                this.current = null;
            }

            scope.Context.Dispatch(this.RaiseStateChanged);
        }

        internal void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);
    }
}