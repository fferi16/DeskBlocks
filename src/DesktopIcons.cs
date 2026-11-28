using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Asztalfiok
{
    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOleServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppvObject);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser
    {
        void GetWindow(); void ContextSensitiveHelp(); void InsertMenusSB(); void SetMenuSB(); void RemoveMenusSB();
        void SetStatusTextSB(); void EnableModelessSB(); void TranslateAcceleratorSB(); void BrowseObject();
        void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
        [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object ppshv);
    }

    [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView
    {
        [PreserveSig] int GetCurrentViewMode(out uint pViewMode);
        [PreserveSig] int SetCurrentViewMode(uint ViewMode);
        [PreserveSig] int GetFolder(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        [PreserveSig] int Item(int iItemIndex, out IntPtr ppidl);
        [PreserveSig] int ItemCount(uint uFlags, out int pcItems);
        [PreserveSig] int Items(uint uFlags, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        [PreserveSig] int GetSelectionMarkedItem(out int piItem);
        [PreserveSig] int GetFocusedItem(out int piItem);
        [PreserveSig] int GetItemPosition(IntPtr pidl, out POINT ppt);
        [PreserveSig] int GetSpacing(out POINT ppt);
        [PreserveSig] int GetDefaultSpacing(out POINT ppt);
        [PreserveSig] int GetAutoArrange();
        [PreserveSig] int SelectItem(int iItem, uint dwFlags);
        [PreserveSig] int SelectAndPositionItems(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, [MarshalAs(UnmanagedType.LPArray)] POINT[] apt, uint dwFlags);
    }

    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellView
    {
        void GetWindow(); void ContextSensitiveHelp(); void TranslateAccelerator(); void EnableModeless(); void UIActivate();
        [PreserveSig] int Refresh();
    }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder
    {
        void ParseDisplayName(); void EnumObjects(); void BindToObject(); void BindToStorage();
        void CompareIDs(); void CreateViewObject(); void GetAttributesOf(); void GetUIObjectOf();
        [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr pName);
    }

    // Az asztali ikonok helyenek lekerdezese es egy ikon elhelyezese (fajlokhoz nem nyul).
    static class DesktopIcons
    {
        const uint SVGIO_ALLVIEW = 2;
        const uint SVSI_POSITIONITEM = 0x80;
        const uint SHGDN_FORPARSING = 0x8000;

        [DllImport("shell32.dll")]
        static extern int SHGetDesktopFolder([MarshalAs(UnmanagedType.Interface)] out IShellFolder ppshf);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int StrRetToBufW(IntPtr pstr, IntPtr pidl, StringBuilder pszBuf, uint cchBuf);

        static IFolderView GetView()
        {
            return GetViewObject() as IFolderView;
        }

        // Az asztal frissitese - ugyanaz, mint az asztalon az F5. Az ikonok helye megmarad.
        public static void RefreshDesktop()
        {
            IShellView sv = GetViewObject() as IShellView;
            if (sv != null) sv.Refresh();
        }

        static object GetViewObject()
        {
            Type t = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"));
            object shellWindows = Activator.CreateInstance(t);
            object[] args = new object[] { 0, null, 8, 0, 1 };   // asztal, ures, SWC_DESKTOP, hwnd(ki), SWFO_NEEDDISPATCH
            ParameterModifier pm = new ParameterModifier(5);
            pm[3] = true;
            object disp = t.InvokeMember("FindWindowSW", BindingFlags.InvokeMethod, null, shellWindows, args, new ParameterModifier[] { pm }, null, null);
            if (disp == null) return null;
            IOleServiceProvider sp = (IOleServiceProvider)disp;
            Guid sidTopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
            Guid iidShellBrowser = new Guid("000214E2-0000-0000-C000-000000000046");
            object ob;
            if (sp.QueryService(ref sidTopLevelBrowser, ref iidShellBrowser, out ob) != 0 || ob == null) return null;
            object ov;
            if (((IShellBrowser)ob).QueryActiveShellView(out ov) != 0 || ov == null) return null;
            return ov;
        }

        static string ParsingName(IShellFolder folder, IntPtr pidl)
        {
            IntPtr strret = Marshal.AllocCoTaskMem(600);
            try
            {
                for (int i = 0; i < 600; i++) Marshal.WriteByte(strret, i, 0);
                if (folder.GetDisplayNameOf(pidl, SHGDN_FORPARSING, strret) != 0) return null;
                StringBuilder sb = new StringBuilder(1024);
                if (StrRetToBufW(strret, pidl, sb, 1024) != 0) return null;
                return sb.ToString();
            }
            finally { Marshal.FreeCoTaskMem(strret); }
        }

        // Minden asztali elem teljes utja es az ikonja helye (az asztal sajat koordinataiban, keppont).
        public static Dictionary<string, POINT> GetItems()
        {
            Dictionary<string, POINT> map = new Dictionary<string, POINT>(StringComparer.OrdinalIgnoreCase);
            IFolderView fv = GetView();
            if (fv == null) return map;
            IShellFolder desk;
            if (SHGetDesktopFolder(out desk) != 0 || desk == null) return map;
            int count;
            if (fv.ItemCount(SVGIO_ALLVIEW, out count) != 0) return map;
            for (int i = 0; i < count; i++)
            {
                IntPtr pidl;
                if (fv.Item(i, out pidl) != 0 || pidl == IntPtr.Zero) continue;
                try
                {
                    string name = ParsingName(desk, pidl);
                    POINT pt;
                    if (name != null && fv.GetItemPosition(pidl, out pt) == 0) map[name] = pt;
                }
                finally { Marshal.FreeCoTaskMem(pidl); }
            }
            return map;
        }

        // Az ikonok bal felso sarka az asztal sajat koordinataiban (keppont).
        public static List<POINT> GetPositions()
        {
            List<POINT> list = new List<POINT>();
            IFolderView fv = GetView();
            if (fv == null) return list;
            int count;
            if (fv.ItemCount(SVGIO_ALLVIEW, out count) != 0) return list;
            for (int i = 0; i < count; i++)
            {
                IntPtr pidl;
                if (fv.Item(i, out pidl) != 0 || pidl == IntPtr.Zero) continue;
                try
                {
                    POINT pt;
                    if (fv.GetItemPosition(pidl, out pt) == 0) list.Add(pt);
                }
                finally { Marshal.FreeCoTaskMem(pidl); }
            }
            return list;
        }

        // Egy asztali elem ikonjanak athelyezese. Igaz, ha megvolt az elem (vagy nincs mit tenni).
        // Hamis, ha az elem meg nem jelent meg az asztalon - ilyenkor kicsit kesobb ujra lehet probalni.
        public static bool TrySetPosition(string path, int x, int y)
        {
            IFolderView fv = GetView();
            if (fv == null) return true;
            if (fv.GetAutoArrange() == 0) return true;   // automatikus elrendezesnel nem lehet helyet megadni
            IShellFolder desk;
            if (SHGetDesktopFolder(out desk) != 0 || desk == null) return true;
            int count;
            if (fv.ItemCount(SVGIO_ALLVIEW, out count) != 0) return true;
            for (int i = 0; i < count; i++)
            {
                IntPtr pidl;
                if (fv.Item(i, out pidl) != 0 || pidl == IntPtr.Zero) continue;
                try
                {
                    string name = ParsingName(desk, pidl);
                    if (name == null || !string.Equals(name, path, StringComparison.OrdinalIgnoreCase)) continue;
                    POINT pt;
                    pt.X = x;
                    pt.Y = y;
                    fv.SelectAndPositionItems(1, new IntPtr[] { pidl }, new POINT[] { pt }, SVSI_POSITIONITEM);
                    return true;
                }
                finally { Marshal.FreeCoTaskMem(pidl); }
            }
            return false;
        }
    }
}
