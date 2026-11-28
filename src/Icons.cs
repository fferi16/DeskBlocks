using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskBlocks
{
    // 48 keppontos rendszerikonok lekerese es gyorsitotarazasa.
    static class Icons
    {
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        static IImageList imageList;

        public static ImageSource Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            ImageSource src;
            if (cache.TryGetValue(path, out src)) return src;
            src = Load(path);
            cache[path] = src;
            return src;
        }

        public static void Forget(string path)
        {
            if (!string.IsNullOrEmpty(path)) cache.Remove(path);
        }

        static ImageSource Load(string path)
        {
            try
            {
                SHFILEINFO info = new SHFILEINFO();
                IntPtr r = Native.SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), Native.SHGFI_SYSICONINDEX);
                if (r == IntPtr.Zero) return null;
                if (imageList == null)
                {
                    Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                    int hr = Native.SHGetImageList(Native.SHIL_EXTRALARGE, ref iid, out imageList);
                    if (hr != 0 || imageList == null) return null;
                }
                IntPtr hIcon;
                if (imageList.GetIcon(info.iIcon, Native.ILD_TRANSPARENT, out hIcon) != 0 || hIcon == IntPtr.Zero) return null;
                try
                {
                    BitmapSource bmp = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    bmp.Freeze();
                    return bmp;
                }
                finally { Native.DestroyIcon(hIcon); }
            }
            catch (Exception ex)
            {
                Store.Log("Ikon hiba (" + path + "): " + ex.Message);
                return null;
            }
        }
    }
}
