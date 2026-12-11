using UniversalBackupTool.Interface.Interfaces.Profiles;
using UniversalBackupTool.Model.Models.Profiles;

namespace UniversalBackupTool.Tests.Commons
{
    /// <summary>
    /// A leftover folder: it exists, but the full check, which takes a while, says the game is gone.
    /// </summary>
    internal class SlowLeftoverPresence : IGamePresenceService
    {
        private readonly Task gate;

        public SlowLeftoverPresence(Task gate)
        {
            this.gate = gate;
        }

        public GamePresence CheckFoldersExist(BackupProfile profile) => new(profile.Id, true, true, false, false);

        public async Task<IReadOnlyList<GamePresence>> CheckAsync(IReadOnlyCollection<BackupProfile> profiles)
        {
            await this.gate;

            return [.. profiles.Select(profile => new GamePresence(profile.Id, false, false, false, false))];
        }
    }
}