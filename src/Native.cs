using System;
using System.Runtime.InteropServices;

namespace Asztalfiok
{
    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImageList
    {
        [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
        [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, ref int pi);
        [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
        [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
        [PreserveSig] int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
        [PreserveSig] int Draw(IntPtr pimldp);
        [PreserveSig] int Remove(int i);
        [PreserveSig] int GetIcon(int i, int flags, out IntPtr picon);
    }

    static class Native
    {
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x00000080L;
        public const long WS_EX_NOACTIVATE = 0x08000000L;
        public const long WS_EX_TRANSPARENT = 0x00000020L;

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT pt);
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;
        public const int LVM_GETITEMSPACING = 0x1033;
        public const uint SHGFI_SYSICONINDEX = 0x4000;
        public const int SHIL_EXTRALARGE = 2;
        public const int ILD_TRANSPARENT = 1;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string windowTitle);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("shell32.dll")]
        public static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern void SHChangeNotify(int wEventId, uint uFlags, string dwItem1, IntPtr dwItem2);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHChangeNotify")]
        static extern void SHChangeNotifyPair(int wEventId, uint uFlags, string dwItem1, string dwItem2);

        // Szol a Windowsnak, hogy egy fajl vagy mappa elkoltozott - igy az asztal azonnal koveti,
        // nem kell megvarni, amig maga eszreveszi. (Nem varunk a feldolgozasra, hogy semmi ne akadjon meg.)
        public static void NotifyMoved(string oldPath, string newPath, bool isDirectory)
        {
            try
            {
                // SHCNE_RENAMEFOLDER / SHCNE_RENAMEITEM, SHCNF_PATHW | SHCNF_FLUSHNOWAIT
                SHChangeNotifyPair(isDirectory ? 0x00020000 : 0x00000001, 0x0005 | 0x3000, oldPath, newPath);
            }
            catch { }
        }

        // Szol a Windowsnak, hogy egy mappa (pl. az ikonja) megvaltozott, rajzolja ujra.
        public static void NotifyFolderChanged(string path)
        {
            SHChangeNotify(0x00002000, 0x1005, path, IntPtr.Zero);   // SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSH
            SHChangeNotify(0x00001000, 0x1005, path, IntPtr.Zero);   // SHCNE_UPDATEDIR
        }

        // --- "tejuveg": az ablak mogotti tartalom elmosasa ---

        [StructLayout(LayoutKind.Sequential)]
        struct ACCENT_POLICY
        {
            public int AccentState;
            public int AccentFlags;
            public int GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WINCOMPATTRDATA
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [DllImport("user32.dll")]
        static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WINCOMPATTRDATA data);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Windows 11: az ablak (es vele az elmosas) sarkainak lekerekitese. Regebbi Windowson nincs hatasa.
        public static void RoundCorners(IntPtr hwnd)
        {
            try
            {
                int round = 2;   // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));   // DWMWA_WINDOW_CORNER_PREFERENCE
            }
            catch { }
        }

        // Elmosas bekapcsolasa az ablak mogott. Visszaadja, sikerult-e.
        public static bool EnableBlurBehind(IntPtr hwnd)
        {
            try
            {
                ACCENT_POLICY accent = new ACCENT_POLICY();
                accent.AccentState = 3;   // ACCENT_ENABLE_BLURBEHIND
                int size = Marshal.SizeOf(typeof(ACCENT_POLICY));
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    WINCOMPATTRDATA data = new WINCOMPATTRDATA();
                    data.Attribute = 19;  // WCA_ACCENT_POLICY
                    data.Data = ptr;
                    data.SizeOfData = size;
                    return SetWindowCompositionAttribute(hwnd, ref data) != 0;
                }
                finally { Marshal.FreeHGlobal(ptr); }
            }
            catch { return false; }
        }

        // Az asztal ikonjait tarto ablak (Progman, vagy regebbi Windowson egy WorkerW).
        public static IntPtr FindDesktopHost()
        {
            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                return progman;
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) { found = h; return false; }
                return true;
            }, IntPtr.Zero);
            return found != IntPtr.Zero ? found : progman;
        }

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        static IntPtr DesktopListView(IntPtr host, out IntPtr defView)
        {
            defView = FindWindowEx(host, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defView == IntPtr.Zero) return IntPtr.Zero;
            return FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
        }

        // Latszanak-e a Windows sajat asztali ikonjai ("Asztali ikonok megjelenitese").
        public static bool DesktopIconsVisible(IntPtr host)
        {
            IntPtr defView;
            IntPtr list = DesktopListView(host, out defView);
            return list != IntPtr.Zero && IsWindowVisible(list);
        }

        // Ugyanaz, mint az asztalon jobb klikk > Nezet > Asztali ikonok megjelenitese (ki-be kapcsol).
        public static void ToggleDesktopIcons(IntPtr host)
        {
            IntPtr defView;
            DesktopListView(host, out defView);
            if (defView != IntPtr.Zero) SendMessage(defView, 0x0111, new IntPtr(0x7402), IntPtr.Zero);
        }

        // Az asztal frissitese: pontosan az a parancs, amit az asztalon az F5 / jobb klikk > Frissites kuld.
        public static void RefreshDesktop(IntPtr host)
        {
            IntPtr defView;
            DesktopListView(host, out defView);
            if (defView != IntPtr.Zero) SendMessage(defView, 0x0111, new IntPtr(0x7103), IntPtr.Zero);
        }

        // Az asztali ikonracs koze keppontban (0,0 ha nem sikerult kiolvasni).
        public static void GetDesktopIconSpacing(IntPtr host, out int cx, out int cy)
        {
            cx = 0; cy = 0;
            IntPtr defView = FindWindowEx(host, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defView == IntPtr.Zero) return;
            IntPtr list = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
            if (list == IntPtr.Zero) return;
            long r = SendMessage(list, LVM_GETITEMSPACING, IntPtr.Zero, IntPtr.Zero).ToInt64();
            cx = (int)(r & 0xFFFF);
            cy = (int)((r >> 16) & 0xFFFF);
        }
    }
}
