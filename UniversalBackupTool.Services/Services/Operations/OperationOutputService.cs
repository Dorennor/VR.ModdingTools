using System.Collections.ObjectModel;

using UniversalBackupTool.Interface.Interfaces.Logging;
using UniversalBackupTool.Interface.Interfaces.Operations;
using UniversalBackupTool.Model.Models.Operations;

namespace UniversalBackupTool.Service.Services.Operations
{
    public class OperationOutputService : IOperationOutputService
    {
        public const int MaxEntries = 5000;

        private readonly ObservableCollection<OutputEntry> entries = [];
        private readonly SynchronizationContext? context;
        private readonly ILogFileWriter? logFileWriter;

        public OperationOutputService() : this(null)
        {
        }

        /// <param name="logFileWriter">Every entry is also appended to the daily log file. Clear only empties the panel.</param>
        public OperationOutputService(ILogFileWriter? logFileWriter)
        {
            // Created on the UI thread by DI, so entries can be added from background threads safely.
            this.context = SynchronizationContext.Current;
            this.logFileWriter = logFileWriter;
            this.Entries = new ReadOnlyObservableCollection<OutputEntry>(this.entries);
        }

        public ReadOnlyObservableCollection<OutputEntry> Entries { get; }

        public void Write(string message, OutputSeverity severity = OutputSeverity.Info)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            var entry = new OutputEntry(DateTime.Now, severity, message.Trim());

            // Logged immediately on the calling thread, so a crash right after still leaves the line on disk.
            this.logFileWriter?.Append(entry);
            this.Dispatch(() => this.Add(entry));
        }

        public void Clear() => this.Dispatch(this.entries.Clear);

        private void Add(OutputEntry entry)
        {
            this.entries.Add(entry);

            while (this.entries.Count > MaxEntries)
                this.entries.RemoveAt(0);
        }

        private void Dispatch(Action action)
        {
            if (this.context is null || SynchronizationContext.Current == this.context)
                action();
            else
                this.context.Post(_ => action(), null);
        }
    }
}