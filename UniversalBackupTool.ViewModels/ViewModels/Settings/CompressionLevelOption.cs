using System.IO.Compression;

namespace UniversalBackupTool.ViewModel.ViewModels.Settings
{
    public record CompressionLevelOption(CompressionLevel Level, string DisplayName);
}