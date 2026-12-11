using System.Windows;

using Wpf.Ui.Controls;

namespace UniversalBackupTool.UI.Views
{
    /// <summary>
    /// Modal Yes/No question in the application's own style, used instead of the system message box.
    /// </summary>
    public partial class ConfirmationWindow : FluentWindow
    {
        private const double MaxScreenHeightShare = 0.8;

        public ConfirmationWindow(string title, string message)
        {
            this.InitializeComponent();

            this.Title = title;
            this.HeadingText.Text = title;
            this.MessageText.Text = message;
            this.MaxHeight = SystemParameters.WorkArea.Height * MaxScreenHeightShare;

            Loaded += (_, _) => this.NoButton.Focus();
        }

        private void OnYesClick(object sender, RoutedEventArgs e)
        {
            this.DialogResult = true;
        }
    }
}