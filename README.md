# Asztalfiók

Android-stílusú „mappák” a Windows asztalára: az ikonokat blokkokba rendezheted, a blokk kattintásra áttetsző panelként nyílik ki, és onnan indítod, amit keresel.

> **In English:** Android-style folders for the Windows desktop. Icons are grouped into blocks; a block is a real folder on your Desktop with a generated "folder of icons" picture, and it opens as a frosted-glass popup on click. The UI and this README are in Hungarian.

![Áttekintő ábra: blokkok az asztalon, egy kinyitott blokk, és egy ikon kihúzása az asztalra](docs/attekintes.svg)

## Mit tud

- **Blokkok az asztalon.** Egy blokk egy kis csempe, rajta a benne lévő ikonok kicsinyített képe – ahogy az Android-telefonok mappái.
- **Kattintásra kinyílik.** Áttetsző „tejüveg” panel jelenik meg a blokk ikonjaival; egy kattintás, és indul a program vagy megnyílik a fájl.
- **Húzással rendezel.** Ikont a blokkra húzva beteszed, a nyitott blokkból kihúzva visszateszed az asztalra (oda, ahová ejted), másik blokkra húzva átteszed.
- **Együtt él a sima ikonokkal.** Ami blokkban van, az nincs az asztalon; ami nincs blokkban, az marad rendes Windows-ikon.
- **A Fájlkezelőben is ott van.** A blokk valódi mappa az Asztal mappádban, tehát az `Asztal` alatt ugyanúgy megtalálod a fájljaidat. Semmi nincs elrejtve.
- **Nem kell telepíteni semmit.** Egyetlen kis program, a Windows beépített fordítójával fordul.

## Hogyan működik

- **A blokk = mappa az Asztalon.** Új blokk létrehozásakor egy mappa készül az Asztal mappádban a blokk nevével. Amit a blokkba teszel, az ebbe a mappába **költözik**; amit kihúzol, az visszaköltözik az Asztalra.
- **A képet a Windows rajzolja.** A program megrajzolja a blokk képét, és a mappa saját ikonjaként állítja be. Ezért a blokk akkor is a helyén van és jól néz ki, ha a program éppen nem fut – ilyenkor dupla kattintásra sima mappaként nyílik.
- **A program a kattintást kezeli.** Minden blokk ikonja fölött egy láthatatlan réteg ül: ez nyitja ki a panelt kattintásra, kezeli a húzást és a ráejtett fájlokat.
- **Követi a mappát.** Ha a Fájlkezelőben teszel be vagy veszel ki valamit egy blokk mappájából, átnevezed vagy törlöd a mappát, a blokk követi.

## Fordítás és indítás

Windows 11-en készült, és ott lett kipróbálva. Fejlesztőkészlet nem kell hozzá: a `build.ps1` a Windowsba épített .NET Framework fordítót használja.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Ez létrehozza az `Asztalfiok.exe` fájlt a mappában. Indítsd el dupla kattintással. A tálca értesítési területén megjelenik egy kék, négypöttyös ikon; az első blokkot onnan hozod létre (jobb klikk → **Új blokk**).

## Használat

| Mit szeretnél | Hogyan |
|---|---|
| Új blokk | Jobb klikk a tálcaikonon vagy egy blokkon → **Új blokk**. Rögtön el is nevezheted. |
| Blokk megnyitása | Kattints rá. Bezárás: Esc, mellékattintás, vagy újabb kattintás a blokkra. |
| Program indítása | A nyitott blokkban kattints az ikonra. |
| Ikon betétele | Húzd az ikont az asztalról vagy a Fájlkezelőből a blokkra. |
| Ikon kivétele | A nyitott blokkból húzd ki az asztalra, vagy jobb klikk → **Vissza az asztalra**. |
| Áttétel másik blokkba | A nyitott blokkból húzd a másik blokk ikonjára. |
| Blokk áthelyezése | Fogd meg a blokkot, és húzd arrébb. |
| Átnevezés | A nyitott blokk címére kattintva, vagy jobb klikk → **Átnevezés**. A mappa is átneveződik. |
| Blokk törlése | Jobb klikk → **Blokk törlése**. A tartalma visszakerül az asztalra, semmi nem vész el. |
| Mappa megnyitása | Jobb klikk a blokkon → **Mappa megnyitása a Fájlkezelőben**. |
| Indítás a Windowszal | Jobb klikk a tálcaikonon → **Indítás a Windowszal**. |
| Kilépés | Jobb klikk a tálcaikonon → **Kilépés**. |

### Mi történik azzal, amit egy blokkra húzol

- **Az Asztalon lévő fájl, mappa vagy parancsikon** átköltözik a blokk mappájába.
- **Máshol lévő parancsikonról** másolat készül, az eredeti a helyén marad.
- **Máshol lévő fájlra vagy mappára** parancsikon készül a blokkban, az eredeti nem mozdul.
- **A közös asztal parancsikonjáról** (amit a telepítők minden felhasználónak kitesznek) másolat készül. Az eredeti levételéhez rendszergazdai jog kell, ezt a Windows megkérdezi; ha nem engeded, az eredeti az asztalon marad.

