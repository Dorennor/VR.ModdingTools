using CommunityToolkit.Mvvm.ComponentModel;

using UniversalBackupTool.Interface.Interfaces.Operations;
using UniversalBackupTool.Model.Models.Operations;

namespace UniversalBackupTool.ViewModel.ViewModels.Base
{
    public abstract partial class BasicViewModel : ObservableObject
    {
        private const int MaxListedPaths = 20;

        protected BasicViewModel(IOperationOutputService output, IOperationCoordinator coordinator)
        {
            this.Output = output ?? throw new ArgumentNullException(nameof(output));
            this.Coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));

            // ViewModels are singletons, so this subscription lives as long as the coordinator.
            this.Coordinator.StateChanged += (_, _) => this.OnPropertyChanged(nameof(this.CanStartOperation));
        }

        protected IOperationOutputService Output { get; }

        protected IOperationCoordinator Coordinator { get; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsIdle))]
        [NotifyPropertyChangedFor(nameof(CanStartOperation))]
        public partial bool IsBusy { get; set; }

        /// <summary>
        /// True when this page is not doing anything.
        /// </summary>
        public bool IsIdle => !this.IsBusy;

        /// <summary>
        /// True when this page is idle and no long-running operation is running anywhere in the application.
        /// </summary>
        public bool CanStartOperation => !this.IsBusy && !this.Coordinator.IsOperationRunning;

        protected void ReportInfo(string message) => this.Output.Write(message, OutputSeverity.Info);

        protected void ReportSuccess(string message) => this.Output.Write(message, OutputSeverity.Success);

        protected void ReportWarning(string message) => this.Output.Write(message, OutputSeverity.Warning);

        protected void ReportError(string message) => this.Output.Write(message, OutputSeverity.Error);

        /// <summary>
        /// Writes a warning with the first paths of a list of files an operation could not process.
        /// </summary>
        protected void ReportFailedFiles(IReadOnlyList<string> paths, string description)
        {
            this.ReportWarning($"{paths.Count:N0} {description}:");

            foreach (var path in paths.Take(MaxListedPaths))
                this.ReportWarning("    " + path);

            if (paths.Count > MaxListedPaths)
                this.ReportWarning($"    ... and {paths.Count - MaxListedPaths:N0} more.");
        }

        /// <summary>
        /// Runs a short page action while IsBusy is set. Re-entrant calls are ignored and failures are written to the Output panel.
        /// </summary>
        protected async Task RunBusyAsync(Func<Task> action)
        {
            ArgumentNullException.ThrowIfNull(action);

            if (this.IsBusy)
                return;

            this.IsBusy = true;

            try
            {
                await action();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                this.ReportError(exception.Message);
            }
            finally
            {
                this.IsBusy = false;
            }
        }

        /// <summary>
        /// Runs a long operation through the application-wide coordinator: only one runs at a time, its progress and
        /// cancellation are shown in the Output panel, and it keeps running when the user switches pages.
        /// Validate input and ask for confirmation before calling this.
        /// </summary>
        protected Task RunOperationAsync(string operationName, Func<IOperationScope, Task> operation)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(operationName);
            ArgumentNullException.ThrowIfNull(operation);

            return this.RunBusyAsync(async () =>
            {
                using var scope = this.Coordinator.TryBegin(operationName);

                if (scope is null)
                {
                    this.ReportError($"{operationName} cannot start while \"{this.Coordinator.CurrentOperationName}\" is running.");
                    return;
                }

                this.ReportInfo($"{operationName} started.");

                try
                {
                    await operation(scope);
                }
                catch (OperationCanceledException)
                {
                    this.ReportWarning($"{operationName} was cancelled.");
                }
                catch (Exception exception)
                {
                    this.ReportError($"{operationName} failed: {exception.Message}");
                }
            });
        }
    }
}