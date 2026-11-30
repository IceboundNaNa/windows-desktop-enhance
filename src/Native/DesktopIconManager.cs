using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;
using DesktopRightAlign.Models;

namespace DesktopRightAlign.Native
{
    public class DesktopIconManager
    {
        private static readonly object _shellSyncLock = new object();

        private class DesktopItemEntry
        {
            public IntPtr Pidl;
            public DesktopIconInfo Info;
        }

        private class DesktopComSession : IDisposable
        {
            public IShellWindows ShellWindows;
            public object DesktopDispatch;
            public IShellBrowser ShellBrowser;
            public IShellView ShellView;
            public IFolderView FolderView;
            public IFolderView2 FolderView2;
            public IShellFolder ShellFolder;
            public IShellFolder2 ShellFolder2;
            public IntPtr DefViewHwnd;
            public IntPtr ListViewHwnd;

            public void Dispose()
            {
                ReleaseCom(ref ShellFolder2);
                ReleaseCom(ref ShellFolder);
                ReleaseCom(ref FolderView2);
                ReleaseCom(ref FolderView);
                ReleaseCom(ref ShellView);
                ReleaseCom(ref ShellBrowser);
                ReleaseCom(ref DesktopDispatch);
                ReleaseCom(ref ShellWindows);
            }

            private static void ReleaseCom<T>(ref T comObj) where T : class
            {
                if (comObj != null && Marshal.IsComObject(comObj))
                {
                    try
                    {
                        Marshal.ReleaseComObject(comObj);
                    }
                    catch
                    {
                    }
                }
                comObj = null;
            }
        }

