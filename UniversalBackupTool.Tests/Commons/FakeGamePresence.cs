using UniversalBackupTool.Interface.Interfaces.Profiles;
using UniversalBackupTool.Model.Models.Profiles;

namespace UniversalBackupTool.Tests.Commons
{
    /// <summary>
    /// Every game has everything, for tests that are not about installed games.
    /// </summary>
    internal class FakeGamePresence : IGamePresenceService
    {
        public GamePresence CheckFoldersExist(BackupProfile profile) => GamePresence.Unknown(profile.Id);

        public Task<IReadOnlyList<GamePresence>> CheckAsync(IReadOnlyCollection<BackupProfile> profiles) =>
            Task.FromResult<IReadOnlyList<GamePresence>>([.. profiles.Select(profile => GamePresence.Unknown(profile.Id))]);
    }
}