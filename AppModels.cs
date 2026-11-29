using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;

namespace GlassDock
{
    public class DockItemConfig
    {
        public string Name { get; set; }
        public string LaunchPath { get; set; }
        public string Arguments { get; set; }
        public string ProcessMatch { get; set; }
        public string IconPath { get; set; }
        public string Kind { get; set; } // "app", "launchpad", "trash", "settings"
    }

    public class DockConfig
    {
        public bool HideWindowsTaskbar { get; set; }
        public bool ShowStageManager { get; set; }
        public bool EnableDynamicWallpaper { get; set; }
        public string CustomWallpaperPath { get; set; }
        public string OriginalWallpaper { get; set; }
        public bool EnableMacCursors { get; set; }
        public int StandByIdleMinutes { get; set; }
        public bool AutoHideDock { get; set; }
        public bool SmartDodgeWindows { get; set; }
        public bool HideOnFullscreen { get; set; }
        public bool MagnificationEnabled { get; set; }
        public bool ShowMiniClock { get; set; }
        public string ThemeMode { get; set; }
        public double BaseIconSize { get; set; }
        public double MaxIconSize { get; set; }
        public List<DockItemConfig> PinnedApps { get; set; }

        public DockConfig()
        {
            HideWindowsTaskbar = true;
            ShowStageManager = false;
            EnableDynamicWallpaper = true;
            CustomWallpaperPath = "";
            OriginalWallpaper = "";
            EnableMacCursors = false;
            StandByIdleMinutes = 5;
            AutoHideDock = false;
            SmartDodgeWindows = true;
            HideOnFullscreen = true;
            MagnificationEnabled = true;
            ShowMiniClock = true;
            ThemeMode = "dark_glass";
            BaseIconSize = 42.0;
            MaxIconSize = 58.0;
            PinnedApps = new List<DockItemConfig>();
        }
    }

    public class InstalledAppInfo
    {
        public string Name { get; set; }
        public string ShortcutPath { get; set; }
        public string TargetPath { get; set; }
        public string Arguments { get; set; }
        public string ProcessMatch { get; set; }
        public ImageSource Icon { get; set; }
    }

    public static class AppCatalog
    {
        public static string AppDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
        public static string ConfigPath { get { return Path.Combine(AppDir, "config.json"); } }

