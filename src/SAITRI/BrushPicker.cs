using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace AtriKeys
{
    // A non-activating palette. Only the focus-checked WM_HOTKEY starts a
    // gesture. No keyboard or mouse hook is needed to follow its release.
    internal sealed class BrushPicker : SaitriWindow
    {
        internal const int Chord = (1 << 16) | (1 << 17) | 0x20;
        private const int PageSize = 6;
        private static bool occupied;
        internal static string Shortcut
        {
            get { return occupied ? "Ctrl + Alt + 空格已占用，请在画笔管理中点选" : "Ctrl + Alt + 空格"; }
        }
        internal static bool SetConflict(bool value)
        {
            if (occupied == value) return false;
            occupied = value;
            return true;
        }

        private readonly SaiShortcutInput input;
        private readonly DispatcherTimer tick = new DispatcherTimer(DispatcherPriority.Input)
            { Interval = TimeSpan.FromMilliseconds(12) };
        private readonly DispatcherTimer dismiss = new DispatcherTimer(DispatcherPriority.Background)
            { Interval = TimeSpan.FromSeconds(2.8) };
        private readonly List<PickerTile> cards = new List<PickerTile>();
        private readonly Grid slots = new Grid();
        private readonly Grid panel = new Grid();
        private readonly TextBlock pageNumber = Label("",12,Muted,FontWeights.Medium);
        private readonly TextBlock status = Label("",12,Muted,FontWeights.Normal);
        private readonly StackPanel paging = new StackPanel { Orientation = Orientation.Horizontal };
        private readonly Border shell;
        private readonly Button previous, next;
        private IntPtr owner;
        private System.Drawing.Point anchor;
        private List<SaiTool> tools;
        private SaiProfile profile;
        private SaiTool pending;
        private PickerTile selection;
        private int page, releasedAt;
        private volatile int generation;
        private bool switching;

        internal BrushPicker(SaiShortcutInput source)
        {
            input = source;
            Title = "SAITRI · 快速选笔";
            WindowStyle = WindowStyle.None;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = ShowActivated = Focusable = false;
            Topmost = AllowsTransparency = UseLayoutRounding = true;
            Background = Brushes.Transparent;
            FontFamily = GuideTypography.Display;
            SourceInitialized += delegate {
                var hwnd = new WindowInteropHelper(this).Handle;
                const int extendedStyle = -20, noActivate = 0x08000000, toolWindow = 0x80;
                SetWindowLong(hwnd,extendedStyle,GetWindowLong(hwnd,extendedStyle) | noActivate | toolWindow);
            };

            shell = new Border { BorderBrush=OutlineBrush, BorderThickness=new Thickness(1),
                Background=QuickSurface(), CornerRadius=new CornerRadius(9), Margin=new Thickness(7) };
            Content = shell;
            panel.Margin = new Thickness(11,0,11,0);
            panel.RowDefinitions.Add(new RowDefinition { Height=new GridLength(40) });
            panel.RowDefinitions.Add(new RowDefinition());
            panel.RowDefinitions.Add(new RowDefinition { Height=new GridLength(36) });

            var heading = new DockPanel { Margin=new Thickness(4,0,3,0) };
            previous = PageArrow(-1);
            next = PageArrow(1);
            pageNumber.VerticalAlignment = VerticalAlignment.Center;
            pageNumber.FontFamily = QuickKeyFont;
            pageNumber.Margin = new Thickness(7,0,7,0);
            paging.Children.Add(previous);
            paging.Children.Add(pageNumber);
            paging.Children.Add(next);
            DockPanel.SetDock(paging,Dock.Right);
            heading.Children.Add(paging);
            heading.Children.Add(GuideIcons.Get("quick-picker",Accent,20));
            var title = Label("快速选笔",16,Ink,FontWeights.Normal);
            title.FontFamily = GuideTypography.Title;
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = new Thickness(7,0,0,0);
            heading.Children.Add(title);
            AddAt(panel,heading,0);
            for (int i=0;i<3;i++) slots.ColumnDefinitions.Add(new ColumnDefinition());
            slots.RowDefinitions.Add(new RowDefinition());
            slots.RowDefinitions.Add(new RowDefinition { Height=new GridLength(16) });
            slots.RowDefinitions.Add(new RowDefinition());
            AddAt(panel,slots,1);
            status.VerticalAlignment = VerticalAlignment.Center;
            status.HorizontalAlignment = HorizontalAlignment.Center;
            status.TextTrimming = TextTrimming.CharacterEllipsis;
            AddAt(panel,new Border { Child=status, BorderBrush=Frame, BorderThickness=new Thickness(0,1,0,0),
                Margin=new Thickness(4,3,4,0) },2);
            PreviewMouseWheel += delegate(object sender,System.Windows.Input.MouseWheelEventArgs e) {
                if (tick.IsEnabled && pending==null) Turn(e.Delta > 0 ? -1 : 1);
                e.Handled = true;
            };
            tick.Tick += Track;
            dismiss.Tick += delegate { Cancel(); };
        }

        private Button PageArrow(int direction)
        {
            var arrow = MakeButton(direction<0?"上一页":"下一页",
                GuideIcons.Get(direction<0?"chevron-left":"chevron-right",Muted,16),
                Transparent,Hover,Transparent,30,27);
            // Turn on pen-down, without taking keyboard focus from the canvas.
            arrow.Focusable = arrow.IsTabStop = false;
            arrow.ClickMode = ClickMode.Press;
            arrow.Click += delegate {
                if (tick.IsEnabled && pending==null) Turn(direction);
            };
            return arrow;
        }

        internal static bool HasDocument(IntPtr window)
        {
            if (window==IntPtr.Zero) return false;
            var title = new StringBuilder(512);
            return GetWindowText(window,title,title.Capacity)>0 &&
                title.ToString().IndexOf(" - ",StringComparison.Ordinal)>0;
        }

        internal static SaiProfile Library()
        {
            string wanted = StudioPreferences.Current.BrushLibrary;
            var current = ProfileSync.Current;
            if(current!=null||ProfileSync.Linked)return current;
            if (!String.IsNullOrEmpty(wanted))
            {
                var match=ProfileSync.Candidates.FirstOrDefault(p =>
                    String.Equals(p.SettingsPath,wanted,StringComparison.OrdinalIgnoreCase));
                if(match!=null)return match;
            }
            return ProfileSync.Candidates.Count==1 ? ProfileSync.Candidates[0] : null;
        }

        private static bool Down(int key) { return GetAsyncKeyState(key)<0; }

        internal void BeginPick()
        {
            if (switching || tick.IsEnabled || !Down(0x20) || !Down(0x11) || !Down(0x12) ||
                Down(0x01) || Down(0x02) || Down(0x1B)) return;
            Cancel();
            owner = input.DrawingWindow;
            if (!HasDocument(owner)) return;
            anchor = Forms.Cursor.Position;
            profile = Library();
            if (profile==null || ProfileSync.Busy)
            {
                Notice(ProfileSync.Busy ? "正在读取画笔库，请稍后再试" : "请在画笔管理中选择当前 SAI2 画笔库");
                return;
            }
            tools = BrushShelf.QuickList(profile);
            if (tools.Count==0) { Notice("这个画笔库中没有普通图层画笔"); return; }
            page = 0;
            shell.Child = panel;
            bool singleRow = tools.Count<=3;
            slots.RowDefinitions[1].Height = new GridLength(singleRow?0:16);
            slots.RowDefinitions[2].Height = singleRow ? new GridLength(0) : new GridLength(1,GridUnitType.Star);
            Populate();
            OpenAt(418,singleRow?189:302);
            tick.Start();
        }

        private void OpenAt(double width, double height)
        {
            Width=width;
            Height=height;
            IntPtr hwnd=new WindowInteropHelper(this).EnsureHandle();
            var area = Forms.Screen.FromPoint(anchor).WorkingArea;
            double scale = NativeHost.MonitorScale(area,hwnd);
            int w=(int)Math.Round(width*scale), h=(int)Math.Round(height*scale);
            int x=Math.Max(area.Left,Math.Min(anchor.X-w/2,area.Right-w));
            int y=Math.Max(area.Top,Math.Min(anchor.Y-h/2,area.Bottom-h));
            NativeHost.MoveIfNeeded(hwnd,x,y,w,h);
            Fade(shell,110,.28);
            Show();
            NativeHost.MoveIfNeeded(hwnd,x,y,w,h);
        }

        private static void Fade(UIElement content, int milliseconds, double start)
        {
            content.BeginAnimation(OpacityProperty, MotionEnabled ?
                new DoubleAnimation(start,1,TimeSpan.FromMilliseconds(milliseconds)) {
                    FillBehavior=FillBehavior.Stop, EasingFunction=new QuadraticEase { EasingMode=EasingMode.EaseOut } } : null);
        }

        private int Pages { get { return (tools.Count+PageSize-1)/PageSize; } }

        private void Turn(int step)
        {
            if (Pages<=1) return;
            page = (page+step+Pages)%Pages;
            Populate();
            PageCue(pageNumber,step);
            Fade(slots,112,.79);
        }

        private void Populate()
        {
            generation++;
            selection = null;
            slots.Children.Clear();
            cards.Clear();
            paging.Visibility=Pages>1?Visibility.Visible:Visibility.Collapsed;
            pageNumber.Text=QuickPageNumber(page+1,Pages);
            var recent = new HashSet<SaiTool>(BrushShelf.Filter(profile,profile.Brushes,true,null));
            foreach (var tool in tools.Skip(page*PageSize).Take(PageSize))
            {
                int index = cards.Count;
                var card = Tile(tool,BrushShelf.IsFavorite(profile,tool),recent.Contains(tool));
                cards.Add(card);
                Grid.SetColumn(card,index%3);
                AddAt(slots,card,index<3?0:2);
            }
            Help();
        }

        private void Help()
        {
            status.Foreground=Muted;
            status.Text="移到画笔上松开" + (Pages>1?"    ·    滚轮翻页":"") + "    ·    Esc 取消";
        }

        private sealed class PickerTile : Border
        {
            internal SaiTool Tool;
            internal TextBlock Caption;
            internal Grid Corners;
        }

        private PickerTile Tile(SaiTool tool, bool favorite, bool recent)
        {
            var row = new DockPanel { Margin=new Thickness(4,4,4,0) };
            var caption = new DockPanel { Height=24, Margin=new Thickness(1,1,1,0) };
            if (favorite || recent)
                caption.Children.Add(new Border { Margin=new Thickness(0,0,5,0),
                    Child=GuideIcons.Get(favorite?"favorite-full":"clock",favorite?Accent:Muted,14) });
            var name = Label(tool.Name,12.5,Ink,FontWeights.Medium);
            name.VerticalAlignment=VerticalAlignment.Center;
            name.TextTrimming=TextTrimming.CharacterEllipsis;
            caption.Children.Add(name);
            DockPanel.SetDock(caption,Dock.Bottom);
            row.Children.Add(caption);
            var image = new Image { Stretch=Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            var paper = new Border { Background=Brushes.White, Child=image, Opacity=0 };
            paper.SizeChanged += delegate { paper.Clip=new RectangleGeometry(new Rect(paper.RenderSize),3,3); };
            row.Children.Add(paper);

            var corners = new Grid { IsHitTestVisible=false, Opacity=0 };
            corners.Children.Add(new Border { Width=11, Height=11, BorderBrush=Accent,
                BorderThickness=new Thickness(2,2,0,0), HorizontalAlignment=HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Top });
            corners.Children.Add(new Border { Width=11, Height=11, BorderBrush=Accent,
                BorderThickness=new Thickness(0,0,2,2), HorizontalAlignment=HorizontalAlignment.Right,
                VerticalAlignment=VerticalAlignment.Bottom });
            var body = new Grid();
            body.Children.Add(row);
            body.Children.Add(corners);
            var card = new PickerTile { Child=body, Tool=tool, Caption=name, Corners=corners,
                Background=Subtle, CornerRadius=new CornerRadius(4), Margin=new Thickness(3),
                Cursor=System.Windows.Input.Cursors.Hand };
            AutomationProperties.SetName(card,(favorite?"收藏 · ":recent?"最近 · ":"")+tool.Name);
            LoadThumbnail(paper,profile,tool,generation);
            return card;
        }

        private async void LoadThumbnail(Border paper,SaiProfile library,SaiTool tool,int version)
        {
            int measured = -1;
            try
            {
                BitmapSource sample = await Task.Run(delegate {
                    if (generation!=version) return null;
                    var source=UserSwatch.Read(library,tool,true);
                    if (source!=null) return source;
                    measured=MeasuredBrush.Match(library,tool);
                    return measured<0 && generation==version ? ParametricStroke.Render(library,tool) : null;
                });
                if (version!=generation) return;
                var image = (Image)paper.Child;
                image.Source=measured>=0 ? BrushStudy.All[measured].Sample : sample;
                if (image.Source==null) return;
                paper.Opacity=1;
                Fade(paper,100,.48);
            }
            catch (Exception ex) { if (!UserSwatch.ImageError(ex)) throw; }
        }

        private void Highlight(PickerTile card)
        {
            if (selection==card) return;
            if (selection!=null)
            {
                Tint(selection,Border.BackgroundProperty,Subtle,110);
                Tint(selection.Caption,TextBlock.ForegroundProperty,Ink,110);
                FadeTo(selection.Corners,0,90);
            }
            selection=card;
            if (card==null) { Help(); return; }
            Tint(card,Border.BackgroundProperty,AccentSoft,95);
            Tint(card.Caption,TextBlock.ForegroundProperty,Accent,95);
            FadeTo(card.Corners,1,85);
            var tool=card.Tool;
            status.Foreground=Accent;
            status.Text=tool.Name+"  ·  "+tool.Group+"    /    松开选用";
        }

        private PickerTile AtPointer()
        {
            var position=Forms.Cursor.Position;
            Point local=PointFromScreen(new Point(position.X,position.Y));
            Point start=PointFromScreen(new Point(anchor.X,anchor.Y));
            if ((local-start).Length<12) return null;
            Point point=TranslatePoint(local,slots);
            foreach (var card in cards)
            {
                // Use the layout slot, independent of the hover animation.
                Rect box=System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(card);
                if (box.Width<=6 || box.Height<=6) continue;
                box.Inflate(-3,-3);
                if (box.Contains(point)) return card;
            }
            return null;
        }

        private async void Track(object sender,EventArgs args)
        {
            if (owner!=input.DrawingWindow || Down(0x1B) || Down(0x02)) { Cancel(); return; }
            if (pending==null)
            {
                Highlight(AtPointer());
                if (Down(0x20) && Down(0x11) && Down(0x12)) return;
                if (selection==null) { Cancel(); return; }
                pending=selection.Tool;
                releasedAt=Environment.TickCount;
            }
            // Freeze the choice at first release. Never send a modified click to SAI.
            if (Down(0x20) || Down(0x11) || Down(0x12) || Down(0x01))
            {
                int elapsed=unchecked(Environment.TickCount-releasedAt);
                if (elapsed>160) status.Text="松开 Ctrl、Alt 和空格以选用    ·    Esc 取消";
                if (elapsed>3000) Cancel();
                return;
            }
            var choice=pending;
            var target=owner;
            var source=profile;
            Cancel();
            if (!HasDocument(target) || source!=Library() || ProfileSync.Busy) return;
            switching=true;
            try
            {
                string failure=await BrushSwitch.UseAsync(source,choice);
                if (!String.IsNullOrEmpty(failure) && input.DrawingWindow==target) Notice(failure);
            }
            finally { switching=false; }
        }

        private void Notice(string message)
        {
            shell.Child=new TextBlock { Text=message,Foreground=Ink,FontSize=13,
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(15,6,15,6),
                VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center };
            OpenAt(352,92);
            dismiss.Start();
        }

        internal void Cancel()
        {
            tick.Stop();
            dismiss.Stop();
            generation++;
            pending=null;
            selection=null;
            if (IsVisible) Hide();
        }

        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr window,StringBuilder title,int length);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window,int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window,int index,int value);
    }
}