        private DesktopComSession OpenSession()
        {
            DesktopComSession session = new DesktopComSession();
            try
            {
                Type shellWindowsType = Type.GetTypeFromCLSID(ShellGuids.CLSID_ShellWindows);
                if (shellWindowsType == null)
                {
                    throw new InvalidOperationException("无法获取 ShellWindows COM 类。");
                }

                session.ShellWindows = (IShellWindows)Activator.CreateInstance(shellWindowsType);
                object empty = Type.Missing;
                int desktopHwnd;
                session.DesktopDispatch = session.ShellWindows.FindWindowSW(
                    ref empty,
                    ref empty,
                    ShellConstants.SWC_DESKTOP,
                    out desktopHwnd,
                    ShellConstants.SWFO_NEEDDISPATCH);

                if (session.DesktopDispatch == null)
                {
                    throw new InvalidOperationException("无法连接到 Windows 桌面 Shell 视图（explorer.exe 可能未运行）。");
                }

                IServiceProvider serviceProvider = (IServiceProvider)session.DesktopDispatch;
                Guid sid = ShellGuids.SID_STopLevelBrowser;
                Guid iidBrowser = ShellGuids.IID_IShellBrowser;
                object browserObj;
                int hr = serviceProvider.QueryService(ref sid, ref iidBrowser, out browserObj);
                if (hr < 0 || browserObj == null)
                {
                    Marshal.ThrowExceptionForHR(hr);
                }

                session.ShellBrowser = (IShellBrowser)browserObj;
                hr = session.ShellBrowser.QueryActiveShellView(out session.ShellView);
                if (hr < 0 || session.ShellView == null)
                {
                    Marshal.ThrowExceptionForHR(hr);
                }

                session.ShellView.GetWindow(out session.DefViewHwnd);
                if (session.DefViewHwnd == IntPtr.Zero)
                {
                    IntPtr browserHwnd;
                    if (session.ShellBrowser.GetWindow(out browserHwnd) == 0 && browserHwnd != IntPtr.Zero)
                    {
                        session.DefViewHwnd = Win32Interop.FindWindowEx(browserHwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                    }
                    if (session.DefViewHwnd == IntPtr.Zero && desktopHwnd != 0)
                    {
                        session.DefViewHwnd = Win32Interop.FindWindowEx(new IntPtr(desktopHwnd), IntPtr.Zero, "SHELLDLL_DefView", null);
                    }
                }
                if (session.DefViewHwnd != IntPtr.Zero)
                {
                    session.ListViewHwnd = Win32Interop.FindWindowEx(session.DefViewHwnd, IntPtr.Zero, "SysListView32", null);
                    if (session.ListViewHwnd == IntPtr.Zero)
                    {
                        session.ListViewHwnd = session.DefViewHwnd;
                    }
                }

                session.FolderView = (IFolderView)session.ShellView;
                session.FolderView2 = session.ShellView as IFolderView2;

                Guid iidFolder = ShellGuids.IID_IShellFolder;
                object folderObj;
                hr = session.FolderView.GetFolder(ref iidFolder, out folderObj);
                if (hr < 0 || folderObj == null)
                {
                    Marshal.ThrowExceptionForHR(hr);
                }

                session.ShellFolder = (IShellFolder)folderObj;
                session.ShellFolder2 = folderObj as IShellFolder2;
                return session;
            }
            catch
            {
                session.Dispose();
                throw;
            }
        }

        public DesktopEnvironmentInfo GetEnvironmentInfo()
        {
            lock (_shellSyncLock)
            {
                using (DesktopComSession session = OpenSession())
                {
                    return ReadEnvironmentInfo(session);
                }
            }
        }

        private DesktopEnvironmentInfo ReadEnvironmentInfo(DesktopComSession session)
        {
            RECT rcMonitor;
            RECT workArea;
            Win32Interop.GetPrimaryDesktopMonitorInfo(session.ListViewHwnd, out rcMonitor, out workArea);
            uint dpiX;
            uint dpiY;
            Win32Interop.GetDesktopDpi(session.ListViewHwnd, out dpiX, out dpiY);

            double aspectValue;
            string aspectKey = AspectRatioHelper.NormalizeKey(rcMonitor.Width, rcMonitor.Height, out aspectValue);

            POINT spacing = new POINT(0, 0);
            int hr = session.FolderView.GetSpacing(ref spacing);
            if (hr < 0 || spacing.X <= 0 || spacing.Y <= 0)
            {
                session.FolderView.GetDefaultSpacing(out spacing);
            }
            if (spacing.X <= 0) spacing.X = 96;
            if (spacing.Y <= 0) spacing.Y = 96;

            int count = 0;
            session.FolderView.ItemCount(ShellConstants.SVGIO_ALLVIEW, out count);

            bool autoArrange = false;
            bool snapToGrid = false;
            if (session.FolderView2 != null)
            {
                uint flags;
                if (session.FolderView2.GetCurrentFolderFlags(out flags) == 0)
                {
                    autoArrange = (flags & ShellConstants.FWF_AUTOARRANGE) != 0;
                    snapToGrid = (flags & ShellConstants.FWF_SNAPTOGRID) != 0;
                }
            }
            else
            {
                autoArrange = session.FolderView.GetAutoArrange() == 0;
            }

            return new DesktopEnvironmentInfo
            {
                MonitorWidth = rcMonitor.Width,
                MonitorHeight = rcMonitor.Height,
                AspectRatioKey = aspectKey,
                AspectRatioValue = aspectValue,
                WorkAreaLeft = workArea.Left,
                WorkAreaTop = workArea.Top,
                WorkAreaWidth = workArea.Width,
                WorkAreaHeight = workArea.Height,
                DpiX = dpiX,
                DpiY = dpiY,
                SpacingX = spacing.X,
                SpacingY = spacing.Y,
                NativeAutoArrange = autoArrange,
                NativeSnapToGrid = snapToGrid,
                IconCount = count,
                DefViewHwnd = session.DefViewHwnd,
                ListViewHwnd = session.ListViewHwnd
            };
        }

        public List<DesktopIconInfo> GetDesktopIconsWithPreview(AppSettings settings, out DesktopEnvironmentInfo envInfo)
        {
            lock (_shellSyncLock)
            {
                using (DesktopComSession session = OpenSession())
                {
                    envInfo = ReadEnvironmentInfo(session);
                    List<DesktopItemEntry> entries = EnumerateItems(session);
                    try
                    {
                        SortEntriesNative(session, entries, settings.SortMode, settings.SortAscending);
                        ComputeRightAlignedTargets(entries, envInfo, settings);

                        List<DesktopIconInfo> result = new List<DesktopIconInfo>(entries.Count);
                        for (int i = 0; i < entries.Count; i++)
                        {
                            result.Add(entries[i].Info);
                        }
                        return result;
                    }
                    finally
                    {
                        FreePidls(entries);
                    }
                }
            }
        }

        public int ArrangeRight(AppSettings settings, out DesktopEnvironmentInfo envInfo)
        {
            lock (_shellSyncLock)
            {
                using (DesktopComSession session = OpenSession())
                {
                    envInfo = ReadEnvironmentInfo(session);

                    // Always take over Windows' built-in left-aligned Auto Arrange when right-aligning or when configured.
                    if ((settings.AutoArrangeEnabled || settings.AutoDisableNativeAutoArrange) && envInfo.NativeAutoArrange && session.FolderView2 != null)
                    {
                        session.FolderView2.SetCurrentFolderFlags(ShellConstants.FWF_AUTOARRANGE, 0);
                        envInfo.NativeAutoArrange = false;
                    }

                    List<ExclusionZone> activeZones = GetActiveExclusionZones(settings, envInfo);
                    // Windows Snap-to-Grid forces icons onto fixed top-left grid cells and can push icons into exclusion zones.
                    if (envInfo.NativeSnapToGrid && session.FolderView2 != null &&
                        (settings.AutoArrangeEnabled || settings.AutoDisableNativeAutoArrange || activeZones.Count > 0))
                    {
                        session.FolderView2.SetCurrentFolderFlags(ShellConstants.FWF_SNAPTOGRID, 0);
                        envInfo.NativeSnapToGrid = false;
                    }

                    List<DesktopItemEntry> entries = EnumerateItems(session);
                    try
                    {
                        if (entries.Count == 0)
                        {
                            return 0;
                        }

                        // Auto-create an initial backup once if none exists yet.
                        if (!File.Exists(AppSettings.BackupFilePath))
                        {
                            SaveBackupInternal(entries, envInfo);
                        }

                        SortEntriesNative(session, entries, settings.SortMode, settings.SortAscending);
                        ComputeRightAlignedTargets(entries, envInfo, settings);

                        IntPtr[] pidls = new IntPtr[entries.Count];
                        POINT[] points = new POINT[entries.Count];
                        for (int i = 0; i < entries.Count; i++)
                        {
                            pidls[i] = entries[i].Pidl;
                            points[i] = new POINT(entries[i].Info.TargetX, entries[i].Info.TargetY);
                        }

                        ApplyPositionsFlickerFree(session, pidls, points);
                        return entries.Count;
                    }
                    finally
                    {
                        FreePidls(entries);
                    }
                }
            }
        }

        public int BackupCurrentLayout()
        {
            lock (_shellSyncLock)
            {
                using (DesktopComSession session = OpenSession())
                {
                    DesktopEnvironmentInfo env = ReadEnvironmentInfo(session);
                    List<DesktopItemEntry> entries = EnumerateItems(session);
                    try
                    {
                        SaveBackupInternal(entries, env);
                        return entries.Count;
                    }
                    finally
                    {
                        FreePidls(entries);
                    }
                }
            }
        }

        public DesktopLayoutBackup GetSavedLayoutMetadata()
        {
            lock (_shellSyncLock)
            {
                if (!File.Exists(AppSettings.BackupFilePath))
                {
                    return null;
                }
                try
                {
                    using (FileStream fs = new FileStream(AppSettings.BackupFilePath, FileMode.Open, FileAccess.Read))
                    {
                        DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(DesktopLayoutBackup));
                        return serializer.ReadObject(fs) as DesktopLayoutBackup;
                    }
                }
                catch
                {
                    return null;
                }
            }
        }

