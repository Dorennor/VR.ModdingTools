using System.Windows;
using System.Windows.Controls;

using UniversalBackupTool.ViewModel.ViewModels.VanillaPurge;

namespace UniversalBackupTool.UI.Views
{
    public partial class VanillaPurgePage : Page
    {
        private readonly VanillaPurgeViewModel viewModel;

        public VanillaPurgePage(VanillaPurgeViewModel viewModel)
        {
            this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));

            this.DataContext = this.viewModel;

            this.InitializeComponent();

            Loaded += this.OnLoaded;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            await this.viewModel.LoadCommand.ExecuteAsync(null);
        }
    }
}