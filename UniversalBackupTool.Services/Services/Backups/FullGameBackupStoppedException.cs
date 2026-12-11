namespace UniversalBackupTool.Service.Services.Backups
{
    /// <summary>
    /// A full game backup did not start for one game. Its old archive is untouched and the run goes on with the next.
    /// </summary>
    internal class FullGameBackupStoppedException : Exception
    {
        public FullGameBackupStoppedException(string message) : base(message)
        {
        }
    }
}