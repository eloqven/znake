using System;
using System.IO;
using System.Windows.Forms;

namespace Znake.ControlPanel
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string dataRoot = AppSettings.DefaultDataRoot();
            AppSettings settings = AppSettings.Load(dataRoot);
            ThemePalette palette = ThemePalette.For(
                String.Equals(settings.Theme, "light", StringComparison.OrdinalIgnoreCase)
                    ? ThemeMode.Light : ThemeMode.Dark);

            using (var form = new MainForm(dataRoot, settings, palette))
                Application.Run(form);
        }

        internal static string FindNewerBuild(string directory, DateTime runningBuildUtc)
        {
            string newest = null;
            try
            {
                foreach (string path in Directory.EnumerateFiles(directory, "ZnakeControlPanel*.exe"))
                {
                    string file = Path.GetFileName(path);
                    if (!String.Equals(file, "ZnakeControlPanel.exe", StringComparison.OrdinalIgnoreCase) &&
                        !(file.StartsWith("ZnakeControlPanel.update-", StringComparison.OrdinalIgnoreCase) &&
                          String.Equals(Path.GetExtension(file), ".exe", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    DateTime builtUtc = File.GetLastWriteTimeUtc(path);
                    if (builtUtc <= runningBuildUtc) continue;
                    runningBuildUtc = builtUtc;
                    newest = path;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return newest;
        }
    }
}
