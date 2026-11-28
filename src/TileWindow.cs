using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DeskBlocks
{
    // A blokk az asztalon egy valodi mappa, a kepet a Windows rajzolja ki (a mappa sajat ikonja).
    // Ez az ablak lathatatlan reteg az ikon cellaja folott: o kezeli a kattintast (kinyilo mappa),
    // a huzast (athelyezes) es a rahuzott fajlokat. Csak ramutataskor es rahuzaskor rajzol halvany kiemelest.
    class TileWindow : Window
    {
        public readonly BlockData Block;
        public IntPtr Hwnd = IntPtr.Zero;
        public bool ClosingByApp;
        public bool Placed;

        readonly Core core;
        readonly Border highlight;
        bool pressed, dragging, hover, dropHover;
        POINT pressPx;
        GhostWindow ghost;

        static readonly Brush HoverBg = Frozen(Color.FromArgb(0x26, 255, 255, 255));
        static readonly Brush HoverLine = Frozen(Color.FromArgb(0x40, 255, 255, 255));
        static readonly Brush DropBg = Frozen(Color.FromArgb(0x66, 76, 194, 255));
        static readonly Brush DropLine = Frozen(Color.FromArgb(0xCC, 76, 194, 255));
        static readonly Brush BrushHit = Frozen(Color.FromArgb(0x01, 0, 0, 0));

        public static Brush Frozen(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public TileWindow(Core core, BlockData block)
        {
            this.core = core;
            Block = block;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = core.CellW;
            Height = core.CellH;
            Left = -10000;      // amig nem tudjuk, hol az ikon, a kepernyon kivul var
            Top = -10000;
            AllowDrop = true;
            Title = "DeskBlocks - " + block.Name;
            UseLayoutRounding = true;

            highlight = new Border();
            highlight.Margin = new Thickness(2);
            highlight.CornerRadius = new CornerRadius(4);
            highlight.BorderThickness = new Thickness(1);
            highlight.Background = Brushes.Transparent;
            highlight.BorderBrush = Brushes.Transparent;

            Grid root = new Grid();
            root.Background = BrushHit;   // szinte lathatatlan, de igy az egesz cella kattinthato
            root.Children.Add(highlight);
            Content = root;

            // Az asztal ablaka a tulajdonos: igy a reteg az asztal szintjen marad.
            if (core.DesktopHost != IntPtr.Zero)
                new WindowInteropHelper(this).Owner = core.DesktopHost;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Hwnd = new WindowInteropHelper(this).Handle;
            long ex = Native.GetWindowLongPtr(Hwnd, Native.GWL_EXSTYLE).ToInt64();
            ex |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            Native.SetWindowLongPtr(Hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
            HwndSource src = HwndSource.FromHwnd(Hwnd);
            if (src != null) src.AddHook(WndProc);
            SendToBottom();
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(Native.MA_NOACTIVATE);
            }
            return IntPtr.Zero;
        }

        public void SendToBottom()
        {
            if (Hwnd != IntPtr.Zero)
                Native.SetWindowPos(Hwnd, Native.HWND_BOTTOM, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        // A reteg az ikon cellajara all (keppontban megadott bal felso sarok).
        public void PlaceAtPixel(int px, int py)
        {
            double l = px / Core.Scale, t = py / Core.Scale;
            if (Math.Abs(Left - l) > 0.4) Left = l;
            if (Math.Abs(Top - t) > 0.4) Top = t;
            Placed = true;
        }

        // Az ikon (meg) nincs az asztalon: a reteg felreall.
        public void Unplace()
        {
            if (!Placed) return;
            Left = -10000;
            Top = -10000;
            Placed = false;
        }

        // A blokk tartalma vagy neve valtozott: cim frissitese, es szukseg eseten uj ikon.
        public void Refresh()
        {
            Title = "DeskBlocks - " + Block.Name;
            core.EnsureIcon(Block);
        }

        void UpdateLook()
        {
            if (dropHover) { highlight.Background = DropBg; highlight.BorderBrush = DropLine; }
            else if (hover) { highlight.Background = HoverBg; highlight.BorderBrush = HoverLine; }
            else { highlight.Background = Brushes.Transparent; highlight.BorderBrush = Brushes.Transparent; }
        }

        // Kiemeles, amikor egy masik blokkbol kihuzott elem eppen e blokk folott van.
        public void SetDropHighlight(bool on)
        {
            if (dropHover == on) return;
            dropHover = on;
            UpdateLook();
        }

        // --- eger: kattintas = megnyitas, huzas = a blokk athelyezese az asztalon ---

        protected override void OnMouseEnter(MouseEventArgs e) { hover = true; UpdateLook(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(MouseEventArgs e) { hover = false; UpdateLook(); base.OnMouseLeave(e); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            pressed = true;
            dragging = false;
            Native.GetCursorPos(out pressPx);
            CaptureMouse();
            e.Handled = true;
        }

        void CloseGhost()
        {
            if (ghost == null) return;
            try { ghost.Close(); } catch { }
            ghost = null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!pressed) return;
            POINT c;
            if (!Native.GetCursorPos(out c)) return;
            if (!dragging && (Math.Abs(c.X - pressPx.X) > 6 || Math.Abs(c.Y - pressPx.Y) > 6))
            {
                dragging = true;
                ghost = new GhostWindow(IconBaker.Render(Block, 64));
                ghost.Show();
            }
            if (dragging && ghost != null)
            {
                ghost.Left = c.X / Core.Scale - 26;
                ghost.Top = c.Y / Core.Scale - 26;
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!pressed) return;
            // Elobb jegyezzuk meg, mi tortent: a ReleaseMouseCapture azonnal meghivja az OnLostMouseCapture-t.
            bool wasDragging = dragging;
            pressed = false;
            dragging = false;
            ReleaseMouseCapture();
            CloseGhost();
            e.Handled = true;
            if (wasDragging)
            {
                POINT c;
                if (Native.GetCursorPos(out c)) core.MoveBlockIcon(this, c.X, c.Y);
            }
            else
            {
                core.OpenPopup(this, false);
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if (pressed)
            {
                pressed = false;
                dragging = false;
                CloseGhost();
            }
            base.OnLostMouseCapture(e);
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            e.Handled = true;
            ContextMenu menu = new ContextMenu();
            menu.Items.Add(MakeItem(L.T("Megnyitás", "Open"), delegate { core.OpenPopup(this, false); }));
            menu.Items.Add(MakeItem(L.T("Átnevezés", "Rename"), delegate { core.OpenPopup(this, true); }));
            menu.Items.Add(MakeItem(L.T("Mappa megnyitása a Fájlkezelőben", "Open folder in File Explorer"), delegate { core.OpenFolder(this); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MakeItem(L.T("Új blokk", "New block"), delegate { core.NewBlock(this); }));
            menu.Items.Add(MakeItem(L.T("Blokk törlése", "Delete block"), delegate { core.DeleteBlock(this); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MakeItem(L.T("Kilépés a DeskBlocksból", "Quit DeskBlocks"), delegate { core.Quit(); }));
            menu.PlacementTarget = highlight;
            menu.Closed += delegate { SendToBottom(); };
            Native.SetForegroundWindow(Hwnd);
            menu.IsOpen = true;
        }

        static MenuItem MakeItem(string text, RoutedEventHandler onClick)
        {
            MenuItem mi = new MenuItem();
            mi.Header = text;
            mi.Click += onClick;
            return mi;
        }

        // --- fajlok rahuzasa az asztalrol vagy a Fajlkezelobol ---

        static bool HasFiles(DragEventArgs e)
        {
            return e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop);
        }

        void SetDragEffect(DragEventArgs e)
        {
            if (HasFiles(e))
            {
                // Soha nem Move-ot jelzunk vissza: az athelyezest mi magunk vegezzuk el, a forras ne toroljon semmit.
                e.Effects = (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy;
                dropHover = true;
            }
            else
            {
                e.Effects = DragDropEffects.None;
                dropHover = false;
            }
            UpdateLook();
            e.Handled = true;
        }

        protected override void OnDragEnter(DragEventArgs e) { SetDragEffect(e); }
        protected override void OnDragOver(DragEventArgs e) { SetDragEffect(e); }

        protected override void OnDragLeave(DragEventArgs e)
        {
            dropHover = false;
            UpdateLook();
            e.Handled = true;
        }

        protected override void OnDrop(DragEventArgs e)
        {
            dropHover = false;
            UpdateLook();
            e.Handled = true;
            if (!HasFiles(e)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            e.Effects = (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy;
            if (files != null && files.Length > 0) core.AddItems(Block, files);
            Refresh();
        }
    }
}
