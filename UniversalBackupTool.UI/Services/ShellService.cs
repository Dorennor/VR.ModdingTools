using System.Diagnostics;
using System.IO;
using System.Windows;

using UniversalBackupTool.Interface.Interfaces.Shell;

namespace UniversalBackupTool.UI.Services
{
    public class ShellService : IShellService
    {
        public void OpenFolder(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);

            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }

        public void RestartApplication()
        {
            var executable = Environment.ProcessPath ?? throw new InvalidOperationException("The application path is unknown.");

            Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true });
            Application.Current.Shutdown();
        }
    }
}