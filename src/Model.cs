using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

namespace DeskBlocks
{
    public class ItemData
    {
        public string Name { get; set; }
        // Az elem helye: a blokk sajat mappajaban (az Asztalon beluli mappa).
        public string Path { get; set; }
        // Csak masolatnal kitoltve: az eredeti, ami a helyen maradt (pl. kozos asztali parancsikon).
        public string Source { get; set; }
    }

    public class BlockData
    {
        public string Id { get; set; }
        public string Name { get; set; }
        // A blokk egy valodi mappa kozvetlenul az Asztal mappaban; a neve a blokk neve.
        public string Folder { get; set; }
        // Mibol keszult a mappa mostani ikonja (hogy csak valtozaskor rajzoljuk ujra).
        public string IconSig { get; set; }
        // Regi valtozatok mezoi (mar nem hasznaljuk, csak a betoltes miatt maradtak).
        public double X { get; set; }
        public double Y { get; set; }
        public List<ItemData> Items { get; set; }
        public BlockData() { Items = new List<ItemData>(); }
    }

    public class StoreData
    {
        // A felulet nyelve: "hu", "en", vagy ures = a Windows nyelve szerint.
        public string Language { get; set; }
        public List<BlockData> Blocks { get; set; }
        public StoreData() { Blocks = new List<BlockData>(); }
    }

    static class Store
    {
        // Ez a rejtett fajl jeloli meg a mappat blokkent, es orzi az azonositojat (atnevezes utan is megtalaljuk).
        public const string MarkerName = ".deskblocks";
        // A blokk kepfajljainak nevkezdete.
        public const string IconPrefix = "deskblocks-";
        // A program korabbi nevein letrehozott fajlok: felismerjuk es atnevezzuk/eltakaritjuk oket.
        static readonly string[] LegacyMarkerNames = new string[] { ".asztalfiok", ".ikonblokk" };
        static readonly string[] LegacyIconPrefixes = new string[] { "asztalfiok-", "ikonblokk-" };

        public static string AppDir;
        public static string DataDir;
        public static string DataFile;
        public static string DesktopDir;        // a felhasznalo asztala - itt vannak a blokkok mappai
        public static string PublicDesktopDir;  // a kozos asztal
        public static StoreData Data = new StoreData();

