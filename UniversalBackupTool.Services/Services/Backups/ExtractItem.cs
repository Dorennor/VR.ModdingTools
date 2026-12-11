namespace UniversalBackupTool.Service.Services.Backups
{
    internal record ExtractItem(string ArchivePath, string EntryName, string DestinationFile, long Length);
}