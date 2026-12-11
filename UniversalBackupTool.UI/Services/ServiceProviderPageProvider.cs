using Wpf.Ui.Abstractions;

namespace UniversalBackupTool.UI.Services
{
    /// <summary>
    /// Lets NavigationView create pages through the DI container so they receive their ViewModels.
    /// </summary>
    public class ServiceProviderPageProvider : INavigationViewPageProvider
    {
        private readonly IServiceProvider serviceProvider;

        public ServiceProviderPageProvider(IServiceProvider serviceProvider)
        {
            this.serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        }

        public object? GetPage(Type pageType)
        {
            return this.serviceProvider.GetService(pageType);
        }
    }
}