        public static void Init()
        {
            AppDir = AppDomain.CurrentDomain.BaseDirectory;
            DataDir = System.IO.Path.Combine(AppDir, "data");
            DataFile = System.IO.Path.Combine(DataDir, "blocks.json");
            DesktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            PublicDesktopDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
            Directory.CreateDirectory(DataDir);
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(DataFile))
                {
                    string json = File.ReadAllText(DataFile, Encoding.UTF8);
                    StoreData d = new JavaScriptSerializer().Deserialize<StoreData>(json);
                    if (d != null) Data = d;
                }
            }
            catch (Exception ex) { Log("Betoltes hiba: " + ex); }
            if (Data.Blocks == null) Data.Blocks = new List<BlockData>();
            foreach (BlockData b in Data.Blocks)
            {
                if (b.Items == null) b.Items = new List<ItemData>();
                if (string.IsNullOrEmpty(b.Id)) b.Id = Guid.NewGuid().ToString("N");
                if (b.Name == null) b.Name = "";
            }
        }

        public static void Save()
        {
            try
            {
                string json = new JavaScriptSerializer().Serialize(Data);
                string tmp = DataFile + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(DataFile)) File.Replace(tmp, DataFile, DataFile + ".bak");
                else File.Move(tmp, DataFile);
            }
            catch (Exception ex) { Log("Mentes hiba: " + ex); }
        }

        public static void Log(string msg)
        {
            try
            {
                File.AppendAllText(System.IO.Path.Combine(DataDir ?? ".", "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        // --- fajlrendszer-segedek ---

        public static bool Exists(string path)
        {
            return !string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path));
        }

        public static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        // Igaz, ha a "path" kozvetlenul a "dir" mappaban van.
        public static bool IsInDir(string path, string dir)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(dir)) return false;
            try
            {
                string parent = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path.TrimEnd('\\')));
                return SamePath(parent, System.IO.Path.GetFullPath(dir));
            }
            catch { return false; }
        }

        public static bool IsShortcut(string path)
        {
            string ext = (System.IO.Path.GetExtension(path) ?? "").ToLowerInvariant();
            return ext == ".lnk" || ext == ".url" || ext == ".appref-ms";
        }

        // Amit a felhasznalo lat: parancsikonnal kiterjesztes nelkul, fajlnal kiterjesztessel.
        public static string DisplayName(string path)
        {
            string p = path.TrimEnd('\\');
            if (!Directory.Exists(p) && IsShortcut(p)) return System.IO.Path.GetFileNameWithoutExtension(p);
            return System.IO.Path.GetFileName(p);
        }

        public static string Sanitize(string name)
        {
            StringBuilder sb = new StringBuilder();
            char[] bad = System.IO.Path.GetInvalidFileNameChars();
            foreach (char c in name ?? "") sb.Append(Array.IndexOf(bad, c) >= 0 ? '_' : c);
            string s = sb.ToString().Trim().TrimEnd('.');
            return s.Length == 0 ? "Blokk" : s;
        }

        // Szabad nev a mappaban: ha foglalt, "nev (2).kit", "nev (3).kit" ...
        public static string UniquePath(string dir, string fileName, bool isDirectory)
        {
            string target = System.IO.Path.Combine(dir, fileName);
            if (!Exists(target)) return target;
            string stem = isDirectory ? fileName : System.IO.Path.GetFileNameWithoutExtension(fileName);
            string ext = isDirectory ? "" : System.IO.Path.GetExtension(fileName);
            for (int n = 2; ; n++)
            {
                target = System.IO.Path.Combine(dir, stem + " (" + n + ")" + ext);
                if (!Exists(target)) return target;
            }
        }

        public static void MoveAny(string src, string dst)
        {
            bool isDir = Directory.Exists(src);
            if (isDir) Directory.Move(src, dst);
            else File.Move(src, dst);
            // Azonnal szolunk a Windowsnak, hogy az asztal rogton kovesse a valtozast.
            Native.NotifyMoved(src, dst, isDir);
        }

        public static void ClearAttributes(string file)
        {
            if (File.Exists(file)) File.SetAttributes(file, FileAttributes.Normal);
        }

        // --- blokk = mappa az Asztalon ---

        public static void WriteMarker(BlockData b)
        {
            string p = System.IO.Path.Combine(b.Folder, MarkerName);
            ClearAttributes(p);
            File.WriteAllText(p, b.Id, new UTF8Encoding(false));
            File.SetAttributes(p, FileAttributes.Hidden | FileAttributes.System);
        }

        // Regi nevu jelolofajl atnevezese az ujra.
        static void UpgradeMarker(string folder)
        {
            try
            {
                string current = System.IO.Path.Combine(folder, MarkerName);
                foreach (string legacyName in LegacyMarkerNames)
                {
                    string legacy = System.IO.Path.Combine(folder, legacyName);
                    if (!File.Exists(legacy)) continue;
                    File.SetAttributes(legacy, FileAttributes.Normal);
                    if (File.Exists(current)) File.Delete(legacy);
                    else
                    {
                        File.Move(legacy, current);
                        File.SetAttributes(current, FileAttributes.Hidden | FileAttributes.System);
                    }
                }
            }
            catch (Exception ex) { Log("Jelolofajl atnevezese nem sikerult (" + folder + "): " + ex.Message); }
        }

        static string ReadMarker(string folder)
        {
            try
            {
                UpgradeMarker(folder);
                string p = System.IO.Path.Combine(folder, MarkerName);
                return File.Exists(p) ? File.ReadAllText(p).Trim() : null;
            }
            catch { return null; }
        }

        public static bool IsBlockFolder(string path)
        {
            if (!Directory.Exists(path)) return false;
            if (File.Exists(System.IO.Path.Combine(path, MarkerName))) return true;
            foreach (string legacyName in LegacyMarkerNames)
                if (File.Exists(System.IO.Path.Combine(path, legacyName))) return true;
            return false;
        }

        // Uj blokkmappa letrehozasa az Asztalon.
        public static void CreateFolder(BlockData b)
        {
            string p = UniquePath(DesktopDir, Sanitize(b.Name), true);
            Directory.CreateDirectory(p);
            b.Folder = p;
            b.Name = System.IO.Path.GetFileName(p);
            WriteMarker(b);
        }

        // A blokk elemeinek utjait az uj mappahoz igazitja (atnevezes vagy athelyezes utan).
        public static void Rebase(BlockData b, string newFolder)
        {
            string old = (b.Folder ?? "").TrimEnd('\\');
            string prefix = old + "\\";
            foreach (ItemData it in b.Items)
            {
                if (old.Length > 0 && it.Path != null && it.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    Icons.Forget(it.Path);
                    it.Path = System.IO.Path.Combine(newFolder, it.Path.Substring(prefix.Length));
                }
            }
            b.Folder = newFolder;
        }

        // Megvan-e a blokk mappaja. Ha a Fajlkezeloben atneveztek, a jelolofajl alapjan megkeressuk.
        // Hamis, ha a mappat toroltek: akkor a blokk is megszunik.
        public static bool Locate(BlockData b)
        {
            if (!string.IsNullOrEmpty(b.Folder) && Directory.Exists(b.Folder))
            {
                UpgradeMarker(b.Folder);
                return true;
            }
            try
            {
                foreach (string dir in Directory.GetDirectories(DesktopDir))
                {
                    if (ReadMarker(dir) == b.Id)
                    {
                        Rebase(b, dir);
                        b.Name = System.IO.Path.GetFileName(dir);
                        return true;
                    }
                }
            }
            catch (Exception ex) { Log("Blokkmappa keresese nem sikerult: " + ex.Message); }
            return false;
        }

        // A blokk elemeinek osszevetese a mappa tartalmaval. Igaz, ha valami valtozott.
        public static bool Sync(BlockData b)
        {
            bool changed = false;
            try
            {
                string folderName = System.IO.Path.GetFileName(b.Folder.TrimEnd('\\'));
                if (b.Name != folderName) { b.Name = folderName; changed = true; }
                if (!File.Exists(System.IO.Path.Combine(b.Folder, MarkerName))) WriteMarker(b);

                for (int i = b.Items.Count - 1; i >= 0; i--)
                {
                    if (!Exists(b.Items[i].Path)) { b.Items.RemoveAt(i); changed = true; }
                }
                HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (ItemData it in b.Items) known.Add(it.Path.TrimEnd('\\'));
                foreach (string p in Directory.GetFileSystemEntries(b.Folder))
                {
                    if (known.Contains(p)) continue;
                    FileAttributes a = File.GetAttributes(p);
                    if ((a & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;   // jelolo, desktop.ini, ikonfajl
                    ItemData item = new ItemData();
                    item.Path = p;
                    item.Name = DisplayName(p);
                    b.Items.Add(item);
                    changed = true;
                }
            }
            catch (Exception ex) { Log("Mappa-egyeztetes hiba (" + b.Name + "): " + ex.Message); }
            return changed;
        }

        // A blokk sajat segedfajljai (jelolo, desktop.ini, ikon) - ezeket torolhetjuk a blokk megszunesekor.
        public static bool IsHelperFile(string file)
        {
            string n = System.IO.Path.GetFileName(file);
            if (string.Equals(n, MarkerName, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(n, "desktop.ini", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string legacyName in LegacyMarkerNames)
                if (string.Equals(n, legacyName, StringComparison.OrdinalIgnoreCase)) return true;
            if (!n.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) return false;
            if (n.StartsWith(IconPrefix, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string legacyPrefix in LegacyIconPrefixes)
                if (n.StartsWith(legacyPrefix, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Parancsikon letrehozasa egy mashol levo fajlra/mappara.
        public static void CreateShortcut(string target, string lnkPath)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object link = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            Type lt = link.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
            string dir = Directory.Exists(target) ? target : System.IO.Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir))
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { dir });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
    }
}
