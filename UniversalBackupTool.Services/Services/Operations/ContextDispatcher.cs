namespace UniversalBackupTool.Service.Services.Operations
{
    internal class ContextDispatcher
    {
        private readonly SynchronizationContext? context;

        public ContextDispatcher(SynchronizationContext? context)
        {
            this.context = context;
        }

        public void Dispatch(Action action)
        {
            if (this.context is null || SynchronizationContext.Current == this.context)
                action();
            else
                this.context.Post(_ => action(), null);
        }
    }
}