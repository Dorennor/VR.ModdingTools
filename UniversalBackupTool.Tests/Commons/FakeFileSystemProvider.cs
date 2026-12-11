using UniversalBackupTool.Interface.Interfaces.FileSystem;
using UniversalBackupTool.Service.Services.FileSystem;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeFileSystemProvider : IFileSystemProvider
    {
        // Link handling is exercised against the real implementation.
        private static readonly FileSystemProvider Real = new();

        public IReadOnlyList<UniversalBackupTool.Model.Models.FileSystem.ScannedEntry> ScanWithoutFollowingLinks(string rootPath, CancellationToken cancellationToken = default)
            => Real.ScanWithoutFollowingLinks(rootPath, cancellationToken);

        public UniversalBackupTool.Model.Models.FileSystem.FollowedScan ScanFollowingLinks(string rootPath, CancellationToken cancellationToken = default)
            => Real.ScanFollowingLinks(rootPath, cancellationToken);

        public void DeleteEntry(UniversalBackupTool.Model.Models.FileSystem.ScannedEntry entry) => Real.DeleteEntry(entry);
    }
}