        public bool DisableNativeAutoArrange()
        {
            lock (_shellSyncLock)
            {
                using (DesktopComSession session = OpenSession())
                {
                    if (session.FolderView2 == null) return false;
                    uint flags;
                    if (session.FolderView2.GetCurrentFolderFlags(out flags) == 0 && (flags & ShellConstants.FWF_AUTOARRANGE) != 0)
                    {
                        session.FolderView2.SetCurrentFolderFlags(ShellConstants.FWF_AUTOARRANGE, 0);
                        return true;
                    }
                    return false;
                }
            }
        }

        /// <summary>
        /// Checks whether Windows native auto-arrange was re-enabled or icons drifted away from their right-aligned targets.
        /// </summary>
        public bool NeedsRightAlignTakeover(AppSettings settings, int tolerancePx, out bool nativeAutoArrangeWasOn)
        {
            nativeAutoArrangeWasOn = false;
            lock (_shellSyncLock)
            {
                using (DesktopComSession session = OpenSession())
                {
                    DesktopEnvironmentInfo env = ReadEnvironmentInfo(session);
                    if (env.NativeAutoArrange)
                    {
                        nativeAutoArrangeWasOn = true;
                        return true;
                    }

                    List<DesktopItemEntry> entries = EnumerateItems(session);
                    try
                    {
                        if (entries.Count == 0) return false;
                        SortEntriesNative(session, entries, settings.SortMode, settings.SortAscending);
                        ComputeRightAlignedTargets(entries, env, settings);

                        List<ExclusionZone> activeZones = GetActiveExclusionZones(settings, env);
                        int stepX, stepY;
                        ResolveGridStep(env, settings, out stepX, out stepY);
                        const int inset = 4;

                        for (int i = 0; i < entries.Count; i++)
                        {
                            DesktopIconInfo info = entries[i].Info;
                            if (Math.Abs(info.CurrentX - info.TargetX) > tolerancePx ||
                                Math.Abs(info.CurrentY - info.TargetY) > tolerancePx)
                            {
                                return true;
                            }

                            if (activeZones.Count > 0)
                            {
                                bool curInZone = IntersectsAnyZone(info.CurrentX + inset, info.CurrentY + inset, info.CurrentX + stepX - inset, info.CurrentY + stepY - inset, activeZones, env, settings.AdaptiveDpiScaling);
                                if (curInZone)
                                {
                                    bool targetInZone = IntersectsAnyZone(info.TargetX + inset, info.TargetY + inset, info.TargetX + stepX - inset, info.TargetY + stepY - inset, activeZones, env, settings.AdaptiveDpiScaling);
                                    if (!targetInZone)
                                    {
                                        return true;
                                    }
                                }
                            }
                        }
                        return false;
                    }
                    finally
                    {
                        FreePidls(entries);
                    }
                }
            }
        }

        public bool HasBackup()
        {
            return File.Exists(AppSettings.BackupFilePath);
        }

        /// <summary>
        /// Checks whether Windows has reset/shifted desktop icons away from the saved layout.
        /// Returns true if a significant portion of saved icons drifted by more than tolerancePx.
        /// </summary>
        public bool HasDriftedFromSavedLayout(int tolerancePx)
        {
            return HasDriftedFromSavedLayout(tolerancePx, true);
        }

        public bool HasDriftedFromSavedLayout(int tolerancePx, bool adaptiveDpiScaling)
        {
            DesktopLayoutBackup backup = GetSavedLayoutMetadata();
            if (backup == null || backup.Icons == null || backup.Icons.Count == 0)
            {
                return false;
            }

            Dictionary<string, SavedIconPosition> byParsing = new Dictionary<string, SavedIconPosition>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, SavedIconPosition> byDisplay = new Dictionary<string, SavedIconPosition>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < backup.Icons.Count; i++)
            {
                SavedIconPosition pos = backup.Icons[i];
                if (!string.IsNullOrEmpty(pos.ParsingName) && !byParsing.ContainsKey(pos.ParsingName))
                {
                    byParsing[pos.ParsingName] = pos;
                }
                if (!string.IsNullOrEmpty(pos.DisplayName) && !byDisplay.ContainsKey(pos.DisplayName))
                {
                    byDisplay[pos.DisplayName] = pos;
                }
            }

