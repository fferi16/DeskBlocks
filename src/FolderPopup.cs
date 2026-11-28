using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace DeskBlocks
{
    // A huzott ikon "szelleme": az egeret koveti, kattintani nem lehet ra.
    class GhostWindow : Window
    {
        public GhostWindow(ImageSource icon)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = 52;
            Height = 52;
            IsHitTestVisible = false;
            Image img = new Image();
            img.Source = icon;
            img.Width = 48;
            img.Height = 48;
            img.Opacity = 0.85;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            Content = img;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
            ex |= Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
        }
    }

    // A kinyilo "mappa": a blokk ikonjai nagy meretben. Kattintas = megnyitas, huzas = kivetel a blokkbol.
    class FolderPopup : Window
    {
        const double ItemW = 100;
        const double ItemH = 104;
        const double Outer = 0;       // nincs kulso keret: az elmosas az ablak teljes teglalapjat kitolti
        const int MaxRows = 4;

        readonly Core core;
        readonly BlockData block;
        readonly TileWindow tileWin;
        readonly TextBox title;
        readonly Border panel;
        bool closing;

        // huzas allapota
        ItemData dragItem;
        Border dragBorder;
        double dragRestoreOpacity = 1;
        GhostWindow ghost;

        public TileWindow TileWin { get { return tileWin; } }

        // A nyitott mappa hattere: attetszo, de nem teljesen (az elso szam az atlatszatlansag: 0x00 = uveg, 0xFF = tomor).
        static readonly Brush PanelBg = TileWindow.Frozen(Color.FromArgb(0x8C, 0x16, 0x17, 0x1A));
        const double Corner = 8;      // a Windows 11 ablaksarkaival egyezo lekerekites
        static readonly DropShadowEffect TextShadow = MakeTextShadow();

        // Vekony, lekerekitett gorgetosav nyilak nelkul: halvany csik, ami az eger alatt kivilagosodik.
        const double ScrollBarSpace = 10;   // 6 a csik + 4 terkoz
        const string SlimScrollBarXaml = @"
<Style xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
       xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml""
       TargetType=""{x:Type ScrollBar}"">
  <Setter Property=""Width"" Value=""6""/>
  <Setter Property=""MinWidth"" Value=""6""/>
  <Setter Property=""Margin"" Value=""4,4,0,4""/>
  <Setter Property=""Background"" Value=""Transparent""/>
  <Setter Property=""Template"">
    <Setter.Value>
      <ControlTemplate TargetType=""{x:Type ScrollBar}"">
        <Grid Background=""Transparent"">
          <Border CornerRadius=""3"" Background=""#18FFFFFF""/>
          <Track x:Name=""PART_Track"" IsDirectionReversed=""True"">
            <Track.DecreaseRepeatButton>
              <RepeatButton Command=""ScrollBar.PageUpCommand"" Opacity=""0"" Focusable=""False"" IsTabStop=""False""/>
            </Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton>
              <RepeatButton Command=""ScrollBar.PageDownCommand"" Opacity=""0"" Focusable=""False"" IsTabStop=""False""/>
            </Track.IncreaseRepeatButton>
            <Track.Thumb>
              <Thumb>
                <Thumb.Template>
                  <ControlTemplate TargetType=""{x:Type Thumb}"">
                    <Border x:Name=""bar"" CornerRadius=""3"" Background=""#80FFFFFF""/>
                    <ControlTemplate.Triggers>
                      <Trigger Property=""IsMouseOver"" Value=""True"">
                        <Setter TargetName=""bar"" Property=""Background"" Value=""#C0FFFFFF""/>
                      </Trigger>
                      <Trigger Property=""IsDragging"" Value=""True"">
                        <Setter TargetName=""bar"" Property=""Background"" Value=""#E6FFFFFF""/>
                      </Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";
        static Style slimScrollBar;

        static Style SlimScrollBar()
        {
            if (slimScrollBar == null)
            {
                try { slimScrollBar = (Style)System.Windows.Markup.XamlReader.Parse(SlimScrollBarXaml); }
                catch (Exception ex) { Store.Log("Gorgetosav stilus hiba: " + ex.Message); }
            }
            return slimScrollBar;
        }

        static DropShadowEffect MakeTextShadow()
        {
            // Az attetszo hatter miatt a feliratok arnyekot kapnak, hogy vilagos hatterkep folott is olvashatok legyenek.
            DropShadowEffect fx = new DropShadowEffect();
            fx.BlurRadius = 4;
            fx.ShadowDepth = 1;
            fx.Color = Colors.Black;
            fx.Opacity = 0.9;
            fx.Freeze();
            return fx;
        }

        static readonly Brush PanelBorder = TileWindow.Frozen(Color.FromArgb(0x40, 255, 255, 255));
        static readonly Brush ItemHover = TileWindow.Frozen(Color.FromArgb(0x30, 255, 255, 255));
        static readonly Brush TextDim = TileWindow.Frozen(Color.FromArgb(0xB0, 255, 255, 255));

        public FolderPopup(Core core, TileWindow tileWin, bool renameNow)
        {
            this.core = core;
            this.tileWin = tileWin;
            block = tileWin.Block;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            Title = "DeskBlocks folder - " + block.Name;

            int n = block.Items.Count;
            int cols = n <= 4 ? 2 : (n <= 9 ? 3 : 4);
            int rows = Math.Max(1, (int)Math.Ceiling(n / (double)cols));
            int shownRows = Math.Min(rows, MaxRows);
            bool scroll = rows > MaxRows;

            title = new TextBox();
            title.Text = block.Name;
            title.FontSize = 17;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Brushes.White;
            title.CaretBrush = Brushes.White;
            title.Background = Brushes.Transparent;
            title.BorderThickness = new Thickness(0);
            title.TextAlignment = TextAlignment.Center;
            title.Margin = new Thickness(16, 14, 16, 8);
            title.MaxLength = 40;
            title.Effect = TextShadow;
            title.ToolTip = L.T("Kattints ide az átnevezéshez", "Click here to rename");
            title.LostKeyboardFocus += delegate { CommitTitle(); };
            title.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { CommitTitle(); Keyboard.Focus(panel); e.Handled = true; }
            };

            WrapPanel items = new WrapPanel();
            items.Width = cols * ItemW;
            items.HorizontalAlignment = HorizontalAlignment.Center;
            if (n == 0)
            {
                TextBlock hint = new TextBlock();
                hint.Text = L.T("Üres blokk. Húzz ikonokat az asztalról a blokkra.", "Empty block. Drag icons from the desktop onto it.");
                hint.Foreground = TextDim;
                hint.FontSize = 13;
                hint.TextWrapping = TextWrapping.Wrap;
                hint.TextAlignment = TextAlignment.Center;
                hint.Width = cols * ItemW - 16;
                hint.Margin = new Thickness(8, 26, 8, 0);
                hint.Effect = TextShadow;
                items.Children.Add(hint);
            }
            else
            {
                foreach (ItemData it in block.Items) items.Children.Add(MakeItem(it));
            }

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = scroll ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            sv.Height = shownRows * ItemH;
            sv.Margin = new Thickness(12, 0, scroll ? 6 : 12, 14);
            sv.Content = items;
            Style slim = SlimScrollBar();
            if (slim != null) sv.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), slim);

            DockPanel dock = new DockPanel();
            DockPanel.SetDock(title, Dock.Top);
            dock.Children.Add(title);
            dock.Children.Add(sv);

            panel = new Border();
            panel.CornerRadius = new CornerRadius(Corner);
            panel.Background = PanelBg;
            panel.BorderBrush = PanelBorder;
            panel.BorderThickness = new Thickness(1);
            panel.Margin = new Thickness(Outer);
            panel.Focusable = true;
            panel.FocusVisualStyle = null;
            panel.Child = dock;
            panel.Opacity = 0;
            Content = panel;

            double w = cols * ItemW + (scroll ? 18 + ScrollBarSpace : 24) + 2 + Outer * 2;
            double h = 52 + shownRows * ItemH + 14 + 2 + Outer * 2;
            Width = w;
            Height = h;

            // A csempe kozepere nyilik, a kepernyo munkateruleten belul tartva.
            double cx = tileWin.Left + tileWin.Width / 2;
            double cy = tileWin.Top + tileWin.Height / 2;
            WF.Screen scr = WF.Screen.FromPoint(new SD.Point((int)(cx * Core.Scale), (int)(cy * Core.Scale)));
            double waL = scr.WorkingArea.Left / Core.Scale, waT = scr.WorkingArea.Top / Core.Scale;
            double waR = scr.WorkingArea.Right / Core.Scale, waB = scr.WorkingArea.Bottom / Core.Scale;
            double left = cx - w / 2, top = cy - h / 2;
            if (left + w > waR) left = waR - w;
            if (top + h > waB) top = waB - h;
            if (left < waL) left = waL;
            if (top < waT) top = waT;
            Left = left;
            Top = top;

            Loaded += delegate
            {
                DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130));
                panel.BeginAnimation(UIElement.OpacityProperty, fade);
                if (renameNow) { title.Focus(); title.SelectAll(); }
                else Keyboard.Focus(panel);
            };
            Deactivated += delegate { if (dragItem == null) SafeClose(); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    if (dragItem != null) { EndDrag(false); e.Handled = true; return; }
                    title.Text = block.Name;
                    SafeClose();
                    e.Handled = true;
                }
            };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            // Tejuveg: lekerekitjuk az ablak sarkait, es elmossuk, ami mogotte van.
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            Native.RoundCorners(hwnd);
            if (!Native.EnableBlurBehind(hwnd)) Store.Log("Az elmosas (tejuveg) nem kapcsolhato be ezen a gepen.");
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (dragItem != null) EndDrag(false);
            if (!closing) CommitTitle();
            closing = true;
            base.OnClosing(e);
        }

        public void SafeClose()
        {
            if (closing) return;
            if (dragItem != null) EndDrag(false);
            CommitTitle();
            closing = true;
            try { Close(); } catch { }
        }

        void CommitTitle()
        {
            string t = (title.Text ?? "").Trim();
            if (t.Length == 0) { title.Text = block.Name; return; }
            if (t != block.Name) core.RenameBlock(tileWin, t);
        }

        // Hosszu, szokoz nelkuli fajlnevekben lathatatlan toresi helyet ad az _ - . jelek kore,
        // hogy ne a szo kozepen torjon a felirat.
        static string Breakable(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            return name.Replace("_", "_​").Replace("-", "-​").Replace(".", "​.");
        }

        Border MakeItem(ItemData it)
        {
            Image img = new Image();
            img.Width = 48;
            img.Height = 48;
            img.Margin = new Thickness(0, 10, 0, 0);
            img.HorizontalAlignment = HorizontalAlignment.Center;
            img.Source = Icons.Get(it.Path);
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

            TextBlock tb = new TextBlock();
            tb.Text = Breakable(it.Name);
            tb.Foreground = Brushes.White;
            tb.FontSize = 12;
            tb.TextAlignment = TextAlignment.Center;
            tb.TextWrapping = TextWrapping.Wrap;
            tb.TextTrimming = TextTrimming.CharacterEllipsis;
            tb.MaxHeight = 33;
            tb.Margin = new Thickness(4, 6, 4, 0);
            tb.Effect = TextShadow;

            StackPanel sp = new StackPanel();
            sp.Children.Add(img);
            sp.Children.Add(tb);

            Border b = new Border();
            b.Width = ItemW;
            b.Height = ItemH;
            b.CornerRadius = new CornerRadius(10);
            b.Background = Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            b.Child = sp;
            b.ToolTip = it.Path;
            if (!Store.Exists(it.Path)) b.Opacity = 0.45;

            b.MouseEnter += delegate { b.Background = ItemHover; };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };

            // Kattintas = megnyitas; lenyomva tartva elhuzni = kivetel a blokkbol.
            bool down = false;
            Point downPos = new Point();
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                down = true;
                downPos = e.GetPosition(this);
                e.Handled = true;
            };
            b.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (dragItem != null) { UpdateDrag(); return; }
                if (!down) return;
                if (e.LeftButton != MouseButtonState.Pressed) { down = false; return; }
                Point p = e.GetPosition(this);
                if (Math.Abs(p.X - downPos.X) > 6 || Math.Abs(p.Y - downPos.Y) > 6)
                    BeginDrag(it, b, img.Source);
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                bool wasDown = down;
                down = false;
                if (dragItem != null) EndDrag(true);
                else if (wasDown) Launch(it);
            };
            b.LostMouseCapture += delegate
            {
                down = false;
                if (dragItem != null) EndDrag(false);
            };

            ContextMenu menu = new ContextMenu();
            MenuItem open = new MenuItem();
            open.Header = L.T("Megnyitás", "Open");
            open.Click += delegate { Launch(it); };
            MenuItem where = new MenuItem();
            where.Header = L.T("Fájl helyének megnyitása", "Open file location");
            where.Click += delegate { ShowInExplorer(it); };
            MenuItem back = new MenuItem();
            back.Header = L.T("Vissza az asztalra", "Back to the desktop");
            back.Click += delegate
            {
                SafeClose();
                core.MoveToDesktop(tileWin, it, false, 0, 0);
            };
            menu.Items.Add(open);
            menu.Items.Add(where);
            menu.Items.Add(new Separator());
            menu.Items.Add(back);
            b.ContextMenu = menu;
            return b;
        }

        // --- kihuzas a blokkbol ---

        void BeginDrag(ItemData it, Border b, ImageSource icon)
        {
            dragItem = it;
            dragBorder = b;
            dragRestoreOpacity = b.Opacity;
            core.DragActive = true;
            b.Opacity = 0.3;
            b.CaptureMouse();
            ghost = new GhostWindow(icon);
            ghost.Show();
            UpdateDrag();
        }

        bool InsidePopup(POINT c)
        {
            double l = Left * Core.Scale, t = Top * Core.Scale;
            return c.X >= l && c.X < l + Width * Core.Scale && c.Y >= t && c.Y < t + Height * Core.Scale;
        }

        void UpdateDrag()
        {
            POINT c;
            if (!Native.GetCursorPos(out c)) return;
            if (ghost != null)
            {
                ghost.Left = c.X / Core.Scale - 26;
                ghost.Top = c.Y / Core.Scale - 26;
            }
            TileWindow over = InsidePopup(c) ? null : core.TileAtPixel(c.X, c.Y);
            core.SetDropHighlight(over == tileWin ? null : over);
        }

        // commit = az eger elengedese; egyebkent megszakitas (Esc, elveszett eger).
        void EndDrag(bool commit)
        {
            if (dragItem == null) return;
            ItemData it = dragItem;
            Border b = dragBorder;
            dragItem = null;      // elobb nullazzuk: az eger elengedese ujra ide hivna
            dragBorder = null;
            if (b != null)
            {
                try { b.ReleaseMouseCapture(); } catch { }
                b.Opacity = dragRestoreOpacity;
            }
            if (ghost != null)
            {
                try { ghost.Close(); } catch { }
                ghost = null;
            }
            core.SetDropHighlight(null);
            core.DragActive = false;
            if (!commit) return;

            POINT c;
            if (!Native.GetCursorPos(out c)) return;
            if (InsidePopup(c)) return;                       // a mappan belul engedte el: marad
            TileWindow target = core.TileAtPixel(c.X, c.Y);
            if (target == tileWin) return;                    // a sajat csempejere: marad
            SafeClose();
            if (target != null) core.MoveToBlock(tileWin, it, target);   // masik blokkra ejtve: atkoltozik oda
            else core.MoveToDesktop(tileWin, it, true, c.X, c.Y);        // barhova mashova: vissza az asztalra, az ejtes helyere
        }

        void Launch(ItemData it)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(it.Path);
                psi.UseShellExecute = true;
                if (!Store.IsShortcut(it.Path) && File.Exists(it.Path))
                    psi.WorkingDirectory = System.IO.Path.GetDirectoryName(it.Path);
                Process.Start(psi);
                SafeClose();
            }
            catch (Exception ex)
            {
                Store.Log("Inditas hiba (" + it.Path + "): " + ex.Message);
                MessageBox.Show(L.T("Nem sikerült megnyitni:", "Could not open:") + "\n" + it.Path + "\n\n" + ex.Message, "DeskBlocks", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        void ShowInExplorer(ItemData it)
        {
            try
            {
                Process.Start("explorer.exe", "/select,\"" + it.Path + "\"");
                SafeClose();
            }
            catch (Exception ex) { Store.Log("Fajl helye hiba: " + ex.Message); }
        }
    }
}
