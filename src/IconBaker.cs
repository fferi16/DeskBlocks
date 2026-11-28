using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Asztalfiok
{
    // A blokk mappajanak ikonjat rajzolja meg: lekerekitett, attetszo negyzet a benne levo ikonok kicsinyitett kepevel
    // (mint egy Android-mappa). A kepet a mappa sajat ikonjakent allitja be, igy a Windows rajzolja ki az asztalon.
    static class IconBaker
    {
        const double Logical = 64;
        static readonly int[] Sizes = new int[] { 256, 64, 48, 32 };

        // Mibol all a kep: az elso 9 elem. Ha ez nem valtozik, nem kell ujrarajzolni.
        public static string Signature(BlockData b)
        {
            StringBuilder sb = new StringBuilder();
            int max = b.Items.Count <= 4 ? 4 : 9;
            sb.Append("v6:").Append(b.Items.Count == 0 ? 0 : max).Append(':');
            for (int i = 0; i < b.Items.Count && i < max; i++) sb.Append(b.Items[i].Path).Append('|');
            return sb.ToString();
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        struct SHFOLDERCUSTOMSETTINGS
        {
            public uint dwSize;
            public uint dwMask;
            public IntPtr pvid;
            public string pszWebViewTemplate;
            public uint cchWebViewTemplate;
            public string pszWebViewTemplateVersion;
            public string pszInfoTip;
            public uint cchInfoTip;
            public IntPtr pclsid;
            public uint dwFlags;
            public string pszIconFile;
            public uint cchIconFile;
            public int iIconIndex;
            public string pszLogo;
            public uint cchLogo;
        }

        // A Windows sajat fuggvenye egy mappa testreszabasahoz (ezt hasznalja a Tulajdonsagok > Testreszabas > Ikoncsere is).
        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SHGetSetFolderCustomSettings(ref SHFOLDERCUSTOMSETTINGS pfcs, string pszPath, uint dwReadWrite);

        // A desktop.ini-ben eppen beallitott kepfajl (ahogy ott szerepel: teljes ut vagy fajlnev), vagy null.
        static string CurrentIconValue(string ini)
        {
            try
            {
                if (!File.Exists(ini)) return null;
                foreach (string line in File.ReadAllLines(ini))
                {
                    if (!line.StartsWith("IconResource=", StringComparison.OrdinalIgnoreCase)) continue;
                    string v = line.Substring("IconResource=".Length);
                    int comma = v.LastIndexOf(',');
                    return (comma > 0 ? v.Substring(0, comma) : v).Trim();
                }
            }
            catch { }
            return null;
        }

        // Van-e ervenyes ikonja a mappanak: a beallitott kepfajl letezik, es ebben a mappaban van
        // (atnevezes utan a regi teljes ut mar nem jo, ilyenkor ujra kell rajzolni).
        public static bool HasIcon(BlockData b)
        {
            try
            {
                string v = CurrentIconValue(Path.Combine(b.Folder, "desktop.ini"));
                if (string.IsNullOrEmpty(v)) return false;
                string expected = Path.Combine(b.Folder, Path.GetFileName(v));
                if (Path.IsPathRooted(v) && !Store.SamePath(v, expected)) return false;
                return File.Exists(expected);
            }
            catch { return false; }
        }

        public static BitmapSource Render(BlockData b, int size)
        {
            UniformGrid mini = new UniformGrid();
            mini.Margin = new Thickness(6);
            if (b.Items.Count == 0)
            {
                mini.Rows = 1;
                mini.Columns = 1;
                TextBlock plus = new TextBlock();
                plus.Text = "+";
                plus.FontFamily = new FontFamily("Segoe UI");
                plus.FontSize = 30;
                plus.Foreground = Brushes.White;
                plus.HorizontalAlignment = HorizontalAlignment.Center;
                plus.VerticalAlignment = VerticalAlignment.Center;
                plus.Margin = new Thickness(0, -6, 0, 0);
                mini.Children.Add(plus);
            }
            else
            {
                int grid = b.Items.Count <= 4 ? 2 : 3;
                double cell = Math.Floor((Logical - 2 - 12 - 2) / grid);
                mini.Rows = grid;
                mini.Columns = grid;
                for (int i = 0; i < b.Items.Count && i < grid * grid; i++)
                {
                    Image img = new Image();
                    img.Width = cell - 2;
                    img.Height = cell - 2;
                    img.Margin = new Thickness(1);
                    img.Source = Icons.Get(b.Items[i].Path);
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    mini.Children.Add(img);
                }
            }

            Border tile = new Border();
            tile.Margin = new Thickness(1);
            tile.CornerRadius = new CornerRadius(17);
            tile.Background = TileWindow.Frozen(Color.FromArgb(0x66, 255, 255, 255));
            tile.BorderBrush = TileWindow.Frozen(Color.FromArgb(0x99, 255, 255, 255));
            tile.BorderThickness = new Thickness(1);
            tile.Child = mini;

            Grid root = new Grid();
            root.Width = Logical;
            root.Height = Logical;
            root.Children.Add(tile);
            double k = size / Logical;
            root.LayoutTransform = new ScaleTransform(k, k);
            root.Measure(new Size(size, size));
            root.Arrange(new Rect(0, 0, size, size));
            root.UpdateLayout();

            RenderTargetBitmap rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(root);
            rtb.Freeze();
            return rtb;
        }

        static byte[] ToPng(BitmapSource src)
        {
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(src));
            using (MemoryStream ms = new MemoryStream())
            {
                enc.Save(ms);
                return ms.ToArray();
            }
        }

        static void WriteIco(string path, List<byte[]> pngs)
        {
            using (FileStream fs = File.Create(path))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write((ushort)0);
                bw.Write((ushort)1);
                bw.Write((ushort)Sizes.Length);
                int offset = 6 + 16 * Sizes.Length;
                for (int i = 0; i < Sizes.Length; i++)
                {
                    byte dim = (byte)(Sizes[i] >= 256 ? 0 : Sizes[i]);
                    bw.Write(dim);
                    bw.Write(dim);
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)pngs[i].Length);
                    bw.Write((uint)offset);
                    offset += pngs[i].Length;
                }
                foreach (byte[] p in pngs) bw.Write(p);
            }
        }

        // Megrajzolja es beallitja a mappa ikonjat. A fajlnev minden alkalommal uj, hogy a Windows biztosan frissitse.
        public static void Bake(BlockData b)
        {
            try
            {
                string folder = b.Folder;
                List<byte[]> pngs = new List<byte[]>();
                foreach (int s in Sizes) pngs.Add(ToPng(Render(b, s)));

                // Hogyan cserelunk kepet (kimerve, ez az egyetlen megbizhato ut):
                //  - minden kep UJ fajlnevet kap (azonos nevu fajl tartalmat a Windows nem olvassa ujra),
                //  - a mappa ikonjat a Windows SAJAT mappa-testreszabo fuggvenyevel allitjuk be; ha a desktop.ini-t
                //    kezzel irnank at, a Windows neha a regi tartalmat hasznalna, es sima sarga mappat mutatna,
                //  - az eppen hasznalt kepfajl a helyen marad, csak a nala regebbieket takaritjuk el.
                string ini = Path.Combine(folder, "desktop.ini");
                string current = Path.GetFileName(CurrentIconValue(ini) ?? "");
                foreach (string old in Directory.GetFiles(folder, "*.ico"))
                {
                    if (!Store.IsHelperFile(old)) continue;   // csak a sajat kepfajljainkhoz nyulunk
                    if (string.Equals(Path.GetFileName(old), current, StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.SetAttributes(old, FileAttributes.Normal); File.Delete(old); } catch { }
                }
                string name = Store.IconPrefix + DateTime.Now.Ticks.ToString("x") + ".ico";
                string ico = Path.Combine(folder, name);
                WriteIco(ico, pngs);
                File.SetAttributes(ico, FileAttributes.Hidden | FileAttributes.System);

                SHFOLDERCUSTOMSETTINGS fcs = new SHFOLDERCUSTOMSETTINGS();
                fcs.dwSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(SHFOLDERCUSTOMSETTINGS));
                fcs.dwMask = 0x10;            // FCSM_ICONFILE
                fcs.pszIconFile = ico;
                fcs.iIconIndex = 0;
                int hr = SHGetSetFolderCustomSettings(ref fcs, folder, 0x2);   // FCS_FORCEWRITE
                if (hr != 0)
                {
                    // Tartalek: kezi beallitas (ritkan kellhet, pl. ha a fuggveny nem erheto el).
                    Store.Log("A mappa ikonjanak beallitasa a Windows fuggvenyevel nem sikerult (hr=" + hr + "), kezi beallitas: " + b.Name);
                    Store.ClearAttributes(ini);
                    File.WriteAllText(ini, "[.ShellClassInfo]\r\nIconResource=" + ico + ",0\r\n", Encoding.Unicode);
                    File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
                    File.SetAttributes(folder, File.GetAttributes(folder) | FileAttributes.ReadOnly);
                    Native.NotifyFolderChanged(folder);
                }
                b.IconSig = Signature(b);
            }
            catch (Exception ex) { Store.Log("A blokk ikonjat nem sikerult elkesziteni (" + b.Name + "): " + ex.Message); }
        }
    }
}
