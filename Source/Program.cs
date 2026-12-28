using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;

namespace SilverPalaceModManager
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("zh-CN");
                Thread.CurrentThread.CurrentUICulture = new CultureInfo("zh-CN");
            }
            catch { }

            var state = ModService.LoadState();

            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--apply") return HeadlessApply(state);
                if (cmd == "--list") return HeadlessList(state);
            }

            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.DispatcherUnhandledException += (s, e) =>
            {
                try
                {
                    File.WriteAllText(Path.Combine(ModService.ExeDir, "crash.log"), DateTime.Now + "\r\n" + e.Exception.ToString(), new UTF8Encoding(false));
                }
                catch { }
                MessageBox.Show("程序发生错误：\n\n" + e.Exception.Message, "白银之城 Mod 管理器", MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };
            var mw = new MainWindow(state);
            app.Run(mw.WpfWindow);
            return 0;
        }

        private static int HeadlessApply(AppState state)
        {
            var sb = new StringBuilder();
            try
            {
                var mods = ModService.ScanLibrary(state);
                var r = ModService.Apply(state, mods, null);
                if (r.Success)
                {
                    sb.AppendLine("OK");
                    sb.AppendLine("Deployed=" + r.Deployed);
                    sb.AppendLine("RemovedEntries=" + r.RemovedEntries);
                    sb.AppendLine("CopiedBytes=" + r.CopiedBytes);
                    sb.AppendLine("Seconds=" + r.Seconds.ToString("0.00"));
                    sb.AppendLine("Names=" + string.Join("|", r.DeployedNames.ToArray()));
                }
                else
                {
                    sb.AppendLine("ERROR: " + r.Error);
                }
                File.WriteAllText(Path.Combine(ModService.ExeDir, "apply.log"), sb.ToString(), new UTF8Encoding(false));
                return r.Success ? 0 : 1;
            }
            catch (Exception ex)
            {
                sb.AppendLine("ERROR: " + ex.ToString());
                File.WriteAllText(Path.Combine(ModService.ExeDir, "apply.log"), sb.ToString(), new UTF8Encoding(false));
                return 1;
            }
        }

        private static int HeadlessList(AppState state)
        {
            var sb = new StringBuilder();
            try
            {
                var mods = ModService.ScanLibrary(state);
                sb.AppendLine("GameRoot=" + state.GameRoot);
                sb.AppendLine("LibraryDir=" + state.LibraryDir);
                sb.AppendLine("Count=" + mods.Count);
                foreach (var m in mods)
                {
                    sb.AppendLine(string.Format("[{0}] {1} | {2} | {3} | {4} | preview={5}", m.IsEnabledMod ? "ON" : "OFF", m.Name, m.Group, m.TypeLabel, m.SizeText, m.PreviewPath));
                    sb.AppendLine("    Desc=" + m.Description);
                    sb.AppendLine("    Files=" + (m.FilesSummary ?? "").Replace("\n", " / "));
                }
                File.WriteAllText(Path.Combine(ModService.ExeDir, "list.log"), sb.ToString(), new UTF8Encoding(false));
                return 0;
            }
            catch (Exception ex)
            {
                sb.AppendLine("ERROR: " + ex.ToString());
                File.WriteAllText(Path.Combine(ModService.ExeDir, "list.log"), sb.ToString(), new UTF8Encoding(false));
                return 1;
            }
        }
    }
}