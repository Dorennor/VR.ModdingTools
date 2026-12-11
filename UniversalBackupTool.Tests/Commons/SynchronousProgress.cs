namespace UniversalBackupTool.Tests.Commons
{
    /// <summary>
    /// Reports on the calling thread, unlike <see cref="Progress{T}"/>, so a test sees every report before it asserts.
    /// </summary>
    internal class SynchronousProgress<T> : IProgress<T>
    {
        private readonly Action<T> handler;

        public SynchronousProgress(Action<T> handler)
        {
            this.handler = handler;
        }

        public void Report(T value) => this.handler(value);
    }
}