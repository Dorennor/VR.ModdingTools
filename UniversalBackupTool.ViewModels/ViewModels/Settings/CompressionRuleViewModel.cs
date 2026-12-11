using System.IO.Compression;

using CommunityToolkit.Mvvm.ComponentModel;

using UniversalBackupTool.Model.Models.Settings;

namespace UniversalBackupTool.ViewModel.ViewModels.Settings
{
    public partial class CompressionRuleViewModel : ObservableObject
    {
        private const long BytesInMegabyte = 1024L * 1024L;

        public static IReadOnlyList<CompressionLevelOption> LevelOptions { get; } =
        [
            new(CompressionLevel.Optimal, "Optimal"),
            new(CompressionLevel.Fastest, "Fastest"),
            new(CompressionLevel.SmallestSize, "Smallest size"),
            new(CompressionLevel.NoCompression, "No Compression")
        ];

        public CompressionRuleViewModel(CompressionRule rule)
        {
            ArgumentNullException.ThrowIfNull(rule);

            this.IsUnlimited = rule.MaxSizeBytes == long.MaxValue;

            if (!this.IsUnlimited)
                this.MaxSizeMegabytes = (double)rule.MaxSizeBytes / BytesInMegabyte;

            this.Level = rule.CompressionLevel;
        }

        public bool IsUnlimited { get; }

        [ObservableProperty]
        public partial double MaxSizeMegabytes { get; set; }

        [ObservableProperty]
        public partial CompressionLevel Level { get; set; }

        public IReadOnlyList<CompressionLevelOption> Options => LevelOptions;

        public CompressionRule ToModel()
        {
            if (this.IsUnlimited)
                return new CompressionRule(long.MaxValue, this.Level);

            return new CompressionRule((long)Math.Round(this.MaxSizeMegabytes * BytesInMegabyte), this.Level);
        }
    }
}