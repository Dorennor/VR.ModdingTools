using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace UniversalBackupTool.UI.Helpers
{
    /// <summary>
    /// Output-window behaviour for a ListBox: follows new lines while scrolled to the bottom (like the Visual Studio
    /// Output window) and copies the selected lines with Ctrl+C.
    /// </summary>
    public static class OutputListBehavior
    {
        public static readonly DependencyProperty IsEnabledProperty =
            DependencyProperty.RegisterAttached("IsEnabled", typeof(bool), typeof(OutputListBehavior), new PropertyMetadata(false, OnIsEnabledChanged));

        private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached("State", typeof(OutputListState), typeof(OutputListBehavior));

        public static bool GetIsEnabled(DependencyObject obj) => (bool)obj.GetValue(IsEnabledProperty);

        public static void SetIsEnabled(DependencyObject obj, bool value) => obj.SetValue(IsEnabledProperty, value);

        /// <summary>
        /// Copies the given lines to the clipboard, one per line.
        /// </summary>
        public static void CopyToClipboard(IEnumerable<object> items)
        {
            var text = string.Join(Environment.NewLine, items.Select(item => item?.ToString()));

            if (text.Length > 0)
                Clipboard.SetText(text);
        }

        private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not ListBox listBox || !(bool)e.NewValue || listBox.GetValue(StateProperty) is not null)
                return;

            var state = new OutputListState(listBox);
            listBox.SetValue(StateProperty, state);

            listBox.CommandBindings.Add(new CommandBinding(
                ApplicationCommands.Copy,
                (_, _) => CopyToClipboard(listBox.SelectedItems.Cast<object>().OrderBy(listBox.Items.IndexOf)),
                (_, args) => args.CanExecute = listBox.SelectedItems.Count > 0));
        }
    }
}