            lock (_shellSyncLock)
            {
                using (DesktopComSession session = OpenSession())
                {
                    DesktopEnvironmentInfo currentEnv = ReadEnvironmentInfo(session);
                    List<DesktopItemEntry> entries = EnumerateItems(session);
                    try
                    {
                        int matched = 0;
                        int drifted = 0;
                        for (int i = 0; i < entries.Count; i++)
                        {
                            DesktopItemEntry entry = entries[i];
                            SavedIconPosition saved = null;
                            if (!string.IsNullOrEmpty(entry.Info.ParsingName))
                            {
                                byParsing.TryGetValue(entry.Info.ParsingName, out saved);
                            }
                            if (saved == null && !string.IsNullOrEmpty(entry.Info.DisplayName))
                            {
                                byDisplay.TryGetValue(entry.Info.DisplayName, out saved);
                            }

                            if (saved != null)
                            {
                                matched++;
                                POINT target = MapBackupPoint(saved.X, saved.Y, backup, currentEnv, adaptiveDpiScaling);
                                int dx = Math.Abs(entry.Info.CurrentX - target.X);
                                int dy = Math.Abs(entry.Info.CurrentY - target.Y);
                                if (dx > tolerancePx || dy > tolerancePx)
                                {
                                    drifted++;
                                }
                            }
                        }

                        if (matched == 0)
                        {
                            return false;
                        }

                        // If >= 2 icons (or >= 25% of icons) suddenly drifted, Windows likely reset the desktop layout
                        return drifted >= 2 || (matched == 1 && drifted == 1) || ((double)drifted / matched >= 0.25);
                    }
                    finally
                    {
                        FreePidls(entries);
                    }
                }
            }
        }

        public int RestoreBackupLayout()
        {
            return RestoreBackupLayout(true);
        }

