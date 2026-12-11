using System.Windows;
using System.Windows.Controls;

using UniversalBackupTool.ViewModel.ViewModels.Settings;

namespace UniversalBackupTool.UI.Views
{
    public partial class SettingsPage : Page
    {
        private readonly SettingsViewModel viewModel;

        public SettingsPage(SettingsViewModel viewModel)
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