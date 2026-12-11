using System.Windows;
using System.Windows.Controls;

using UniversalBackupTool.ViewModel.ViewModels.Dashboard;

namespace UniversalBackupTool.UI.Views
{
    public partial class DashboardPage : Page
    {
        private readonly DashboardViewModel viewModel;

        public DashboardPage(DashboardViewModel viewModel)
        {
            this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));

            this.DataContext = this.viewModel;

            this.InitializeComponent();

            Loaded += this.OnLoaded;

            // The editor sits at the top of the page while the Edit buttons are on the profile cards further down.
            this.viewModel.EditorOpened += (_, _) => this.PageScrollViewer.ScrollToTop();
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            await this.viewModel.LoadCommand.ExecuteAsync(null);
        }
    }
}