        public static DockConfig LoadOrCreateConfig()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string json = File.ReadAllText(ConfigPath);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    DockConfig cfg = ser.Deserialize<DockConfig>(json);
                    if (cfg != null)
                    {
                        if (cfg.PinnedApps == null) cfg.PinnedApps = new List<DockItemConfig>();
                        if (cfg.BaseIconSize < 30 || cfg.BaseIconSize > 72) cfg.BaseIconSize = 38;
                        if (cfg.MaxIconSize < cfg.BaseIconSize || cfg.MaxIconSize > 110) cfg.MaxIconSize = 54;
                        if (string.IsNullOrEmpty(cfg.ThemeMode)) cfg.ThemeMode = "dark_glass";
                        return cfg;
                    }
                }
            }
            catch { }

            DockConfig def = CreateDefaultConfig();
            SaveConfig(def);
            return def;
        }

        public static void SaveConfig(DockConfig cfg)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(cfg);
                File.WriteAllText(ConfigPath, json);
            }
            catch { }
        }

        private static DockConfig CreateDefaultConfig()
        {
            DockConfig cfg = new DockConfig();

            cfg.PinnedApps.Add(new DockItemConfig
            {
                Name = "Dosyalar",
                LaunchPath = "explorer.exe",
                ProcessMatch = "explorer",
                IconPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                Kind = "app"
            });

            List<InstalledAppInfo> installed = ScanStartMenuShortcuts(false);
            string[] preferredNames = new string[]
            {
                "Google Chrome",
                "Brave",
                "Antigravity",
                "Cursor",
                "Gemini",
                "GitHub Copilot",
                "Windows PowerShell",
                "Microsoft Edge"
            };

            foreach (string pref in preferredNames)
            {
                InstalledAppInfo match = installed.FirstOrDefault(delegate(InstalledAppInfo a)
                {
                    return string.Equals(a.Name, pref, StringComparison.OrdinalIgnoreCase);
                });
                if (match != null)
                {
                    cfg.PinnedApps.Add(new DockItemConfig
                    {
                        Name = match.Name,
                        LaunchPath = match.ShortcutPath,
                        Arguments = match.Arguments,
                        ProcessMatch = match.ProcessMatch,
                        IconPath = !string.IsNullOrEmpty(match.TargetPath) ? match.TargetPath : match.ShortcutPath,
                        Kind = "app"
                    });
                }
            }

            return cfg;
        }

        public static List<InstalledAppInfo> ScanStartMenuShortcuts(bool loadIcons)
        {
            Dictionary<string, InstalledAppInfo> map = new Dictionary<string, InstalledAppInfo>(StringComparer.OrdinalIgnoreCase);
            string[] roots = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs")
            };

            string[] ignoreWords = new string[]
            {
                "uninstall", "kaldır", "kaldir", "help", "yardım", "yardim",
                "manual", "kılavuz", "kilavuz", "readme", "website", "documentation",
                "docs", "license", "release notes"
            };

            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                List<string> lnks = new List<string>();
                SafeCollectLnkFiles(root, lnks);

                foreach (string lnk in lnks)
                {
                    string name = Path.GetFileNameWithoutExtension(lnk);
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    string lower = name.ToLowerInvariant();
                    bool skip = false;
                    foreach (string w in ignoreWords)
                    {
                        if (lower.Contains(w)) { skip = true; break; }
                    }
                    if (skip) continue;
                    if (map.ContainsKey(name)) continue;

                    string target = null;
                    string args = null;
                    ResolveShortcut(lnk, out target, out args);

                    if (!string.IsNullOrEmpty(target))
                    {
                        string ext = Path.GetExtension(target).ToLowerInvariant();
                        if (ext == ".url" || ext == ".chm" || ext == ".txt" || ext == ".html" || ext == ".pdf")
                        {
                            continue;
                        }
                    }

                    string procMatch = "";
                    if (!string.IsNullOrEmpty(target))
                    {
                        procMatch = Path.GetFileNameWithoutExtension(target).ToLowerInvariant();
                    }

                    InstalledAppInfo info = new InstalledAppInfo
                    {
                        Name = name,
                        ShortcutPath = lnk,
                        TargetPath = target,
                        Arguments = args,
                        ProcessMatch = procMatch
                    };

                    if (loadIcons)
                    {
                        string iconSrc = (!string.IsNullOrEmpty(target) && File.Exists(target)) ? target : lnk;
                        info.Icon = NativeMethods.ExtractHighResIcon(iconSrc);
                    }

                    map[name] = info;
                }
            }

            return map.Values.OrderBy(delegate(InstalledAppInfo a) { return a.Name; }).ToList();
        }

        private static void SafeCollectLnkFiles(string dir, List<string> results)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.lnk"))
                {
                    results.Add(f);
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    SafeCollectLnkFiles(sub, results);
                }
            }
            catch { }
        }

        public static void ResolveShortcut(string lnkPath, out string targetPath, out string arguments)
        {
            targetPath = null;
            arguments = null;
            object shell = null;
            object shortcut = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                if (shortcut != null)
                {
                    Type scType = shortcut.GetType();
                    targetPath = scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
                    arguments = scType.InvokeMember("Arguments", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
                }
            }
            catch { }
            finally
            {
                if (shortcut != null) try { Marshal.ReleaseComObject(shortcut); } catch { }
                if (shell != null) try { Marshal.ReleaseComObject(shell); } catch { }
            }
        }

        public static string GetStartupShortcutPath()
        {
            string startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            return Path.Combine(startupDir, "GlassDock.lnk");
        }

        public static bool IsStartupEnabled()
        {
            return File.Exists(GetStartupShortcutPath());
        }

        public static void SetStartupEnabled(bool enable)
        {
            string lnkPath = GetStartupShortcutPath();
            if (!enable)
            {
                if (File.Exists(lnkPath))
                {
                    try { File.Delete(lnkPath); } catch { }
                }
                return;
            }

            object shell = null;
            object shortcut = null;
            try
            {
                string psScript = Path.Combine(AppDir, "GlassDock.ps1");
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { "powershell.exe" });
                scType.InvokeMember("Arguments", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { string.Format("-WindowStyle Hidden -STA -ExecutionPolicy Bypass -File \"{0}\"", psScript) });
                scType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { AppDir });
                scType.InvokeMember("WindowStyle", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { 7 }); // Minimized
                scType.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { "GlassDock - Modern Apple tarzı Dock" });
                scType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, shortcut, null);
            }
            catch { }
            finally
            {
                if (shortcut != null) try { Marshal.ReleaseComObject(shortcut); } catch { }
                if (shell != null) try { Marshal.ReleaseComObject(shell); } catch { }
            }
        }

        public static DockItemConfig CreateItemFromDroppedPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            if (Directory.Exists(path))
            {
                string folderName = Path.GetFileName(path.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(folderName)) folderName = path;
                return new DockItemConfig
                {
                    Name = folderName,
                    LaunchPath = path,
                    ProcessMatch = "",
                    IconPath = path,
                    Kind = "app"
                };
            }
            if (File.Exists(path))
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                string name = Path.GetFileNameWithoutExtension(path);
                if (ext == ".lnk")
                {
                    string target, args;
                    ResolveShortcut(path, out target, out args);
                    string proc = (!string.IsNullOrEmpty(target)) ? Path.GetFileNameWithoutExtension(target).ToLowerInvariant() : "";
                    return new DockItemConfig
                    {
                        Name = name,
                        LaunchPath = path,
                        Arguments = args,
                        ProcessMatch = proc,
                        IconPath = (!string.IsNullOrEmpty(target) && File.Exists(target)) ? target : path,
                        Kind = "app"
                    };
                }
                else
                {
                    string proc = (ext == ".exe") ? name.ToLowerInvariant() : "";
                    return new DockItemConfig
                    {
                        Name = name,
                        LaunchPath = path,
                        ProcessMatch = proc,
                        IconPath = path,
                        Kind = "app"
                    };
                }
            }
            return null;
        }

        public static void LaunchItem(string path, string arguments)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = path;
                // Do not double-pass arguments to .lnk shortcuts (ShellExecute uses the shortcut's own arguments)
                bool isShortcut = path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
                if (!isShortcut && !string.IsNullOrEmpty(arguments))
                {
                    psi.Arguments = arguments;
                }
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }
    }
}
