using UniversalBackupTool.Interface.Interfaces.Appearance;
using UniversalBackupTool.Model.Models.Settings;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeThemeService : IThemeService
    {
        public List<AppTheme> Applied { get; } = [];

        public void Apply(AppTheme theme) => this.Applied.Add(theme);
    }
}