## Mit ír a gépedre

- **Minden blokk mappájába** három rejtett segédfájlt: `.asztalfiok` (ez jelöli blokknak a mappát), `desktop.ini` és egy `asztalfiok-….ico` képfájl. A mappa „csak olvasható” jelölést kap – a Windows így jelöli a testreszabott mappákat, a tartalmát ettől még szabadon módosíthatod.
- **A program mellé** egy `data` mappát: `blocks.json` (az ikonok sorrendje a blokkokban) és hiba esetén `hiba.log`.
- **A rendszerleíró adatbázisba** csak akkor ír, ha bekapcsolod az **Indítás a Windowszal** lehetőséget (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, `Asztalfiok` néven).

Fájlt soha nem töröl. Egyetlen kivétel: ha egy blokkból olyan parancsikon-másolatot veszel ki, amelynek az eredetije ma is az asztalon van, a fölösleges másolat a Lomtárba kerül.

## Eltávolítás

1. Lépj ki a programból (jobb klikk a tálcaikonon → **Kilépés**), és kapcsold ki az **Indítás a Windowszal** lehetőséget, ha be volt kapcsolva.
2. A blokkok sima mappaként megmaradnak az Asztalon, a tartalmukkal együtt.
3. Ha a mappák saját képét is le szeretnéd venni: jobb klikk a mappán → Tulajdonságok → Testreszabás → Ikoncsere → Alapértelmezett visszaállítása. A rejtett segédfájlok ezután törölhetők.

## Ismert korlátok

- **Egy gépen lett kipróbálva:** Windows 11, 125%-os nagyítás. Más nagyításon, több monitoron és Windows 10-en nincs tesztelve.
- **A blokk fölötti réteg eltakarja a mappa saját menüjét:** amíg a program fut, a blokkon a jobb klikk az Asztalfiók menüjét hozza fel, nem a Windowsét.
- **A blokk képe kb. fél–egy másodperccel a változás után frissül.** Ennyi idő kell a Windowsnak az új mappaikon megjelenítéséhez.
- **A blokkon belüli sorrend nem rendezhető át** húzással; az új elem a végére kerül.
- **„Ikonok automatikus elrendezése” mellett** a Windows nem engedi megadni, hová kerüljön a kihúzott ikon vagy az áthelyezett blokk.
- **Memória:** kb. 185 MB-ot használ.

## Tanulságok a Windows mappaikonjairól

Ha hasonlót építenél, ezekkel időt spórolsz – mind kimérve, nem a dokumentációból:

- A mappa ikonját a `SHGetSetFolderCustomSettings` függvénnyel érdemes beállítani. Ha a `desktop.ini`-t kézzel írod át, az Intéző időnként a régi tartalmat használja, és sima sárga mappát mutat; ezen sem az `SHChangeNotify`, sem a frissítés nem segít megbízhatóan.
- Minden új képnek **új fájlnév** kell. Azonos nevű `.ico` megváltozott tartalmát az Intéző nem olvassa újra (`SHUpdateImage`, `SHCNE_UPDATEITEM` és F5 után sem).
- Az asztal valódi frissítése a `SHELLDLL_DefView` ablaknak küldött `WM_COMMAND 0x7103`. Az `IShellView::Refresh()` hívása COM-on át nem volt hatással.
- Az ikonok helye az asztalon az `IFolderView` felületen olvasható és állítható (`GetItemPosition`, `SelectAndPositionItems`).
- A fájlrendszerből végzett mappa-átnevezés után az asztali ikon a helyén marad.
- Ha egy ablak tulajdonosa a `Progman`, akkor az „asztal megmutatása” (Win+D) után is látszik.

## A forráskód felépítése

| Fájl | Mi van benne |
|---|---|
| `src/Core.cs` | A program magja: indulás, blokkok kezelése, költöztetés, tálcaikon. |
| `src/Model.cs` | Adatok és fájlkezelés: blokk = mappa, jelölőfájl, egyeztetés a mappa tartalmával. |
| `src/IconBaker.cs` | A blokk képének megrajzolása és beállítása a mappa ikonjaként. |
| `src/TileWindow.cs` | A blokk ikonja fölötti láthatatlan réteg: kattintás, húzás, ráejtés. |
| `src/FolderPopup.cs` | A kinyíló áttetsző panel és a kihúzás. |
| `src/DesktopIcons.cs` | Az asztali ikonok helyének olvasása és állítása. |
| `src/Icons.cs`, `src/Native.cs` | Rendszerikonok lekérése és a Windows-hívások. |
| `build.ps1` | Fordítás és az alkalmazásikon előállítása. |

A kód C# 5-ös szinten marad, mert a Windowsba épített fordító ennyit tud.

## Licenc

Ehhez a tárolóhoz még nincs licenc megadva. A kód megtekinthető, de felhasználási jog külön engedély nélkül nem jár hozzá.

---

A program Claude Code segítségével készült.
