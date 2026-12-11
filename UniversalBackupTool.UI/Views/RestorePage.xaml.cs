using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using UniversalBackupTool.ViewModel.ViewModels.Restore;

namespace UniversalBackupTool.UI.Views
{
    public partial class RestorePage : Page
    {
        private readonly RestoreViewModel viewModel;

        public RestorePage(RestoreViewModel viewModel)
        {
            this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));

            this.DataContext = this.viewModel;

            this.InitializeComponent();

            Loaded += this.OnLoaded;
            this.viewModel.PropertyChanged += this.OnViewModelPropertyChanged;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            await this.viewModel.LoadCommand.ExecuteAsync(null);
        }

        /// <summary>
        /// The options open below the list, which can be longer than the window: without this a click on
        /// "Restore from this" could seem to do nothing.
        /// </summary>
        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(RestoreViewModel.RestoreFolderPath) && this.viewModel.RestoreFolderPath is not null)
                this.Dispatcher.InvokeAsync(() => this.RestoreOptionsPanel.BringIntoView(), DispatcherPriority.Loaded);
        }
    }
}