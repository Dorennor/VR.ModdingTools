using System.ComponentModel;
using System.Windows;

using UniversalBackupTool.UI.Helpers;
using UniversalBackupTool.UI.Views;
using UniversalBackupTool.ViewModel.ViewModels.Main;

using Wpf.Ui.Abstractions;
using Wpf.Ui.Controls;

namespace UniversalBackupTool.UI
{
    public partial class MainWindow : FluentWindow
    {
        private readonly MainViewModel viewModel;

        public MainWindow(MainViewModel viewModel, INavigationViewPageProvider pageProvider)
        {
            this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            ArgumentNullException.ThrowIfNull(pageProvider);

            this.DataContext = this.viewModel;

            this.InitializeComponent();

            this.RootNavigation.SetPageProviderService(pageProvider);

            this.FitInitialSizeToScreen();

            Loaded += this.OnLoaded;
            SizeChanged += (_, e) => this.UpdateNavigationPane(e.NewSize.Width);
            this.RootNavigation.SizeChanged += (_, _) => this.ApplyOutputHeight();
            Closing += this.OnClosing;
            this.viewModel.CloseRequested += (_, _) => this.Dispatcher.BeginInvoke(this.Close);
            this.viewModel.PropertyChanged += this.OnViewModelPropertyChanged;

            // Pages must end right above the docked Output/status bar instead of being covered by it.
            this.BottomDock.SizeChanged += (_, _) => this.UpdatePageAreaMargin();
            this.RootNavigation.Loaded += (_, _) => this.UpdatePageAreaMargin();
        }

        /// <summary>
        /// Shrinks only the page presenter. NavigationView.FrameMargin cannot be used: WPF-UI applies it to the container
        /// that also holds ContentOverlay, which would push the dock up by its own height.
        /// </summary>
        private void UpdatePageAreaMargin()
        {
            this.pagePresenter ??= FindVisualChild<NavigationViewContentPresenter>(this.RootNavigation);

            if (this.pagePresenter is not null)
                this.pagePresenter.Margin = new Thickness(0, 0, 0, this.BottomDock.ActualHeight);
        }

        private NavigationViewContentPresenter? pagePresenter;

        private static T? FindVisualChild<T>(DependencyObject root) where T : DependencyObject
        {
            for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); index++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, index);

                if (child is T match)
                    return match;

                var nested = FindVisualChild<T>(child);

                if (nested is not null)
                    return nested;
            }

            return null;
        }

        /// <summary>The XAML size is the preferred one; a small or heavily scaled display must still show the whole window.</summary>
        private void FitInitialSizeToScreen()
        {
            var workArea = SystemParameters.WorkArea;

            this.Width = Math.Min(this.Width, workArea.Width * MaxInitialScreenShare);
            this.Height = Math.Min(this.Height, workArea.Height * MaxInitialScreenShare);
        }

        /// <summary>Below this width the navigation pane shrinks to icons, whose names are then shown as tooltips.</summary>
        private void UpdateNavigationPane(double windowWidth)
        {
            var isOpen = windowWidth >= MinWidthForOpenPane;

            this.RootNavigation.IsPaneOpen = isOpen;

            foreach (var item in this.RootNavigation.MenuItems.Cast<object>().Concat(this.RootNavigation.FooterMenuItems.Cast<object>()).OfType<DependencyObject>())
                System.Windows.Controls.ToolTipService.SetIsEnabled(item, !isOpen);
        }

        private const double MaxInitialScreenShare = 0.95;
        private const double MinWidthForOpenPane = 1100;
        private const double MinOutputHeight = 90;
        private const double MinPageHeight = 220;

        /// <summary>Output resize grip and status bar, which stay around the Output panel.</summary>
        private const double BottomDockChromeHeight = 34;

        /// <summary>The height the user chose; the panel is shown smaller while the window is too short for it.</summary>
        private double outputHeight = 170;

        private double MaxOutputHeight => Math.Max(MinOutputHeight, this.RootNavigation.ActualHeight - MinPageHeight - BottomDockChromeHeight);

        private void ApplyOutputHeight()
        {
            this.OutputPanel.Height = Math.Min(this.outputHeight, this.MaxOutputHeight);
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.IsOutputVisible))
                this.UpdateOutputVisibility();
        }

        /// <summary>
        /// Hides the Output tool window (the status bar stays) and restores the height the user dragged it to.
        /// </summary>
        private void UpdateOutputVisibility()
        {
            var visibility = Visibility.Collapsed;

            if (this.viewModel.IsOutputVisible)
                visibility = Visibility.Visible;

            this.OutputPanel.Visibility = visibility;
            this.OutputResizeGrip.Visibility = visibility;
            this.ApplyOutputHeight();
        }

        private void OnOutputResizeGripDragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
        {
            this.outputHeight = Math.Clamp(this.OutputPanel.Height - e.VerticalChange, MinOutputHeight, this.MaxOutputHeight);
            this.ApplyOutputHeight();
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            this.RootNavigation.Navigate(typeof(DashboardPage));

            await this.viewModel.InitializeCommand.ExecuteAsync(null);
        }

        private void OnClosing(object? sender, CancelEventArgs e)
        {
            // A running backup/restore/purge is cancelled first so it can clean up its temporary files.
            if (!this.viewModel.TryPrepareClose())
                e.Cancel = true;
        }

        private void OnCopyAllOutputClick(object sender, RoutedEventArgs e)
        {
            OutputListBehavior.CopyToClipboard(this.viewModel.OutputEntries);
        }

        private void OnOpenLogsFolderClick(object sender, RoutedEventArgs e)
        {
            var folder = this.viewModel.LogsDirectory;
            System.IO.Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
    }
}