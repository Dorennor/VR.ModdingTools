using UniversalBackupTool.Interface.Interfaces.Vortex;

namespace UniversalBackupTool.Tests.Commons
{
    internal class FakeVortexProcess : IVortexProcessService
    {
        public bool IsRunning { get; set; }

        public bool IsVortexRunning() => this.IsRunning;
    }
}