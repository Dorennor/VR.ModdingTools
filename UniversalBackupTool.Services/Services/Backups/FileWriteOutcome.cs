namespace UniversalBackupTool.Service.Services.Backups
{
    internal record FileWriteOutcome(FileOutcome Outcome, string? Sha256);
}