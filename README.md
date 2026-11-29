# DeskBlocks

Android-style folders for the Windows desktop. Group your icons into blocks; a block opens as a translucent panel on click, and you launch what you need from there.

![Overview: blocks on the desktop, one block opened, and an icon being dragged back out to the desktop](docs/overview.svg)

**[Download the latest version](https://github.com/fferi16/DeskBlocks/releases/latest)** (64-bit Windows 11, nothing else to install)

## What it does

- **Blocks on the desktop.** A block is a small tile showing miniatures of the icons inside it, like a folder on an Android phone.
- **Opens on click.** A frosted-glass panel appears with the block's icons; one click starts the program or opens the file.
- **Organise by dragging.** Drag an icon onto a block to put it in, drag it out of an open block to put it back on the desktop (where you drop it), or drag it onto another block to move it there.
- **Lives alongside ordinary icons.** What is in a block is not on the desktop; what is not in a block stays a normal Windows icon.
- **Everything stays visible in File Explorer.** A block is a real folder in your Desktop folder, so your files are right there under `Desktop`. Nothing is hidden away.
- **Nothing to install.** One small program, built with the compiler that ships with Windows.

> The interface is available in **English and Hungarian**. It follows the Windows display language, and you can switch it any time from the tray icon → **Nyelv / Language**. Code comments are in Hungarian.

## How it works

- **A block is a folder on the Desktop.** Creating a block creates a folder in your Desktop folder with the block's name. What you put into the block is **moved** into that folder; what you drag out is moved back to the Desktop.
- **Windows draws the picture.** DeskBlocks renders the block's picture and sets it as the folder's own icon. So a block stays in place and looks right even when DeskBlocks is not running – it then opens as an ordinary folder on double-click.
- **DeskBlocks handles the click.** An invisible layer sits over each block's icon: it opens the panel on click and handles dragging and dropped files.
- **It follows the folder.** If you add or remove something in a block's folder in File Explorer, or rename or delete the folder, the block follows.

## Download and run

1. Download `DeskBlocks-x.y.z.zip` from the [latest release](https://github.com/fferi16/DeskBlocks/releases/latest).
2. Unzip it into a folder that will stay where it is, for example `Documents\DeskBlocks`. DeskBlocks keeps its `data` folder next to the program.
3. Start `DeskBlocks.exe`. The program is not code-signed, so Windows SmartScreen may say it protected your PC: choose **More info → Run anyway**. You can compare the download with `SHA256SUMS.txt` from the same release.

It needs 64-bit Windows 11; the .NET Framework it runs on is part of Windows. Built and tried on Windows 11.

### Build it yourself

No SDK is needed: `build.ps1` uses the .NET Framework compiler built into Windows.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This produces `DeskBlocks.exe` in the folder.

### First start

Start `DeskBlocks.exe` with a double-click. A blue icon with four dots appears in the notification area of the taskbar; create your first block from there (right-click → **New block**).

## Usage

| To do this | Do this |
|---|---|
| Create a block | Right-click the tray icon or a block → **New block**. You can name it straight away. |
| Open a block | Click it. Close with Esc, a click elsewhere, or another click on the block. |
| Start a program | Click its icon in the open block. |
| Put an icon in | Drag it from the desktop or from File Explorer onto the block. |
| Take an icon out | Drag it out of the open block onto the desktop, or right-click → **Back to the desktop**. |
| Move to another block | Drag it from the open block onto the other block's icon. |
| Move a block | Grab the block and drag it. |
| Rename | Click the title of the open block, or right-click → **Rename**. The folder is renamed too. |
| Delete a block | Right-click → **Delete block**. Its contents go back to the desktop; nothing is lost. |
| Open the folder | Right-click a block → **Open folder in File Explorer**. |
| Change language | Right-click the tray icon → **Nyelv / Language** → English or Magyar. |
| Start with Windows | Right-click the tray icon → **Start with Windows**. |
| Quit | Right-click the tray icon → **Quit**. |

### What happens to something you drop on a block

- **A file, folder or shortcut on the Desktop** is moved into the block's folder.
- **A shortcut from somewhere else** is copied; the original stays where it is.
- **A file or folder from somewhere else** gets a shortcut in the block; the original does not move.
- **A shortcut on the shared (all-users) desktop** is copied. Removing the original needs administrator rights, so Windows asks for them; if you decline, the original stays on the desktop.

## What it writes to your computer

- **In each block's folder**, three hidden helper files: `.deskblocks` (marks the folder as a block), `desktop.ini`, and a `deskblocks-….ico` picture. The folder gets the read-only flag – that is how Windows marks customised folders; you can still change its contents freely.
- **Next to the program**, a `data` folder: `blocks.json` (the order of icons in the blocks and the chosen language) and, if something goes wrong, `error.log`.
- **In the registry**, only if you turn on *Start with Windows* (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `DeskBlocks`).

It never deletes your files. One exception: if you take out a shortcut *copy* whose original is still on the desktop, the redundant copy goes to the Recycle Bin.

## Uninstall

1. Quit the program (right-click the tray icon → **Quit**) and turn off *Start with Windows* if it was on.
2. The blocks remain on the Desktop as ordinary folders, with their contents.
3. To remove the folders' custom pictures as well: right-click the folder → Properties → Customize → Change Icon → Restore Defaults. The hidden helper files can then be deleted.

## Known limitations

- **Tried on one machine only:** Windows 11 at 125% display scaling. Other scaling settings, multiple monitors and Windows 10 are untested.
- **The layer over a block hides the folder's own menu:** while DeskBlocks is running, right-clicking a block shows the DeskBlocks menu, not the Windows one.
- **A block's picture updates about half a second to a second after a change.** That is how long Windows takes to show a new folder icon.
- **Items inside a block cannot be reordered** by dragging; a new item goes to the end.
- **With "Auto arrange icons" turned on**, Windows does not let a program choose where a dragged-out icon or a moved block lands.
- **Memory:** it uses about 185 MB.

## Notes on Windows folder icons

If you build something similar, these may save you time. All of them were measured, not taken from documentation:

- Set a folder's icon with `SHGetSetFolderCustomSettings`. If you rewrite `desktop.ini` by hand, Explorer intermittently uses the old contents and shows the plain yellow folder; neither `SHChangeNotify` nor a refresh fixes that reliably.
- Every new picture needs a **new file name**. Explorer does not re-read an `.ico` whose contents changed under the same name (not after `SHUpdateImage`, `SHCNE_UPDATEITEM`, or F5).
- A real desktop refresh is `WM_COMMAND 0x7103` sent to the `SHELLDLL_DefView` window. Calling `IShellView::Refresh()` over COM had no effect.
- Desktop icon positions can be read and set through `IFolderView` (`GetItemPosition`, `SelectAndPositionItems`).
- A desktop icon keeps its position when its folder is renamed through the file system.
- A window owned by `Progman` stays visible after "Show desktop" (Win+D).

## Source layout

| File | Contents |
|---|---|
| `src/Core.cs` | The core: start-up, block handling, moving files, tray icon. |
| `src/Model.cs` | Data and file handling: block = folder, marker file, syncing with the folder's contents. |
| `src/IconBaker.cs` | Renders a block's picture and sets it as the folder's icon. |
| `src/TileWindow.cs` | The invisible layer over a block's icon: click, drag, drop. |
| `src/FolderPopup.cs` | The translucent panel that opens, and dragging items out. |
| `src/DesktopIcons.cs` | Reading and setting desktop icon positions. |
| `src/Icons.cs`, `src/Native.cs` | Fetching system icons and the Windows API calls. |
| `src/Lang.cs` | The interface language (English / Hungarian). |
| `build.ps1` | Builds the program and generates the app icon. |

The code stays at C# 5, because that is what the compiler built into Windows supports.

## License

[MIT](LICENSE) – use it, change it, share it; no warranty.

---

Built with the help of Claude Code.
