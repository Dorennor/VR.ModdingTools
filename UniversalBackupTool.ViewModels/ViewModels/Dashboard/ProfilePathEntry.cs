namespace UniversalBackupTool.ViewModel.ViewModels.Dashboard
{
    public record ProfilePathEntry(Guid ProfileId, string GameName, ProfilePathKind Kind, string Path)
    {
        public string KindLabel
        {
            get
            {
                switch (this.Kind)
                {
                    case ProfilePathKind.VortexStaging:
                        return "Vortex staging";

                    case ProfilePathKind.GameRoot:
                        return "Game root";

                    default:
                        return "Custom path";
                }
            }
        }

        public string Display => $"{this.GameName} - {this.KindLabel}: {this.Path}";
    }
}