        public int RestoreBackupLayout(bool adaptiveDpiScaling)
        {
            if (!File.Exists(AppSettings.BackupFilePath))
            {
                return 0;
            }

            DesktopLayoutBackup backup;
            using (FileStream fs = new FileStream(AppSettings.BackupFilePath, FileMode.Open, FileAccess.Read))
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(DesktopLayoutBackup));
                backup = serializer.ReadObject(fs) as DesktopLayoutBackup;
            }

            if (backup == null || backup.Icons == null || backup.Icons.Count == 0)
            {
                return 0;
            }

            Dictionary<string, SavedIconPosition> byParsing = new Dictionary<string, SavedIconPosition>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, SavedIconPosition> byDisplay = new Dictionary<string, SavedIconPosition>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < backup.Icons.Count; i++)
            {
                SavedIconPosition pos = backup.Icons[i];
                if (!string.IsNullOrEmpty(pos.ParsingName) && !byParsing.ContainsKey(pos.ParsingName))
                {
                    byParsing[pos.ParsingName] = pos;
                }
                if (!string.IsNullOrEmpty(pos.DisplayName) && !byDisplay.ContainsKey(pos.DisplayName))
                {
                    byDisplay[pos.DisplayName] = pos;
                }
            }

            lock (_shellSyncLock)
            {
                using (DesktopComSession session = OpenSession())
                {
                    if (session.FolderView2 != null)
                    {
                        session.FolderView2.SetCurrentFolderFlags(ShellConstants.FWF_AUTOARRANGE, 0);
                    }

                    DesktopEnvironmentInfo currentEnv = ReadEnvironmentInfo(session);
                    List<DesktopItemEntry> entries = EnumerateItems(session);
                    try
                    {
                        List<IntPtr> pidls = new List<IntPtr>();
                        List<POINT> points = new List<POINT>();

                        for (int i = 0; i < entries.Count; i++)
                        {
                            DesktopItemEntry entry = entries[i];
                            SavedIconPosition saved = null;
                            if (!string.IsNullOrEmpty(entry.Info.ParsingName))
                            {
                                byParsing.TryGetValue(entry.Info.ParsingName, out saved);
                            }
                            if (saved == null && !string.IsNullOrEmpty(entry.Info.DisplayName))
                            {
                                byDisplay.TryGetValue(entry.Info.DisplayName, out saved);
                            }

                            if (saved != null)
                            {
                                pidls.Add(entry.Pidl);
                                points.Add(MapBackupPoint(saved.X, saved.Y, backup, currentEnv, adaptiveDpiScaling));
                            }
                        }

                        if (pidls.Count > 0)
                        {
                            ApplyPositionsFlickerFree(session, pidls.ToArray(), points.ToArray());
                        }
                        return pidls.Count;
                    }
                    finally
                    {
                        FreePidls(entries);
                    }
                }
            }
        }

        private static POINT MapBackupPoint(int savedX, int savedY, DesktopLayoutBackup backup, DesktopEnvironmentInfo currentEnv, bool adaptiveDpiScaling)
        {
            if (!adaptiveDpiScaling || backup == null || currentEnv == null ||
                backup.WorkAreaWidth <= 0 || backup.WorkAreaHeight <= 0 ||
                currentEnv.WorkAreaWidth <= 0 || currentEnv.WorkAreaHeight <= 0)
            {
                return new POINT(savedX, savedY);
            }

            if (backup.WorkAreaWidth == currentEnv.WorkAreaWidth &&
                backup.WorkAreaHeight == currentEnv.WorkAreaHeight &&
                backup.WorkAreaLeft == currentEnv.WorkAreaLeft &&
                backup.WorkAreaTop == currentEnv.WorkAreaTop)
            {
                return new POINT(savedX, savedY);
            }

            double scaleX = (double)currentEnv.WorkAreaWidth / backup.WorkAreaWidth;
            double scaleY = (double)currentEnv.WorkAreaHeight / backup.WorkAreaHeight;
            int mappedX = currentEnv.WorkAreaLeft + (int)Math.Round((savedX - backup.WorkAreaLeft) * scaleX);
            int mappedY = currentEnv.WorkAreaTop + (int)Math.Round((savedY - backup.WorkAreaTop) * scaleY);

            int maxX = Math.Max(currentEnv.WorkAreaLeft, currentEnv.WorkAreaLeft + currentEnv.WorkAreaWidth - Math.Max(48, currentEnv.SpacingX));
            int maxY = Math.Max(currentEnv.WorkAreaTop, currentEnv.WorkAreaTop + currentEnv.WorkAreaHeight - Math.Max(48, currentEnv.SpacingY));

            mappedX = Math.Max(currentEnv.WorkAreaLeft, Math.Min(maxX, mappedX));
            mappedY = Math.Max(currentEnv.WorkAreaTop, Math.Min(maxY, mappedY));
            return new POINT(mappedX, mappedY);
        }

        private void ApplyPositionsFlickerFree(DesktopComSession session, IntPtr[] pidls, POINT[] points)
        {
            IntPtr lv = session.ListViewHwnd;
            if (lv != IntPtr.Zero)
            {
                Win32Interop.SendMessage(lv, Win32Interop.WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            }

            try
            {
                int hr = session.FolderView.SelectAndPositionItems(
                    (uint)pidls.Length,
                    pidls,
                    points,
                    ShellConstants.SVSI_POSITIONITEM | ShellConstants.SVSI_NOSTATECHANGE);

                if (hr < 0)
                {
                    // Fallback: position without SVSI_NOSTATECHANGE in case shell rejects combined flag
                    hr = session.FolderView.SelectAndPositionItems(
                        (uint)pidls.Length,
                        pidls,
                        points,
                        ShellConstants.SVSI_POSITIONITEM);
                    if (hr < 0)
                    {
                        Marshal.ThrowExceptionForHR(hr);
                    }
                }
            }
            finally
            {
                if (lv != IntPtr.Zero)
                {
                    Win32Interop.SendMessage(lv, Win32Interop.WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                    Win32Interop.RedrawWindow(
                        lv,
                        IntPtr.Zero,
                        IntPtr.Zero,
                        Win32Interop.RDW_INVALIDATE | Win32Interop.RDW_ERASE | Win32Interop.RDW_ALLCHILDREN | Win32Interop.RDW_UPDATENOW);
                }
            }
        }

        private List<DesktopItemEntry> EnumerateItems(DesktopComSession session)
        {
            int count = 0;
            int hr = session.FolderView.ItemCount(ShellConstants.SVGIO_ALLVIEW, out count);
            if (hr < 0 || count <= 0)
            {
                return new List<DesktopItemEntry>();
            }

            string userDesktopDir = EnsureTrailingSlash(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            string commonDesktopDir = EnsureTrailingSlash(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));

            List<DesktopItemEntry> entries = new List<DesktopItemEntry>(count);
            for (int i = 0; i < count; i++)
            {
                IntPtr pidl;
                if (session.FolderView.Item(i, out pidl) != 0 || pidl == IntPtr.Zero)
                {
                    continue;
                }

                POINT pt;
                if (session.FolderView.GetItemPosition(pidl, out pt) < 0)
                {
                    pt = new POINT(0, 0);
                }

                string displayName = GetItemDisplayName(session.ShellFolder, pidl, ShellConstants.SHGDN_NORMAL);
                string parsingName = GetItemDisplayName(session.ShellFolder, pidl, ShellConstants.SHGDN_FORPARSING);

                uint attrs = ShellConstants.SFGAO_FOLDER | ShellConstants.SFGAO_STREAM | ShellConstants.SFGAO_FILESYSTEM;
                IntPtr[] singlePidl = new IntPtr[] { pidl };
                session.ShellFolder.GetAttributesOf(1, singlePidl, ref attrs);

                bool isFileSystem = (attrs & ShellConstants.SFGAO_FILESYSTEM) != 0;
                bool isInDesktopDirs = !string.IsNullOrEmpty(parsingName) &&
                    (parsingName.StartsWith(userDesktopDir, StringComparison.OrdinalIgnoreCase) ||
                     parsingName.StartsWith(commonDesktopDir, StringComparison.OrdinalIgnoreCase));

                bool isSystemIcon = !isFileSystem ||
                                    (!string.IsNullOrEmpty(parsingName) && parsingName.StartsWith("::", StringComparison.Ordinal)) ||
                                    !isInDesktopDirs;

                bool isFolder = !isSystemIcon &&
                                (attrs & ShellConstants.SFGAO_FOLDER) != 0 &&
                                (attrs & ShellConstants.SFGAO_STREAM) == 0;

                string itemType = string.Empty;
                long sizeBytes = 0;
                DateTime? modified = null;

                if (session.ShellFolder2 != null)
                {
                    object val;
                    PROPERTYKEY pkType = ShellGuids.PKEY_ItemTypeText;
                    if (session.ShellFolder2.GetDetailsEx(pidl, ref pkType, out val) == 0 && val != null)
                    {
                        itemType = val.ToString();
                    }

                    PROPERTYKEY pkSize = ShellGuids.PKEY_Size;
                    if (session.ShellFolder2.GetDetailsEx(pidl, ref pkSize, out val) == 0 && val != null)
                    {
                        try { sizeBytes = Convert.ToInt64(val); } catch { }
                    }

                    PROPERTYKEY pkDate = ShellGuids.PKEY_DateModified;
                    if (session.ShellFolder2.GetDetailsEx(pidl, ref pkDate, out val) == 0 && val is DateTime)
                    {
                        modified = (DateTime)val;
                    }
                }

                DesktopIconInfo info = new DesktopIconInfo
                {
                    DisplayName = displayName,
                    ParsingName = parsingName,
                    CurrentX = pt.X,
                    CurrentY = pt.Y,
                    TargetX = pt.X,
                    TargetY = pt.Y,
                    ItemType = itemType,
                    SizeBytes = sizeBytes,
                    ModifiedTime = modified,
                    IsSystemIcon = isSystemIcon,
                    IsFolder = isFolder
                };

                entries.Add(new DesktopItemEntry { Pidl = pidl, Info = info });
            }

            return entries;
        }

        private string GetItemDisplayName(IShellFolder folder, IntPtr pidl, uint flags)
        {
            STRRET strret;
            if (folder.GetDisplayNameOf(pidl, flags, out strret) == 0)
            {
                return Win32Interop.StrRetToString(ref strret, pidl);
            }
            return string.Empty;
        }

        private int ResolveNativeColumnIndex(IShellFolder2 folder2, DesktopSortMode sortMode)
        {
            if (folder2 == null)
            {
                return (int)sortMode;
            }

            PROPERTYKEY targetKey;
            switch (sortMode)
            {
                case DesktopSortMode.Size:
                    targetKey = ShellGuids.PKEY_Size;
                    break;
                case DesktopSortMode.ItemType:
                    targetKey = ShellGuids.PKEY_ItemTypeText;
                    break;
                case DesktopSortMode.DateModified:
                    targetKey = ShellGuids.PKEY_DateModified;
                    break;
                case DesktopSortMode.Name:
                default:
                    targetKey = ShellGuids.PKEY_ItemNameDisplay;
                    break;
            }

            for (uint col = 0; col < 32; col++)
            {
                PROPERTYKEY scid;
                int hr = folder2.MapColumnToSCID(col, out scid);
                if (hr < 0)
                {
                    break;
                }
                if (scid.Matches(targetKey))
                {
                    return (int)col;
                }
            }

            // Standard Desktop fallback column indices: 0=Name, 1=Size, 2=ItemType, 3=DateModified
            return (int)sortMode;
        }

        private static string EnsureTrailingSlash(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            return path.EndsWith("\\", StringComparison.Ordinal) ? path : path + "\\";
        }

        private static int GetSortGroupRank(DesktopIconInfo info)
        {
            if (info.IsSystemIcon) return 0; // System icons first (User, This PC, Network, Recycle Bin, Control Panel)
            if (info.IsFolder) return 1;     // Regular desktop folders immediately after system icons
            return 2;                        // Regular files and shortcuts
        }

        private void SortEntriesNative(DesktopComSession session, List<DesktopItemEntry> entries, DesktopSortMode sortMode, bool ascending)
        {
            int nativeColumn = ResolveNativeColumnIndex(session.ShellFolder2, sortMode);
            IntPtr lParam = new IntPtr(nativeColumn);

            entries.Sort(delegate(DesktopItemEntry a, DesktopItemEntry b)
            {
                int groupA = GetSortGroupRank(a.Info);
                int groupB = GetSortGroupRank(b.Info);
                if (groupA != groupB)
                {
                    return groupA.CompareTo(groupB);
                }

                int cmp = 0;
                int hr = session.ShellFolder.CompareIDs(lParam, a.Pidl, b.Pidl);
                if (hr >= 0)
                {
                    cmp = unchecked((short)(hr & 0xFFFF));
                }
                else
                {
                    // Fallback to native StrCmpLogicalW if CompareIDs fails for any exotic item
                    cmp = Win32Interop.StrCmpLogicalW(a.Info.DisplayName ?? string.Empty, b.Info.DisplayName ?? string.Empty);
                }

                if (cmp == 0 && sortMode != DesktopSortMode.Name)
                {
                    int hrTie = session.ShellFolder.CompareIDs(IntPtr.Zero, a.Pidl, b.Pidl);
                    if (hrTie >= 0)
                    {
                        cmp = unchecked((short)(hrTie & 0xFFFF));
                    }
                }

                // Keep system icons in native Windows order; apply asc/desc within folders & files
                if (groupA == 0)
                {
                    return cmp;
                }
                return ascending ? cmp : -cmp;
            });
        }

        private static DesktopAlignSide GetTargetSide(DesktopIconInfo info, AppSettings settings)
        {
            if (info.IsSystemIcon) return settings.SystemIconsAlign;
            if (info.IsFolder) return settings.FoldersAlign;
            return settings.FilesAlign;
        }

        private static void ResolveGridStep(DesktopEnvironmentInfo envInfo, AppSettings settings, out int stepX, out int stepY)
        {
            double dpiScaleX = settings.AdaptiveDpiScaling ? envInfo.DpiScaleX : 1.0;
            double dpiScaleY = settings.AdaptiveDpiScaling ? envInfo.DpiScaleY : 1.0;

            int scaledCustomX = (int)Math.Round(settings.CustomHorizontalSpacing * dpiScaleX);
            int scaledCustomY = (int)Math.Round(settings.CustomVerticalSpacing * dpiScaleY);

            stepX = settings.UseNativeGridSpacing ? envInfo.SpacingX : scaledCustomX;
            stepY = settings.UseNativeGridSpacing ? envInfo.SpacingY : scaledCustomY;
            if (stepX < 48) stepX = 48;
            if (stepY < 48) stepY = 48;
        }

        private static List<ExclusionZone> GetActiveExclusionZones(AppSettings settings, DesktopEnvironmentInfo envInfo)
        {
            List<ExclusionZone> activeZones = new List<ExclusionZone>();
            if (settings == null || !settings.ExclusionZonesEnabled || settings.ExclusionZones == null)
            {
                return activeZones;
            }

            List<ExclusionZone> snapshot;
            lock (settings.ExclusionZones)
            {
                snapshot = new List<ExclusionZone>(settings.ExclusionZones);
            }

            for (int z = 0; z < snapshot.Count; z++)
            {
                ExclusionZone zone = snapshot[z];
                if (zone != null && zone.Enabled && zone.HasValidGeometry() && zone.MatchesEnvironment(envInfo))
                {
                    activeZones.Add(zone);
                }
            }
            return activeZones;
        }

        private static bool IntersectsAnyZone(int left, int top, int right, int bottom, List<ExclusionZone> activeZones, DesktopEnvironmentInfo envInfo, bool adaptiveDpiScaling)
        {
            for (int z = 0; z < activeZones.Count; z++)
            {
                if (activeZones[z].Intersects(left, top, right, bottom, envInfo, adaptiveDpiScaling))
                {
                    return true;
                }
            }
            return false;
        }

        private void ComputeRightAlignedTargets(List<DesktopItemEntry> entries, DesktopEnvironmentInfo envInfo, AppSettings settings)
        {
            double dpiScaleX = settings.AdaptiveDpiScaling ? envInfo.DpiScaleX : 1.0;
            double dpiScaleY = settings.AdaptiveDpiScaling ? envInfo.DpiScaleY : 1.0;

            int stepX, stepY;
            ResolveGridStep(envInfo, settings, out stepX, out stepY);

            int marginRight = (int)Math.Round(settings.RightMargin * dpiScaleX);
            int marginLeft = (int)Math.Round(settings.LeftMargin * dpiScaleX);
            int marginTop = (int)Math.Round(settings.TopMargin * dpiScaleY);
            int marginBottom = (int)Math.Round(settings.BottomMargin * dpiScaleY);

            int workLeft = envInfo.WorkAreaLeft;
            int workTop = envInfo.WorkAreaTop;
            int workRight = envInfo.WorkAreaLeft + envInfo.WorkAreaWidth;
            int workBottom = envInfo.WorkAreaTop + envInfo.WorkAreaHeight;

            int usableHeight = (workBottom - marginBottom) - (workTop + marginTop);
            int rowsPerColumn = Math.Max(1, usableHeight / stepY);

            int leftStartX = workLeft + marginLeft;
            int rightStartX = workRight - marginRight - stepX;
            int topStartY = workTop + marginTop;
            int bottomStartY = workBottom - marginBottom - stepY;

            int maxColumns = Math.Max(1, ((workRight - workLeft) / stepX) + 1);

            List<ExclusionZone> activeZones = GetActiveExclusionZones(settings, envInfo);

            List<DesktopItemEntry> leftEntries = new List<DesktopItemEntry>();
            List<DesktopItemEntry> rightEntries = new List<DesktopItemEntry>();
            for (int i = 0; i < entries.Count; i++)
            {
                if (GetTargetSide(entries[i].Info, settings) == DesktopAlignSide.Left)
                {
                    leftEntries.Add(entries[i]);
                }
                else
                {
                    rightEntries.Add(entries[i]);
                }
            }

            List<RECT> occupiedSlots = new List<RECT>(entries.Count);
            AssignSideTargets(leftEntries, true, leftStartX, rightStartX, workLeft, workRight, workTop, topStartY, bottomStartY, stepX, stepY, rowsPerColumn, maxColumns, activeZones, envInfo, settings.AdaptiveDpiScaling, occupiedSlots, settings.FlowDirection);
            AssignSideTargets(rightEntries, false, leftStartX, rightStartX, workLeft, workRight, workTop, topStartY, bottomStartY, stepX, stepY, rowsPerColumn, maxColumns, activeZones, envInfo, settings.AdaptiveDpiScaling, occupiedSlots, settings.FlowDirection);
        }

        private static bool IsSlotOccupied(int x, int y, int stepX, int stepY, List<RECT> occupiedSlots)
        {
            const int inset = 4;
            int l = x + inset;
            int t = y + inset;
            int r = x + stepX - inset;
            int b = y + stepY - inset;
            for (int i = 0; i < occupiedSlots.Count; i++)
            {
                RECT occ = occupiedSlots[i];
                if (l < occ.Right && r > occ.Left && t < occ.Bottom && b > occ.Top)
                {
                    return true;
                }
            }
            return false;
        }

        private static void AssignSideTargets(
            List<DesktopItemEntry> sideEntries,
            bool alignLeft,
            int leftStartX,
            int rightStartX,
            int workLeft,
            int workRight,
            int workTop,
            int topStartY,
            int bottomStartY,
            int stepX,
            int stepY,
            int rowsPerColumn,
            int maxColumns,
            List<ExclusionZone> activeZones,
            DesktopEnvironmentInfo envInfo,
            bool adaptiveDpiScaling,
            List<RECT> occupiedSlots,
            VerticalFlowDirection flowDirection)
        {
            if (sideEntries.Count == 0) return;

            List<POINT> availableSlots = new List<POINT>(sideEntries.Count);
            List<POINT> fallbackSlots = new List<POINT>();
            const int inset = 4;

            for (int col = 0; col < maxColumns; col++)
            {
                int x = alignLeft ? (leftStartX + col * stepX) : (rightStartX - col * stepX);
                if (alignLeft && x + stepX > workRight) break;
                if (!alignLeft && x < workLeft) break;

                for (int row = 0; row < rowsPerColumn; row++)
                {
                    int y = flowDirection == VerticalFlowDirection.BottomToTop
                        ? Math.Max(workTop, bottomStartY - (row * stepY))
                        : topStartY + (row * stepY);

                    if (IsSlotOccupied(x, y, stepX, stepY, occupiedSlots))
                    {
                        continue;
                    }

                    bool blocked = activeZones.Count > 0 &&
                        IntersectsAnyZone(x + inset, y + inset, x + stepX - inset, y + stepY - inset, activeZones, envInfo, adaptiveDpiScaling);

                    if (!blocked)
                    {
                        availableSlots.Add(new POINT(x, y));
                        occupiedSlots.Add(new RECT { Left = x + inset, Top = y + inset, Right = x + stepX - inset, Bottom = y + stepY - inset });
                        if (availableSlots.Count >= sideEntries.Count)
                        {
                            break;
                        }
                    }
                    else
                    {
                        fallbackSlots.Add(new POINT(x, y));
                    }
                }

                if (availableSlots.Count >= sideEntries.Count)
                {
                    break;
                }
            }

            for (int i = 0; i < sideEntries.Count; i++)
            {
                POINT pt;
                if (i < availableSlots.Count)
                {
                    pt = availableSlots[i];
                }
                else
                {
                    int fbIdx = i - availableSlots.Count;
                    if (fbIdx < fallbackSlots.Count)
                    {
                        pt = fallbackSlots[fbIdx];
                    }
                    else
                    {
                        int rowIndex = i % rowsPerColumn;
                        int y = flowDirection == VerticalFlowDirection.BottomToTop
                            ? Math.Max(workTop, bottomStartY - (rowIndex * stepY))
                            : topStartY + (rowIndex * stepY);
                        pt = new POINT(alignLeft ? leftStartX : workLeft, y);
                    }
                }

                sideEntries[i].Info.TargetX = pt.X;
                sideEntries[i].Info.TargetY = pt.Y;
            }
        }

        private void SaveBackupInternal(List<DesktopItemEntry> entries, DesktopEnvironmentInfo envInfo)
        {
            DesktopLayoutBackup backup = new DesktopLayoutBackup
            {
                SavedAtUtc = DateTime.UtcNow.ToString("o"),
                WorkAreaLeft = envInfo != null ? envInfo.WorkAreaLeft : 0,
                WorkAreaTop = envInfo != null ? envInfo.WorkAreaTop : 0,
                WorkAreaWidth = envInfo != null ? envInfo.WorkAreaWidth : 0,
                WorkAreaHeight = envInfo != null ? envInfo.WorkAreaHeight : 0,
                DpiX = envInfo != null ? envInfo.DpiX : 96,
                DpiY = envInfo != null ? envInfo.DpiY : 96
            };

            for (int i = 0; i < entries.Count; i++)
            {
                DesktopIconInfo info = entries[i].Info;
                backup.Icons.Add(new SavedIconPosition
                {
                    ParsingName = info.ParsingName,
                    DisplayName = info.DisplayName,
                    X = info.CurrentX,
                    Y = info.CurrentY
                });
            }

            Directory.CreateDirectory(AppSettings.SettingsDirectory);
            using (FileStream fs = new FileStream(AppSettings.BackupFilePath, FileMode.Create, FileAccess.Write))
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(DesktopLayoutBackup));
                serializer.WriteObject(fs, backup);
            }
        }

        private static void FreePidls(List<DesktopItemEntry> entries)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Pidl != IntPtr.Zero)
                {
                    Win32Interop.CoTaskMemFree(entries[i].Pidl);
                    entries[i].Pidl = IntPtr.Zero;
                }
            }
        }
    }
}
