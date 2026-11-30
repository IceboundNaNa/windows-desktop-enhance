using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using Microsoft.Win32;

namespace DesktopRightAlign.Native
{
    public static class Win32Interop
    {
        public const int WM_SETREDRAW = 0x000B;
        public const uint SPI_GETWORKAREA = 0x0030;
        public const uint MONITOR_DEFAULTTOPRIMARY = 0x00000001;
        public const uint RDW_INVALIDATE = 0x0001;
        public const uint RDW_ERASE = 0x0004;
        public const uint RDW_ALLCHILDREN = 0x0080;
        public const uint RDW_UPDATENOW = 0x0100;

        public const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        public const int WM_SETTINGCHANGE = 0x001A;
        public const int WM_DPICHANGED = 0x02E0;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        private const int MDT_EFFECTIVE_DPI = 0;
        private const int LOGPIXELSX = 88;
        private const int LOGPIXELSY = 90;

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        public static extern int StrRetToBufW(ref STRRET pstr, IntPtr pidl, StringBuilder pszBuf, uint cchBuf);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        public static extern int StrCmpLogicalW(string psz1, string psz2);

        [DllImport("ole32.dll")]
        public static extern void CoTaskMemFree(IntPtr pv);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        public static void GetDesktopDpi(IntPtr desktopHwnd, out uint dpiX, out uint dpiY)
        {
            dpiX = 96;
            dpiY = 96;

            try
            {
                IntPtr hMonitor = MonitorFromWindow(desktopHwnd, MONITOR_DEFAULTTOPRIMARY);
                if (hMonitor == IntPtr.Zero && desktopHwnd != IntPtr.Zero)
                {
                    hMonitor = MonitorFromWindow(IntPtr.Zero, MONITOR_DEFAULTTOPRIMARY);
                }
                if (hMonitor != IntPtr.Zero && GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out dpiX, out dpiY) == 0 && dpiX > 0 && dpiY > 0)
                {
                    return;
                }
            }
            catch
            {
            }

            if (desktopHwnd != IntPtr.Zero)
            {
                try
                {
                    uint winDpi = GetDpiForWindow(desktopHwnd);
                    if (winDpi > 0)
                    {
                        dpiX = winDpi;
                        dpiY = winDpi;
                        return;
                    }
                }
                catch
                {
                }
            }

            IntPtr hdc = IntPtr.Zero;
            try
            {
                hdc = GetDC(IntPtr.Zero);
                if (hdc != IntPtr.Zero)
                {
                    int x = GetDeviceCaps(hdc, LOGPIXELSX);
                    int y = GetDeviceCaps(hdc, LOGPIXELSY);
                    if (x > 0) dpiX = (uint)x;
                    if (y > 0) dpiY = (uint)y;
                }
            }
            catch
            {
            }
            finally
            {
                if (hdc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, hdc);
            }
        }

        public static void GetWindowDpi(IntPtr hwnd, out double scaleX, out double scaleY)
        {
            uint dpiX;
            uint dpiY;
            GetDesktopDpi(hwnd, out dpiX, out dpiY);
            scaleX = dpiX > 0 ? dpiX / 96.0 : 1.0;
            scaleY = dpiY > 0 ? dpiY / 96.0 : 1.0;
        }

        public static bool IsMouseButtonDown()
        {
            // VK_LBUTTON = 0x01, VK_RBUTTON = 0x02
            return (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
        }

        public static RECT GetPrimaryDesktopWorkArea(IntPtr desktopListViewHwnd)
        {
            RECT rcMonitor;
            RECT rcWork;
            GetPrimaryDesktopMonitorInfo(desktopListViewHwnd, out rcMonitor, out rcWork);
            return rcWork;
        }

        public static void GetPrimaryDesktopMonitorInfo(IntPtr desktopListViewHwnd, out RECT rcMonitor, out RECT rcWork)
        {
            // MonitorFromWindow returns IntPtr.Zero when desktopListViewHwnd is invalid/transient;
            // fall back to IntPtr.Zero + MONITOR_DEFAULTTOPRIMARY so we still get true full monitor bounds.
            IntPtr hMonitor = MonitorFromWindow(desktopListViewHwnd, MONITOR_DEFAULTTOPRIMARY);
            if (hMonitor == IntPtr.Zero && desktopListViewHwnd != IntPtr.Zero)
            {
                hMonitor = MonitorFromWindow(IntPtr.Zero, MONITOR_DEFAULTTOPRIMARY);
            }
            if (hMonitor != IntPtr.Zero)
            {
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (GetMonitorInfo(hMonitor, ref mi))
                {
                    rcMonitor = mi.rcMonitor;
                    rcWork = mi.rcWork;
                    return;
                }
            }

            rcWork = new RECT();
            SystemParametersInfo(SPI_GETWORKAREA, 0, ref rcWork, 0);
            rcMonitor = rcWork;
        }

        public static string StrRetToString(ref STRRET strret, IntPtr pidl)
        {
            StringBuilder sb = new StringBuilder(512);
            int hr = StrRetToBufW(ref strret, pidl, sb, (uint)sb.Capacity);
            if (hr == 0)
            {
                return sb.ToString();
            }
            return string.Empty;
        }

        public static bool IsWindowsLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                        {
                            return ((int)val) != 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static Color GetWindowsAccentColor()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AccentColor");
                        if (val is int)
                        {
                            uint abgr = unchecked((uint)(int)val);
                            byte r = (byte)(abgr & 0xFF);
                            byte g = (byte)((abgr >> 8) & 0xFF);
                            byte b = (byte)((abgr >> 16) & 0xFF);
                            return Color.FromRgb(r, g, b);
                        }
                    }
                }
            }
            catch
            {
            }
            // Classic Windows 10 Blue fallback
            return Color.FromRgb(0x00, 0x78, 0xD7);
        }

        public static void ApplyImmersiveDarkMode(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero) return;
            int value = dark ? 1 : 0;
            try
            {
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref value, sizeof(int));
                }
            }
            catch
            {
            }
        }
    }
}
