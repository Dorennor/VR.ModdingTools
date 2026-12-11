using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace UniversalBackupTool.UI.Helpers
{
    internal class OutputListState
    {
        private readonly ListBox listBox;
        private ScrollViewer? scrollViewer;
        private INotifyCollectionChanged? collection;

        public OutputListState(ListBox listBox)
        {
            this.listBox = listBox;
            this.listBox.Loaded += (_, _) => this.Attach();
            this.Attach();
        }

        private void Attach()
        {
            this.scrollViewer ??= FindScrollViewer(this.listBox);

            if (this.collection is not null)
                return;

            this.collection = this.listBox.Items;
            this.collection.CollectionChanged += this.OnCollectionChanged;
        }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Add)
                return;

            this.scrollViewer ??= FindScrollViewer(this.listBox);

            // Only follow the output while the user has not scrolled up to read older lines.
            var atBottom = this.scrollViewer is null || this.scrollViewer.VerticalOffset >= this.scrollViewer.ScrollableHeight - 1;

            if (atBottom)
                this.listBox.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => this.scrollViewer?.ScrollToEnd());
        }

        private static ScrollViewer? FindScrollViewer(DependencyObject root)
        {
            if (root is ScrollViewer viewer)
                return viewer;

            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            {
                var found = FindScrollViewer(VisualTreeHelper.GetChild(root, index));

                if (found is not null)
                    return found;
            }

            return null;
        }
    }
}