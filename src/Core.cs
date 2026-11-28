using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using SD = System.Drawing;
using VB = Microsoft.VisualBasic.FileIO;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("DeskBlocks")]
[assembly: AssemblyProduct("DeskBlocks")]
[assembly: AssemblyDescription("Android-style icon blocks for the Windows desktop")]
[assembly: AssemblyVersion("2.0.0.0")]

namespace DeskBlocks
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (Mutex mutex = new Mutex(true, "DeskBlocks_SingleInstance_7C1E", out created))
            {
                if (!created) return;   // mar fut
                WF.Application.EnableVisualStyles();
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    Store.Log("Varatlan hiba: " + e.Exception);
                    e.Handled = true;
                };
                Core core = new Core();
                core.Start();
                app.Run();
            }
        }
    }

    // A blokk egy valodi mappa az Asztalon. A Windows rajzolja ki (sajat ikonnal), ez a program pedig
    // a mappa ikonja folott kezeli a kattintast, a huzast es a kinyilo "Android-mappat".
    class Core
    {
        public static double Scale = 1.0;           // keppont / WPF-egyseg
        public IntPtr DesktopHost = IntPtr.Zero;
        public double SpacingX = 100;               // az asztali ikonracs koze (WPF-egyseg)
        public double SpacingY = 122;
        public double CellW { get { return SpacingX; } }
        public double CellH { get { return SpacingY; } }
        // Igaz, amig a felhasznalo egy elemet huz ki egy nyitott blokkbol.
        public bool DragActive;

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "DeskBlocks";

        readonly List<TileWindow> tiles = new List<TileWindow>();
        WF.NotifyIcon tray;
        DispatcherTimer watchdog;
        FolderPopup popup;
        bool rebuilding, quitting;
        int tick;

        static string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }

        public void Start()
        {
            Store.Init();
            Store.Load();
            L.Apply(Store.Data.Language);
            try
            {
                using (SD.Graphics g = SD.Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96.0;
            }
            catch { Scale = 1.0; }
            DesktopHost = Native.FindDesktopHost();
            ReadSpacing();

            foreach (BlockData b in new List<BlockData>(Store.Data.Blocks))
            {
                if (!Store.Locate(b)) { Store.Data.Blocks.Remove(b); continue; }   // a mappajat toroltek
                Store.Sync(b);
                EnsureIcon(b);
            }
            Store.Save();

            BuildTiles();
            UpdatePositions();
            BuildTray();

            watchdog = new DispatcherTimer();
            watchdog.Interval = TimeSpan.FromSeconds(1);
            watchdog.Tick += delegate { Watch(); };
            watchdog.Start();

            StartFolderWatcher();
        }

        // Az Asztal mappa (es a blokkmappak) figyelese: ha barmi be- vagy kikerul, azonnal frissitunk,
        // nem varjuk meg a masodpercenkenti ellenorzest.
        FileSystemWatcher folderWatcher;
        DispatcherTimer changeTimer;

        void StartFolderWatcher()
        {
            try
            {
                folderWatcher = new FileSystemWatcher(Store.DesktopDir);
                folderWatcher.IncludeSubdirectories = true;
                folderWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
                folderWatcher.Created += delegate { QueueChange(); };
                folderWatcher.Deleted += delegate { QueueChange(); };
                folderWatcher.Renamed += delegate { QueueChange(); };
                folderWatcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Store.Log("A mappafigyelo nem indult el: " + ex.Message); }
        }

        // A figyelo mas szalon szol: atadjuk a fo szalnak, es a gyors egymas utani jelzeseket egybe vonjuk.
        void QueueChange()
        {
            try
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (quitting) return;
                    if (changeTimer == null)
                    {
                        changeTimer = new DispatcherTimer();
                        changeTimer.Interval = TimeSpan.FromMilliseconds(120);
                        changeTimer.Tick += delegate
                        {
                            changeTimer.Stop();
                            if (quitting || rebuilding || DragActive) return;
                            if (popup == null) SyncAll();
                            UpdatePositions();
                        };
                    }
                    changeTimer.Stop();
                    changeTimer.Start();
                }));
            }
            catch { }
        }

        void ReadSpacing()
        {
            int cx, cy;
            Native.GetDesktopIconSpacing(DesktopHost, out cx, out cy);
            if (cx >= 70 && cx <= 400 && cy >= 90 && cy <= 400)
            {
                SpacingX = cx / Scale;
                SpacingY = cy / Scale;
            }
        }

        // A mappa ikonjanak ujrarajzolasa, ha a blokk tartalma megvaltozott (vagy meg nincs ikonja).
        public void EnsureIcon(BlockData b)
        {
            try
            {
                if (string.IsNullOrEmpty(b.Folder) || !Directory.Exists(b.Folder)) return;
                if (b.IconSig == IconBaker.Signature(b) && IconBaker.HasIcon(b)) return;
                IconBaker.Bake(b);
                Store.Save();
            }
            catch (Exception ex) { Store.Log("Ikon frissitese nem sikerult: " + ex.Message); }
        }

        // --- az asztali ikonracs ---

        // Az asztali ikonok altal foglalt cellak ("kepernyo|oszlop|sor").
        readonly HashSet<string> iconCells = new HashSet<string>();

        void RefreshIconCells()
        {
            iconCells.Clear();
            try
            {
                int vx = WF.SystemInformation.VirtualScreen.Left;
                int vy = WF.SystemInformation.VirtualScreen.Top;
                double spx = SpacingX * Scale, spy = SpacingY * Scale;
                foreach (POINT p in DesktopIcons.GetPositions())
                {
                    int sx = p.X + vx, sy = p.Y + vy;
                    WF.Screen s = WF.Screen.FromPoint(new SD.Point(sx + 30, sy + 30));
                    int col = (int)Math.Floor((sx - s.WorkingArea.Left + 1) / spx);
                    int row = (int)Math.Floor((sy - s.WorkingArea.Top + 1) / spy);
                    iconCells.Add(s.DeviceName + "|" + col + "|" + row);
                }
            }
            catch (Exception ex) { Store.Log("Asztali ikonok lekerdezese nem sikerult: " + ex.Message); }
        }

        // A megadott cellahoz legkozelebbi szabad cella kozeppontja (keppont).
        void FreeCellNear(WF.Screen s, int nearCol, int nearRow, out int px, out int py)
        {
            RefreshIconCells();
            double spx = SpacingX * Scale, spy = SpacingY * Scale;
            int maxCol = Math.Max(0, (int)Math.Floor((s.WorkingArea.Width - spx) / spx + 0.001));
            int maxRow = Math.Max(0, (int)Math.Floor((s.WorkingArea.Height - spy) / spy + 0.001));
            int best = int.MaxValue, bc = Math.Min(maxCol, Math.Max(0, nearCol)), br = Math.Min(maxRow, Math.Max(0, nearRow));
            for (int c = 0; c <= maxCol; c++)
            {
                for (int r = 0; r <= maxRow; r++)
                {
                    if (iconCells.Contains(s.DeviceName + "|" + c + "|" + r)) continue;
                    int d = (c - nearCol) * (c - nearCol) + (r - nearRow) * (r - nearRow);
                    if (d < best) { best = d; bc = c; br = r; }
                }
            }
            px = s.WorkingArea.Left + (int)Math.Round(bc * spx + spx / 2);
            py = s.WorkingArea.Top + (int)Math.Round(br * spy + spy / 2);
        }

        // A lathatatlan retegeket a blokkmappak ikonjainak cellajara allitja.
        void UpdatePositions()
        {
            if (tiles.Count == 0) return;
            if (!Native.DesktopIconsVisible(DesktopHost))
            {
                foreach (TileWindow t in tiles) t.Unplace();
                return;
            }
            Dictionary<string, POINT> items;
            try { items = DesktopIcons.GetItems(); }
            catch (Exception ex) { Store.Log("Ikonhelyek lekerdezese nem sikerult: " + ex.Message); return; }
            // A Windows a munkaterulet magassagahoz igazitja az ikonracs sorkozet (pl. dokk vagy talca megjelenesekor),
            // ezert minden igazitas elott ujra kell olvasni.
            ReadSpacing();
            int vx = WF.SystemInformation.VirtualScreen.Left;
            int vy = WF.SystemInformation.VirtualScreen.Top;
            double spx = SpacingX * Scale, spy = SpacingY * Scale;
            foreach (TileWindow t in tiles)
            {
                POINT p;
                string folder = (t.Block.Folder ?? "").TrimEnd('\\');
                if (folder.Length == 0 || !items.TryGetValue(folder, out p)) { t.Unplace(); continue; }
                int sx = p.X + vx, sy = p.Y + vy;
                WF.Screen s = WF.Screen.FromPoint(new SD.Point(sx + 30, sy + 30));
                int col = (int)Math.Floor((sx - s.WorkingArea.Left + 1) / spx);
                int row = (int)Math.Floor((sy - s.WorkingArea.Top + 1) / spy);
                t.PlaceAtPixel(s.WorkingArea.Left + (int)Math.Round(col * spx), s.WorkingArea.Top + (int)Math.Round(row * spy));
            }
        }

        // Egy asztali elem ikonjat a megadott kepernyopont cellajaba teszi, amint az elem megjelent az asztalon.
        void PositionOnDesktop(string path, int px, int py, Action done)
        {
            if (!Native.DesktopIconsVisible(DesktopHost)) { if (done != null) done(); return; }
            WF.Screen s = WF.Screen.FromPoint(new SD.Point(px, py));
            double spx = SpacingX * Scale, spy = SpacingY * Scale;
            int col = (int)Math.Floor((px - s.WorkingArea.Left) / spx);
            int row = (int)Math.Floor((py - s.WorkingArea.Top) / spy);
            int lx = s.WorkingArea.Left - WF.SystemInformation.VirtualScreen.Left + (int)Math.Round(col * spx) + 20;
            int ly = s.WorkingArea.Top - WF.SystemInformation.VirtualScreen.Top + (int)Math.Round(row * spy) + 2;

            // Elso probalkozas AZONNAL: ha az elem mar az asztalon van (pl. egy blokkot huzunk arrebb), nincs varakozas.
            bool placed;
            try { placed = DesktopIcons.TrySetPosition(path, lx, ly); }
            catch (Exception ex) { Store.Log("Ikon elhelyezese nem sikerult: " + ex.Message); placed = true; }
            if (placed)
            {
                if (done != null) done();
                return;
            }

            // Az elem meg nem jelent meg az asztalon (most koltozott ki): suru ujraprobalkozas, amig meg nem jon.
            int tries = 0;
            DispatcherTimer timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(50);
            timer.Tick += delegate
            {
                tries++;
                bool ok;
                try { ok = DesktopIcons.TrySetPosition(path, lx, ly); }
                catch (Exception ex) { Store.Log("Ikon elhelyezese nem sikerult: " + ex.Message); ok = true; }
                if (ok || tries >= 80)
                {
                    timer.Stop();
                    if (done != null) done();
                }
            };
            timer.Start();
        }

        // A blokk ikonjanak athelyezese az asztalon (a felhasznalo elhuzta).
        public void MoveBlockIcon(TileWindow tile, int px, int py)
        {
            // A kattintasi reteg azonnal az uj cellara all, az ikon pedig varakozas nelkul koveti.
            WF.Screen s = WF.Screen.FromPoint(new SD.Point(px, py));
            double spx = SpacingX * Scale, spy = SpacingY * Scale;
            int col = (int)Math.Floor((px - s.WorkingArea.Left) / spx);
            int row = (int)Math.Floor((py - s.WorkingArea.Top) / spy);
            tile.PlaceAtPixel(s.WorkingArea.Left + (int)Math.Round(col * spx), s.WorkingArea.Top + (int)Math.Round(row * spy));
            PositionOnDesktop(tile.Block.Folder, px, py, delegate { UpdatePositions(); });
        }

        // --- retegek ---

        void BuildTiles()
        {
            foreach (BlockData b in Store.Data.Blocks) AddTile(b);
        }

        TileWindow AddTile(BlockData b)
        {
            TileWindow t = new TileWindow(this, b);
            tiles.Add(t);
            t.Show();
            return t;
        }

        TileWindow TileOf(BlockData b)
        {
            foreach (TileWindow t in tiles) if (t.Block == b) return t;
            return null;
        }

        // A megadott kepernyopont (keppont) alatti blokk, vagy null.
        public TileWindow TileAtPixel(int px, int py)
        {
            foreach (TileWindow t in tiles)
            {
                if (!t.Placed) continue;
                double l = t.Left * Scale, tp = t.Top * Scale;
                if (px >= l && px < l + t.Width * Scale && py >= tp && py < tp + t.Height * Scale) return t;
            }
            return null;
        }

        public void SetDropHighlight(TileWindow target)
        {
            foreach (TileWindow t in tiles) t.SetDropHighlight(t == target);
        }

        void RemoveTile(TileWindow t)
        {
            tiles.Remove(t);
            t.ClosingByApp = true;
            try { t.Close(); } catch { }
        }

        void Watch()
        {
            if (quitting || rebuilding) return;
            IntPtr host = Native.FindDesktopHost();
            if (host == IntPtr.Zero) return;
            bool bad = host != DesktopHost;
            foreach (TileWindow t in tiles)
                if (t.Hwnd == IntPtr.Zero || !Native.IsWindow(t.Hwnd)) bad = true;
            if (bad)
            {
                // Ujraindult a Windows Intezo: az asztal uj ablakot kapott, a retegeket ujra kell tenni.
                DesktopHost = host;
                RebuildTiles();
                return;
            }
            tick++;
            if (!DragActive && popup == null && tick % 2 == 0) SyncAll();
            UpdatePositions();
        }

        // A blokk = mappa: kovetjuk, ha a Fajlkezeloben valtozott a tartalma, atneveztek vagy toroltek.
        void SyncAll()
        {
            bool changed = false;
            foreach (TileWindow t in new List<TileWindow>(tiles))
            {
                BlockData b = t.Block;
                if (!Store.Locate(b))
                {
                    Store.Data.Blocks.Remove(b);
                    RemoveTile(t);
                    changed = true;
                    continue;
                }
                if (Store.Sync(b)) { changed = true; t.Refresh(); }
                else EnsureIcon(b);
            }
            if (changed) Store.Save();
        }

        void RebuildTiles()
        {
            rebuilding = true;
            try
            {
                if (popup != null) popup.SafeClose();
                foreach (TileWindow t in tiles)
                {
                    t.ClosingByApp = true;
                    try { t.Close(); } catch { }
                }
                tiles.Clear();
                ReadSpacing();
                BuildTiles();
                UpdatePositions();
            }
            finally { rebuilding = false; }
        }

        // --- muveletek ---

        public void OpenPopup(TileWindow tile, bool renameNow)
        {
            if (popup != null)
            {
                bool same = popup.TileWin == tile;
                popup.SafeClose();
                if (same && !renameNow) return;   // ujabb kattintas ugyanarra: becsuk
            }
            if (!Store.Locate(tile.Block)) return;
            if (Store.Sync(tile.Block)) { tile.Refresh(); Store.Save(); }
            FolderPopup p = new FolderPopup(this, tile, renameNow);
            popup = p;
            p.Closed += delegate
            {
                if (popup == p) popup = null;
                tile.SendToBottom();
            };
            p.Show();
            p.Activate();
        }

        public void OpenFolder(TileWindow tile)
        {
            try { Process.Start("explorer.exe", "\"" + tile.Block.Folder + "\""); }
            catch (Exception ex) { Store.Log("Mappa megnyitasa nem sikerult: " + ex.Message); }
        }

        // Atnevezes: a mappa neve a blokk neve. (Fajlrendszerbeli atnevezesnel az ikon a helyen marad.)
        public void RenameBlock(TileWindow tile, string name)
        {
            BlockData b = tile.Block;
            string old = (b.Folder ?? "").TrimEnd('\\');
            string clean = Store.Sanitize(name);
            string current = Path.GetFileName(old);
            if (string.Equals(current, clean, StringComparison.Ordinal)) return;
            try
            {
                string target;
                if (string.Equals(current, clean, StringComparison.OrdinalIgnoreCase))
                {
                    // csak kis-/nagybetu valtozik: ket lepesben, mert a ket nev a Windowsnak ugyanaz
                    string temp = Store.UniquePath(Store.DesktopDir, clean + " ~", true);
                    Directory.Move(old, temp);
                    target = Path.Combine(Store.DesktopDir, clean);
                    Directory.Move(temp, target);
                }
                else
                {
                    target = Store.UniquePath(Store.DesktopDir, clean, true);
                    Directory.Move(old, target);
                }
                Store.Rebase(b, target);
                b.Name = Path.GetFileName(target);
            }
            catch (Exception ex)
            {
                Store.Log("A blokk atnevezese nem sikerult: " + ex.Message);
                Warn(L.T("Nem sikerült átnevezni a blokkot (lehet, hogy egy fájlja éppen használatban van).",
                         "Could not rename the block (one of its files may be in use)."));
            }
            tile.Refresh();
            Store.Save();
        }

        BlockData OwnerOf(string path)
        {
            foreach (BlockData b in Store.Data.Blocks)
                if (Store.IsInDir(path, b.Folder)) return b;
            return null;
        }

        void Warn(string text)
        {
            // Kesleltetve, hogy egy folyamatban levo huzas ne akadjon meg a figyelmezteto ablak miatt.
            Application.Current.Dispatcher.BeginInvoke(new Action(delegate
            {
                MessageBox.Show(text, "DeskBlocks", MessageBoxButton.OK, MessageBoxImage.Warning);
            }));
        }

        // Elemek felvetele egy blokkba (rahuzas a blokk ikonjara).
        //  - asztali fajl, mappa, parancsikon (vagy masik blokk eleme): ATKOLTOZIK a blokk mappajaba
        //  - a kozos asztal parancsikonja: masolat keszul, az eredeti levetelehez rendszergazdai engedelyt kerunk
        //  - mashol levo parancsikon: masolat keszul; mashol levo fajl vagy mappa: parancsikon keszul ra
        public void AddItems(BlockData block, string[] files)
        {
            if (!Store.Locate(block)) return;
            List<string> failed = new List<string>();
            foreach (string raw in files)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string f = raw.TrimEnd('\\');
                if (!Store.Exists(f)) continue;
                if (Store.IsInDir(f, block.Folder)) continue;           // mar itt van
                bool isDir = Directory.Exists(f);
                if (isDir && Store.IsBlockFolder(f)) continue;          // blokkot nem teszunk blokkba
                string name = Path.GetFileName(f);
                try
                {
                    BlockData owner = OwnerOf(f);
                    if (owner != null || Store.IsInDir(f, Store.DesktopDir))
                    {
                        string dst = Store.UniquePath(block.Folder, name, isDir);
                        Store.MoveAny(f, dst);
                        ItemData item = null;
                        if (owner != null)
                        {
                            foreach (ItemData it in owner.Items) if (Store.SamePath(it.Path, f)) { item = it; break; }
                            if (item != null) owner.Items.Remove(item);
                            TileWindow ot = TileOf(owner);
                            if (ot != null) ot.Refresh();
                        }
                        if (item == null) item = new ItemData();
                        Icons.Forget(f);
                        item.Path = dst;
                        item.Name = Store.DisplayName(dst);
                        block.Items.Add(item);
                    }
                    else if (!isDir && Store.IsShortcut(f))
                    {
                        bool dup = false;
                        foreach (ItemData it in block.Items) if (Store.SamePath(it.Source, f)) { dup = true; break; }
                        if (dup) continue;
                        string dst = Store.UniquePath(block.Folder, name, false);
                        File.Copy(f, dst);
                        ItemData item = new ItemData();
                        item.Path = dst;
                        item.Source = f;
                        item.Name = Store.DisplayName(dst);
                        block.Items.Add(item);
                        if (Store.IsInDir(f, Store.PublicDesktopDir)) RemovePublicOriginal(item);
                    }
                    else
                    {
                        bool dup = false;
                        foreach (ItemData it in block.Items) if (Store.SamePath(it.Source, f)) { dup = true; break; }
                        if (dup) continue;
                        string dst = Store.UniquePath(block.Folder, name + ".lnk", false);
                        Store.CreateShortcut(f, dst);
                        ItemData item = new ItemData();
                        item.Path = dst;
                        item.Source = f;
                        item.Name = Store.DisplayName(dst);
                        block.Items.Add(item);
                    }
                }
                catch (Exception ex)
                {
                    Store.Log("Blokkba tetel nem sikerult (" + f + "): " + ex.Message);
                    failed.Add(name);
                }
            }
            Store.Save();
            if (failed.Count > 0)
                Warn(L.T("Nem sikerült a blokkba tenni (lehet, hogy éppen használatban van):",
                         "Could not put these into the block (they may be in use):") + "\n\n" + string.Join("\n", failed.ToArray()));
        }

        // A kozos asztalon maradt eredeti parancsikon levetele: ehhez rendszergazdai engedely kell (a Windows megkerdezi).
        // Ha a felhasznalo nem engedi, az eredeti az asztalon marad, a blokkban pedig ott a masolat.
        void RemovePublicOriginal(ItemData item)
        {
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
            {
                try
                {
                    string src = item.Source;
                    if (string.IsNullOrEmpty(src) || !File.Exists(src)) return;
                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c del /f /q \"" + src + "\"");
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    using (Process p = Process.Start(psi)) { if (p != null) p.WaitForExit(20000); }
                    if (!File.Exists(src)) { item.Source = null; Store.Save(); }
                }
                catch (Exception ex) { Store.Log("A kozos parancsikon levetele elmaradt (" + item.Source + "): " + ex.Message); }
            }));
        }

        // Az elem vissza az asztalra. A visszaadott ut az az asztali elem, amelynek az ikonjat el lehet helyezni.
        string ReturnToDesktop(ItemData item)
        {
            // Masolat egy parancsikonrol, amelynek az eredetije ma is az asztalon van: csak a masolat megy a Lomtarba.
            if (!string.IsNullOrEmpty(item.Source) && Store.IsShortcut(item.Path) && File.Exists(item.Source)
                && (Store.IsInDir(item.Source, Store.PublicDesktopDir) || Store.IsInDir(item.Source, Store.DesktopDir)))
            {
                if (File.Exists(item.Path))
                    VB.FileSystem.DeleteFile(item.Path, VB.UIOption.OnlyErrorDialogs, VB.RecycleOption.SendToRecycleBin);
                return item.Source;
            }
            string src = item.Path.TrimEnd('\\');
            bool isDir = Directory.Exists(src);
            string dst = Store.UniquePath(Store.DesktopDir, Path.GetFileName(src), isDir);
            Store.MoveAny(src, dst);
            return dst;
        }

        // Elem kivetele a blokkbol az asztalra; ha van ejtesi pont (keppont), az ikon oda kerul.
        public void MoveToDesktop(TileWindow tile, ItemData item, bool hasPoint, int px, int py)
        {
            try
            {
                string desktopPath = ReturnToDesktop(item);
                tile.Block.Items.Remove(item);
                Icons.Forget(item.Path);
                // Elobb az ikon keruljon a helyere (ez latszik eloszor), utana rajzoljuk ujra a blokk kepet.
                if (hasPoint && desktopPath != null) PositionOnDesktop(desktopPath, px, py, null);
                Store.Save();
                tile.Refresh();
            }
            catch (Exception ex)
            {
                Store.Log("Asztalra helyezes nem sikerult (" + item.Path + "): " + ex.Message);
                Warn(L.T("Nem sikerült az asztalra tenni (lehet, hogy éppen használatban van):",
                         "Could not put this on the desktop (it may be in use):") + "\n\n" + item.Name);
            }
        }

        // Elem athelyezese egyik blokkbol a masikba.
        public void MoveToBlock(TileWindow from, ItemData item, TileWindow to)
        {
            if (from == to) return;
            try
            {
                if (!Store.Locate(to.Block)) return;
                string src = item.Path.TrimEnd('\\');
                bool isDir = Directory.Exists(src);
                string dst = Store.UniquePath(to.Block.Folder, Path.GetFileName(src), isDir);
                Store.MoveAny(src, dst);
                from.Block.Items.Remove(item);
                Icons.Forget(src);
                item.Path = dst;
                item.Name = Store.DisplayName(dst);
                to.Block.Items.Add(item);
                Store.Save();
                from.Refresh();
                to.Refresh();
            }
            catch (Exception ex)
            {
                Store.Log("Athelyezes masik blokkba nem sikerult (" + item.Path + "): " + ex.Message);
                Warn(L.T("Nem sikerült áthelyezni (lehet, hogy éppen használatban van):",
                         "Could not move this (it may be in use):") + "\n\n" + item.Name);
            }
        }

        // Amint a blokk ikonja megjelent az asztalon (es a reteg raallt), lefuttatja a teendot.
        void WhenPlaced(TileWindow tile, Action action)
        {
            int tries = 0;
            DispatcherTimer timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(200);
            timer.Tick += delegate
            {
                tries++;
                UpdatePositions();
                if (tile.Placed || tries >= 25)
                {
                    timer.Stop();
                    if (tile.Placed) action();
                }
            };
            timer.Start();
        }

        public void NewBlock(TileWindow near)
        {
            BlockData b = new BlockData();
            b.Id = Guid.NewGuid().ToString("N");
            b.Name = L.T("Új blokk", "New block");
            try { Store.CreateFolder(b); }
            catch (Exception ex)
            {
                Store.Log("Uj blokk mappajat nem sikerult letrehozni: " + ex.Message);
                Warn(L.T("Nem sikerült létrehozni az új blokk mappáját az Asztalon.",
                         "Could not create the new block's folder on the Desktop."));
                return;
            }
            IconBaker.Bake(b);
            Store.Data.Blocks.Add(b);
            Store.Save();
            TileWindow t = AddTile(b);

            // Hova keruljon: a kiindulo blokk ala (vagy a kepernyo jobb szelere), a legkozelebbi szabad cellaba.
            WF.Screen s = WF.Screen.PrimaryScreen;
            double spx = SpacingX * Scale, spy = SpacingY * Scale;
            int col = Math.Max(0, (int)Math.Floor(s.WorkingArea.Width / spx) - 2), row = 1;
            if (near != null && near.Placed)
            {
                int cx = (int)((near.Left + near.Width / 2) * Scale), cy = (int)((near.Top + near.Height / 2) * Scale);
                s = WF.Screen.FromPoint(new SD.Point(cx, cy));
                col = (int)Math.Floor((cx - s.WorkingArea.Left) / spx);
                row = (int)Math.Floor((cy - s.WorkingArea.Top) / spy) + 1;
            }
            int px, py;
            FreeCellNear(s, col, row, out px, out py);
            PositionOnDesktop(b.Folder, px, py, delegate
            {
                WhenPlaced(t, delegate { OpenPopup(t, true); });
            });
        }

        public void DeleteBlock(TileWindow tile)
        {
            MessageBoxResult res = MessageBox.Show(
                L.T("Törlöd a(z) „" + tile.Block.Name + "” blokkot?\n\nA benne lévő elemek visszakerülnek az asztalra, semmi nem vész el.",
                    "Delete the block “" + tile.Block.Name + "”?\n\nIts contents go back to the desktop; nothing is lost."),
                "DeskBlocks", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (res != MessageBoxResult.Yes) return;
            if (popup != null) popup.SafeClose();
            BlockData b = tile.Block;
            int failed = 0;
            foreach (ItemData it in new List<ItemData>(b.Items))
            {
                try
                {
                    ReturnToDesktop(it);
                    b.Items.Remove(it);
                    Icons.Forget(it.Path);
                }
                catch (Exception ex)
                {
                    failed++;
                    Store.Log("Blokk torlese: nem sikerult az asztalra tenni (" + it.Path + "): " + ex.Message);
                }
            }
            if (failed > 0)
            {
                // Ami nem ment at, az a mappaban marad, es a blokk is megmarad vele.
                Store.Save();
                tile.Refresh();
                Warn(L.T(failed + " elemet nem sikerült az asztalra tenni (lehet, hogy használatban van), ezért a blokk megmaradt velük.",
                         failed + " item(s) could not be put on the desktop (they may be in use), so the block was kept with them."));
                return;
            }
            try
            {
                string folder = b.Folder;
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                {
                    // A blokk sajat segedfajljai (jelolo, desktop.ini, ikon) torolhetok; ha mas is maradt, a mappa megmarad.
                    foreach (string f in Directory.GetFiles(folder))
                    {
                        if (!Store.IsHelperFile(f)) continue;
                        File.SetAttributes(f, FileAttributes.Normal);
                        File.Delete(f);
                    }
                    if (Directory.GetFileSystemEntries(folder).Length == 0)
                    {
                        File.SetAttributes(folder, FileAttributes.Directory);
                        Directory.Delete(folder);
                    }
                }
            }
            catch (Exception ex) { Store.Log("Blokkmappa torlese nem sikerult: " + ex.Message); }
            Store.Data.Blocks.Remove(b);
            RemoveTile(tile);
            Store.Save();
        }

        public void Quit()
        {
            quitting = true;
            try { if (folderWatcher != null) { folderWatcher.EnableRaisingEvents = false; folderWatcher.Dispose(); } } catch { }
            try { if (popup != null) popup.SafeClose(); } catch { }
            try { if (tray != null) { tray.Visible = false; tray.Dispose(); } } catch { }
            foreach (TileWindow t in tiles)
            {
                t.ClosingByApp = true;
                try { t.Close(); } catch { }
            }
            tiles.Clear();
            Application.Current.Shutdown();
        }

        // --- talcaikon ---

        void BuildTray()
        {
            tray = new WF.NotifyIcon();
            tray.Text = "DeskBlocks";
            try { tray.Icon = MakeTrayIcon(); } catch { tray.Icon = SD.SystemIcons.Application; }

            BuildTrayMenu();
            tray.Visible = true;
        }

        // A talcaikon menuje a valasztott nyelven. Nyelvvaltaskor ujraepitjuk.
        void BuildTrayMenu()
        {
            WF.ContextMenuStrip menu = new WF.ContextMenuStrip();
            menu.Items.Add(L.T("Új blokk", "New block"), null, delegate { NewBlock(null); });
            WF.ToolStripMenuItem auto = new WF.ToolStripMenuItem(L.T("Indítás a Windowszal", "Start with Windows"));
            auto.Click += delegate
            {
                SetAutostart(!IsAutostart());
                auto.Checked = IsAutostart();
            };
            menu.Items.Add(auto);

            // Nyelvvalaszto: mindket nyelven olvashato a felirata, hogy barmelyikbol vissza lehessen talalni.
            WF.ToolStripMenuItem lang = new WF.ToolStripMenuItem("Nyelv / Language");
            WF.ToolStripMenuItem hu = new WF.ToolStripMenuItem("Magyar");
            hu.Checked = !L.English;
            hu.Click += delegate { SetLanguage("hu"); };
            WF.ToolStripMenuItem en = new WF.ToolStripMenuItem("English");
            en.Checked = L.English;
            en.Click += delegate { SetLanguage("en"); };
            lang.DropDownItems.Add(hu);
            lang.DropDownItems.Add(en);
            menu.Items.Add(lang);

            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(L.T("Kilépés", "Quit"), null, delegate { Quit(); });
            menu.Opening += delegate { auto.Checked = IsAutostart(); };
            tray.ContextMenuStrip = menu;
        }

        void SetLanguage(string code)
        {
            Store.Data.Language = code;
            L.Apply(code);
            Store.Save();
            if (popup != null) popup.SafeClose();
            // A menut csak a kattintas lezarulta utan csereljuk le (eppen belole hivtak minket).
            Application.Current.Dispatcher.BeginInvoke(new Action(BuildTrayMenu));
        }

        static SD.Icon MakeTrayIcon()
        {
            using (SD.Bitmap bmp = new SD.Bitmap(32, 32))
            {
                using (SD.Graphics g = SD.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
                    g.Clear(SD.Color.Transparent);
                    using (SD.Brush bg = new SD.SolidBrush(SD.Color.FromArgb(255, 47, 111, 235)))
                        FillRounded(g, bg, 1, 1, 30, 30, 8);
                    using (SD.Brush dot = new SD.SolidBrush(SD.Color.White))
                    {
                        FillRounded(g, dot, 7, 7, 8, 8, 2);
                        FillRounded(g, dot, 17, 7, 8, 8, 2);
                        FillRounded(g, dot, 7, 17, 8, 8, 2);
                        FillRounded(g, dot, 17, 17, 8, 8, 2);
                    }
                }
                return SD.Icon.FromHandle(bmp.GetHicon());
            }
        }

        static void FillRounded(SD.Graphics g, SD.Brush brush, float x, float y, float w, float h, float r)
        {
            using (SD.Drawing2D.GraphicsPath p = new SD.Drawing2D.GraphicsPath())
            {
                float d = r * 2;
                p.AddArc(x, y, d, d, 180, 90);
                p.AddArc(x + w - d, y, d, d, 270, 90);
                p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
                p.AddArc(x, y + h - d, d, d, 90, 90);
                p.CloseFigure();
                g.FillPath(brush, p);
            }
        }

        static bool IsAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    string v = k == null ? null : k.GetValue(RunName) as string;
                    return v != null && v.IndexOf(ExePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        static void SetAutostart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunName, "\"" + ExePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
            catch (Exception ex) { Store.Log("Automatikus inditas beallitasa nem sikerult: " + ex.Message); }
        }
    }
}
