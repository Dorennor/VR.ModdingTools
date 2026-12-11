namespace UniversalBackupTool.Model.Models.Backups
{
    public record BackupProgress(string Phase, string? CurrentItem, long BytesProcessed, long TotalBytes, int FilesProcessed, int TotalFiles)
    {
        public double Fraction
        {
            get
            {
                if (this.TotalBytes > 0)
                    return Math.Clamp((double)this.BytesProcessed / this.TotalBytes, 0, 1);

                if (this.TotalFiles > 0)
                    return Math.Clamp((double)this.FilesProcessed / this.TotalFiles, 0, 1);

                return 0;
            }
        }
    }
}