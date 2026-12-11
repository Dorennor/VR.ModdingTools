using UniversalBackupTool.Interface.Interfaces.Backups;
using UniversalBackupTool.Service.Services.Backups;

namespace UniversalBackupTool.Tests
{
    [TestFixture]
    public class IgnorePatternMatcherTests
    {
        private static IIgnoreFilter Create(params string[] patterns) => new IgnorePatternMatcher().Create(patterns);

        [Test]
        public void Wildcard_MatchesExtensionAtAnyDepth()
        {
            var filter = Create("*.log");

            Assert.Multiple(() =>
            {
                Assert.That(filter.IsIgnored("a.log"), Is.True);
                Assert.That(filter.IsIgnored("x/y/a.log"), Is.True);
                Assert.That(filter.IsIgnored("a.txt"), Is.False);
            });
        }

        [Test]
        public void FolderPattern_IgnoresEverythingInside()
        {
            var filter = Create("cache/");

            Assert.Multiple(() =>
            {
                Assert.That(filter.IsIgnored("cache/a.bin"), Is.True);
                Assert.That(filter.IsIgnored("mod/cache/a.bin"), Is.True);
                Assert.That(filter.IsIgnored("mycache/a.bin"), Is.False);
            });
        }

        [Test]
        public void PatternWithSlash_IsAnchoredToRoot()
        {
            var filter = Create("logs/*.txt");

            Assert.Multiple(() =>
            {
                Assert.That(filter.IsIgnored("logs/a.txt"), Is.True);
                Assert.That(filter.IsIgnored("other/logs/a.txt"), Is.False);
            });
        }

        [Test]
        public void CommentsAndBlankLines_AreIgnored()
        {
            var filter = Create("# comment", "", "   ");

            Assert.That(filter.IsIgnored("# comment"), Is.False);
        }

        [Test]
        public void Matching_IsCaseInsensitiveAndAcceptsBackslashes()
        {
            var filter = Create("*.LOG");

            Assert.Multiple(() =>
            {
                Assert.That(filter.IsIgnored("A.log"), Is.True);
                Assert.That(filter.IsIgnored(@"dir\a.log"), Is.True);
            });
        }
    }
}