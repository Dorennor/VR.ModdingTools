using System.Text;

using UniversalBackupTool.Interface.Interfaces.Logging;
using UniversalBackupTool.Interface.Interfaces.Storage;
using UniversalBackupTool.Model.Models.Operations;

namespace UniversalBackupTool.Service.Services.Logging
{
    /// <summary>
    /// One log file per day (log_yyyy-MM-dd.log) in the portable Logs folder; files older than
    /// <see cref="RetentionDays"/> are removed the first time something is logged in a session.
    /// Normal entries are written immediately. Detail lines (one per archived file) are buffered and written about once
    /// per second, so a backup of many files does not open the log file for every line.
    /// The file is never kept open, so it can be read while the application runs.
    /// Logging problems are swallowed so they can never break an operation.
    /// </summary>
    public class FileLogWriter : ILogFileWriter, IDisposable
    {
        public const int RetentionDays = 30;

        private const int MaxBufferedCharacters = 256 * 1024;
        private const string LogExtension = ".log";
        private const string LegacyLogExtension = ".txt";

        private readonly object gate = new();
        private readonly List<(DateTime Timestamp, string Text)> pending = [];
        private readonly Timer flushTimer;

        private int pendingCharacters;
        private bool cleanedUp;

        public FileLogWriter(IAppStoragePathsProvider storagePathsProvider)
        {
            ArgumentNullException.ThrowIfNull(storagePathsProvider);
            this.LogsDirectory = storagePathsProvider.GetPaths().LogsDirectory;
            this.flushTimer = new Timer(_ => this.Flush(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        }

        public string LogsDirectory { get; }

        public void Append(OutputEntry entry)
        {
            ArgumentNullException.ThrowIfNull(entry);
            this.Write(entry.Timestamp, $"[{entry.Timestamp:HH:mm:ss}] {entry.Severity.ToString().ToUpperInvariant(),-7} {entry.Message}", flushNow: true);
        }

        public void AppendException(string context, Exception exception)
        {
            ArgumentNullException.ThrowIfNull(exception);

            var now = DateTime.Now;
            var text = new StringBuilder().Append('[').Append(now.ToString("HH:mm:ss")).Append("] EXCEPTION ").AppendLine(context).Append(exception).ToString();

            this.Write(now, text, flushNow: true);
        }

        public void AppendDetail(string message)
        {
            if (string.IsNullOrEmpty(message))
                return;

            var now = DateTime.Now;
            this.Write(now, $"[{now:yyyy-MM-dd HH:mm:ss.fff}] {message}", flushNow: false);
        }

        public void Flush()
        {
            lock (this.gate)
                this.FlushPending();
        }

        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }

        public string GetLogPath(DateTime timestamp) => Path.Combine(this.LogsDirectory, $"log_{timestamp:yyyy-MM-dd}{LogExtension}");

        protected virtual void Dispose(bool disposing)
        {
            if (!disposing)
                return;

            this.flushTimer.Dispose();
            this.Flush();
        }

        private void Write(DateTime timestamp, string text, bool flushNow)
        {
            lock (this.gate)
            {
                this.pending.Add((timestamp, text));
                this.pendingCharacters += text.Length;

                if (flushNow || this.pendingCharacters >= MaxBufferedCharacters)
                    this.FlushPending();
            }
        }

        /// <summary>
        /// Appends buffered lines in order, grouped by day so lines around midnight land in the right file. Caller holds the lock.
        /// </summary>
        private void FlushPending()
        {
            if (this.pending.Count == 0)
                return;

            try
            {
                Directory.CreateDirectory(this.LogsDirectory);

                if (!this.cleanedUp)
                {
                    this.cleanedUp = true;
                    this.RenameLegacyLogs();
                    this.DeleteExpiredLogs(DateTime.Now);
                }

                foreach (var day in this.pending.GroupBy(line => line.Timestamp.Date))
                {
                    var builder = new StringBuilder();

                    foreach (var line in day)
                        builder.AppendLine(line.Text);

                    File.AppendAllText(this.GetLogPath(day.Key), builder.ToString(), Encoding.UTF8);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The log is best effort; the Output panel still shows normal messages.
            }
            finally
            {
                this.pending.Clear();
                this.pendingCharacters = 0;
            }
        }

        /// <summary>
        /// Logs were .txt files before. Renaming keeps the last write time, so retention still applies to them. A file
        /// that cannot be renamed stays a .txt file and is removed by retention like any other log.
        /// </summary>
        private void RenameLegacyLogs()
        {
            foreach (var file in new DirectoryInfo(this.LogsDirectory).EnumerateFiles($"log_*{LegacyLogExtension}").ToList())
            {
                try
                {
                    var target = Path.ChangeExtension(file.FullName, LogExtension);

                    if (!File.Exists(target))
                        file.MoveTo(target);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                }
            }
        }

        private void DeleteExpiredLogs(DateTime now)
        {
            var cutoff = now.Date.AddDays(-RetentionDays);
            var directory = new DirectoryInfo(this.LogsDirectory);

            foreach (var file in directory.EnumerateFiles($"log_*{LogExtension}").Concat(directory.EnumerateFiles($"log_*{LegacyLogExtension}")))
            {
                if (file.LastWriteTime < cutoff)
                {
                    try
                    {
                        file.Delete();
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }
        }
    }
}