using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace WindowsDesktopEnhance.Setup
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            SetupLocalization.InitSystemLanguage();

            bool isUninstall = false;
            bool isSilentUpdate = false;
            string updateTargetDir = null;

            if (e.Args != null)
            {
                for (int i = 0; i < e.Args.Length; i++)
                {
                    if (string.Equals(e.Args[i], "--uninstall", StringComparison.OrdinalIgnoreCase))
                    {
                        isUninstall = true;
                        break;
                    }
                    if (string.Equals(e.Args[i], "--update", StringComparison.OrdinalIgnoreCase))
                    {
                        isSilentUpdate = true;
                        if (i + 1 < e.Args.Length && !e.Args[i + 1].StartsWith("-", StringComparison.Ordinal))
                        {
                            updateTargetDir = e.Args[i + 1];
                        }
                    }
                }
            }

            if (isUninstall)
            {
                RunUninstall();
                Shutdown();
                return;
            }

            if (isSilentUpdate)
            {
                RunSilentUpdate(updateTargetDir);
                Shutdown();
                return;
            }

            SetupWindow win = new SetupWindow();
            MainWindow = win;
            win.Show();
        }

        private static void RunSilentUpdate(string targetDirArg)
        {
            try
            {
                string installDir = targetDirArg;
                const string uninstallPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WindowsDesktopEnhance";

                if (string.IsNullOrEmpty(installDir))
                {
                    using (RegistryKey uKey = Registry.CurrentUser.OpenSubKey(uninstallPath, false))
                    {
                        if (uKey != null)
                        {
                            object loc = uKey.GetValue("InstallLocation");
                            if (loc != null) installDir = loc.ToString();
                        }
                    }
                }

                if (string.IsNullOrEmpty(installDir))
                {
                    installDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "Programs",
                        "Windows Desktop Enhance");
                }

                // Wait briefly for the main process to exit cleanly, then ensure terminated
                for (int attempt = 0; attempt < 15; attempt++)
                {
                    Process[] running = Process.GetProcessesByName("Windows Desktop Enhance");
                    if (running.Length == 0) break;
                    if (attempt >= 8)
                    {
                        for (int i = 0; i < running.Length; i++)
                        {
                            try { running[i].Kill(); } catch { }
                        }
                    }
                    Thread.Sleep(250);
                }

                Directory.CreateDirectory(installDir);
                string exePath = Path.Combine(installDir, "Windows Desktop Enhance.exe");

                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream payload = asm.GetManifestResourceStream("Payload.AppExe"))
                {
                    if (payload == null) return;
                    using (FileStream fs = new FileStream(exePath, FileMode.Create, FileAccess.Write))
                    {
                        payload.CopyTo(fs);
                    }
                }

                string uninstallerPath = Path.Combine(installDir, "Uninstall.exe");
                try { File.Copy(asm.Location, uninstallerPath, true); } catch { }

                Version asmVer = asm.GetName().Version;
                string displayVer = asmVer != null ? asmVer.ToString(3) : "1.0.0";
                using (RegistryKey uKey = Registry.CurrentUser.CreateSubKey(uninstallPath))
                {
                    if (uKey != null)
                    {
                        uKey.SetValue("DisplayName", "Windows Desktop Enhance");
                        uKey.SetValue("DisplayVersion", displayVer);
                        uKey.SetValue("InstallLocation", installDir);
                        uKey.SetValue("DisplayIcon", exePath);
                        uKey.SetValue("UninstallString", string.Format("\"{0}\" --uninstall", uninstallerPath));
                    }
                }

                Process.Start(exePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, SetupLocalization.T("Title"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static void RunUninstall()
        {
            MessageBoxResult res = MessageBox.Show(
                SetupLocalization.T("UninstallConfirm"),
                SetupLocalization.T("UninstallTitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (res != MessageBoxResult.Yes) return;

            try
            {
                Process[] procs = Process.GetProcessesByName("Windows Desktop Enhance");
                for (int i = 0; i < procs.Length; i++)
                {
                    try { procs[i].Kill(); } catch { }
                }

                // Remove startup registry entry
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (runKey != null)
                    {
                        if (runKey.GetValue("Windows Desktop Enhance") != null)
                            runKey.DeleteValue("Windows Desktop Enhance", false);
                        if (runKey.GetValue("DesktopRightAlign") != null)
                            runKey.DeleteValue("DesktopRightAlign", false);
                    }
                }

                // Read install location and remove uninstall key
                string installDir = null;
                const string uninstallPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WindowsDesktopEnhance";
                using (RegistryKey uKey = Registry.CurrentUser.OpenSubKey(uninstallPath, false))
                {
                    if (uKey != null)
                    {
                        object loc = uKey.GetValue("InstallLocation");
                        if (loc != null) installDir = loc.ToString();
                    }
                }
                Registry.CurrentUser.DeleteSubKeyTree(uninstallPath, false);

                // Delete Desktop & Start Menu shortcuts
                string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Windows Desktop Enhance.lnk");
                if (File.Exists(desktopLnk)) File.Delete(desktopLnk);

                string startMenuLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Windows Desktop Enhance.lnk");
                if (File.Exists(startMenuLnk)) File.Delete(startMenuLnk);

                // Delete installed exe and schedule directory cleanup
                if (!string.IsNullOrEmpty(installDir) && Directory.Exists(installDir))
                {
                    string exePath = Path.Combine(installDir, "Windows Desktop Enhance.exe");
                    if (File.Exists(exePath)) File.Delete(exePath);

                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe",
                        string.Format("/C timeout /T 2 /NOBREAK > NUL & rmdir /S /Q \"{0}\"", installDir));
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    Process.Start(psi);
                }

                MessageBox.Show(SetupLocalization.T("UninstallDone"), SetupLocalization.T("UninstallTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, SetupLocalization.T("UninstallTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
