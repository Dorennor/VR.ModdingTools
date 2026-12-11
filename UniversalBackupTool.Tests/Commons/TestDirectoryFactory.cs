namespace UniversalBackupTool.Tests.Commons
{
    internal static class TestDirectoryFactory
    {
        public static string CreateTemporaryDirectory()
        {
            var path = Path.Combine(Path.GetTempPath(), $"ubt-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);

            return path;
        }
    }
}