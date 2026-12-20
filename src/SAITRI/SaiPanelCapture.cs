using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Drawing = System.Drawing;

namespace AtriKeys
{
    internal static class SaiPanelCapture
    {
        // The remembered rectangle is in client pixels. A resized window or a
        // different SAI2 instance requires a fresh selection.
        private static IntPtr lastWindow;
        private static Drawing.Size lastSize;
        private static Drawing.Rectangle lastRegion;
        private static readonly object printLock = new object();
        private static Task<BitmapSource> pendingPrint;
        private static IntPtr pendingPanel;

        internal static BitmapSource Capture(Window owner) { return Capture(owner, null); }

        internal static BitmapSource Capture(Window owner, string brushName)
        {
            IntPtr target = FindWindow();
            if (target == IntPtr.Zero)
            {
                MessageBox.Show(owner, "请打开 SAI2 并选中要预览的画笔。如同时打开了多份 SAI2，请保留要取样的那一份。", "SAI2 原生预览");
                return null;
            }
            string name = String.IsNullOrWhiteSpace(brushName) ? "这支画笔" : "「" + brushName + "」";
            var native = ReadNativePreview(target);
            while (native != null)
            {
                bool chooseAgain;
                if (Confirm(owner, name, native, true, out chooseAgain)) return native;
                if (!chooseAgain) return null;
                if (IsIconic(target)) ShowWindow(target, 9);
                SetForegroundWindow(target);
                if (!Prepare(name)) return null;
                native = ReadNativePreview(target);
            }
            if (IsIconic(target)) ShowWindow(target, 9);
            SetForegroundWindow(target);
            if (!Prepare(name)) return null;
            bool allowPrevious = target == lastWindow;
            while (true)
            {
                Drawing.Rectangle bounds;
                if (!Activate(target) || !ClientBounds(target, out bounds))
                {
                    MessageBox.Show(owner, "请将 SAI2 主窗口切到前台后重新取样。", "SAI2 原生预览");
                    return null;
                }
                Drawing.Rectangle selected;
                if (allowPrevious && bounds.Size == lastSize)
                {
                    selected = lastRegion;
                    selected.Offset(bounds.Location);
                }
                else
                {
                    var picker = new RegionPicker(bounds);
                    if (picker.ShowDialog() != true) return null;
                    selected = picker.Selected;
                }
                allowPrevious = false;
                if ((long)selected.Width * selected.Height > 36000000 ||
                    Math.Max(selected.Width, selected.Height) > 16384)
                {
                    if (MessageBox.Show(owner, "选区过大，请重新框选画笔预览区域。", "SAI2 原生预览",
                        MessageBoxButton.OKCancel) == MessageBoxResult.OK) continue;
                    return null;
                }
                BitmapSource sample = null;
                Drawing.Rectangle current;
                if (Activate(target) && ClientBounds(target, out current) && current == bounds &&
                    bounds.Contains(selected) && IsUncovered(target, selected))
                {
                    try { sample = CopyRegion(selected); }
                    catch (Win32Exception) { }
                    catch (ExternalException) { }
                    if (!IsUncovered(target, selected)) sample = null;
                }
                if (sample == null)
                {
                    if (MessageBox.Show(owner, "取样区域已移动、被遮挡或超出屏幕。重新框选？", "SAI2 原生预览",
                        MessageBoxButton.OKCancel) == MessageBoxResult.OK) continue;
                    return null;
                }
                bool retry;
                bool accepted = Confirm(owner, name, sample, false, out retry);
                if (retry) continue;
                if (!accepted) return null;
                lastWindow = target;
                lastSize = bounds.Size;
                selected.Offset(-bounds.X, -bounds.Y);
                lastRegion = selected;
                return sample;
            }
        }

        // These control IDs identify the native brush preview beneath SAI2's
        // tool grid. All three windows use the same, otherwise generic class.
        // On other hierarchies the user can select the panel explicitly.
        private static bool IsNativePreview(IntPtr window)
        {
            IntPtr parent = GetParent(window), tools = GetParent(parent);
            return GetDlgCtrlID(window) == 131692 && GetDlgCtrlID(parent) == 131687 &&
                GetDlgCtrlID(tools) == 131539 && IsSaiChild(window) && IsSaiChild(parent) && IsSaiChild(tools);
        }

        private static bool IsSaiChild(IntPtr window)
        {
            var name = new StringBuilder(48);
            return GetClassName(window, name, name.Capacity) > 0 && name.ToString() == "sflChildWindow";
        }

        internal static BitmapSource ReadCurrentPreview()
        {
            return ReadNativePreview(FindWindow());
        }

        private static IntPtr PreviewHandle(IntPtr main)
        {
            if (main == IntPtr.Zero) return IntPtr.Zero;
            IntPtr preview = IntPtr.Zero;
            EnumChildWindows(main, delegate(IntPtr child, IntPtr unused) {
                if (!IsWindowVisible(child) || !IsNativePreview(child)) return true;
                preview = child;
                return false;
            }, IntPtr.Zero);
            return preview;
        }

        [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr window,uint message,IntPtr param,IntPtr data,uint flags,uint timeout,out IntPtr result);

        internal static bool CycleBackground(IntPtr main)
        {
            var panel=PreviewHandle(main);
            if(panel==IntPtr.Zero||!IsChild(main,panel)||!IsNativePreview(panel))return false;
            IntPtr result;
            var point=new IntPtr(0x00080008);
            bool down=SendMessageTimeout(panel,0x0201,new IntPtr(1),point,2,500,out result)!=IntPtr.Zero;
            bool up=SendMessageTimeout(panel,0x0202,IntPtr.Zero,point,2,500,out result)!=IntPtr.Zero;
            return down&&up;
        }

        internal static BitmapSource ReadNativePreview(IntPtr main)
        {
            var preview=PreviewHandle(main);
            if (preview == IntPtr.Zero) return null;
            // PrintWindow is synchronous across processes. SAI2 may be busy.
            // Keep at most one pending print and allow the caller to recover.
            Task<BitmapSource> render;
            lock (printLock)
            {
                if (pendingPrint == null || pendingPrint.IsCompleted)
                {
                    pendingPanel = preview;
                    pendingPrint = Task.Run(() => RenderNativePreview(preview, main));
                }
                if (pendingPanel != preview) return null;
                render = pendingPrint;
            }
            return render.Wait(1000) ? render.Result : null;
        }

        private static BitmapSource RenderNativePreview(IntPtr window, IntPtr main)
        {
            NativeRect rect;
            if (!IsChild(main, window) || !IsNativePreview(window) || !GetClientRect(window, out rect) ||
                rect.Right < 12 || rect.Bottom < 6 || rect.Right > 8192 || rect.Bottom > 1024) return null;
            try
            {
                using (var bitmap = new Drawing.Bitmap(rect.Right, rect.Bottom, Drawing.Imaging.PixelFormat.Format24bppRgb))
                {
                    using (var graphics = Drawing.Graphics.FromImage(bitmap))
                    {
                        graphics.Clear(Drawing.Color.Fuchsia);
                        IntPtr dc = graphics.GetHdc();
                        try { if (!PrintWindow(window, dc, 1)) return null; }
                        finally { graphics.ReleaseHdc(dc); }
                    }
                    // An unsupported PrintWindow call can report success while
                    // leaving the target untouched or returning a black frame.
                    int first = bitmap.GetPixel(1, 1).ToArgb();
                    for (int y = 1; y < bitmap.Height - 1; y++)
                        for (int x = 1; x < bitmap.Width - 1; x += Math.Max(1, bitmap.Width / 256))
                            if (bitmap.GetPixel(x, y).ToArgb() != first) return ToSource(bitmap);
                    return null;
                }
            }
            catch (ExternalException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private static IntPtr FindWindow()
        {
            var processes = Process.GetProcessesByName("sai2");
            try
            {
                var handles = processes.Select(p => {
                    try { return p.MainWindowHandle; }
                    catch (InvalidOperationException) { return IntPtr.Zero; }
                    catch (Win32Exception) { return IntPtr.Zero; }
                }).Where(h => h != IntPtr.Zero).ToList();
                if (handles.Count == 1) return handles[0];
                uint foregroundProcess;
                GetWindowThreadProcessId(GetForegroundWindow(), out foregroundProcess);
                foreach (var handle in handles)
                {
                    uint process;
                    GetWindowThreadProcessId(handle, out process);
                    if (process != 0 && process == foregroundProcess) return handle;
                }
                return IntPtr.Zero;
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }

        private static bool Activate(IntPtr window)
        {
            SetForegroundWindow(window);
            try { DwmFlush(); } catch (DllNotFoundException) { }
            return GetForegroundWindow() == window;
        }

        private static bool ClientBounds(IntPtr window, out Drawing.Rectangle bounds)
        {
            NativeRect rect;
            var origin = new Drawing.Point();
            bounds = Drawing.Rectangle.Empty;
            if (!GetClientRect(window, out rect) || !ClientToScreen(window, ref origin)) return false;
            bounds = new Drawing.Rectangle(origin.X, origin.Y, rect.Right, rect.Bottom);
            return bounds.Width > 0 && bounds.Height > 0;
        }

        private static bool IsUncovered(IntPtr target, Drawing.Rectangle selection)
        {
            if (GetForegroundWindow() != target) return false;
            using (var outside = new Drawing.Region(selection))
            using (var graphics = Drawing.Graphics.FromHwnd(IntPtr.Zero))
            {
                foreach (var screen in System.Windows.Forms.Screen.AllScreens) outside.Exclude(screen.Bounds);
                if (!outside.IsEmpty(graphics)) return false;
            }
            bool clear = false;
            EnumWindows(delegate(IntPtr window, IntPtr unused) {
                if (window == target) { clear = true; return false; }
                if (!IsWindowVisible(window) || IsIconic(window)) return true;
                int cloaked;
                try { if (DwmGetWindowAttribute(window, 14, out cloaked, sizeof(int)) == 0 && cloaked != 0) return true; }
                catch (DllNotFoundException) { }
                NativeRect rect;
                if (!GetWindowRect(window, out rect)) return true;
                var occupied = Drawing.Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                return !occupied.IntersectsWith(selection);
            }, IntPtr.Zero);
            return clear;
        }

        // Copy only the user's selection, never the desktop or canvas as a whole.
        private static BitmapSource CopyRegion(Drawing.Rectangle area)
        {
            using (var bitmap = new Drawing.Bitmap(area.Width, area.Height, Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                using (var graphics = Drawing.Graphics.FromImage(bitmap))
                    graphics.CopyFromScreen(area.Location, Drawing.Point.Empty, area.Size);
                return ToSource(bitmap);
            }
        }

        private static BitmapSource ToSource(Drawing.Bitmap bitmap)
        {
            var data = bitmap.LockBits(new Drawing.Rectangle(Drawing.Point.Empty, bitmap.Size),
                Drawing.Imaging.ImageLockMode.ReadOnly, Drawing.Imaging.PixelFormat.Format24bppRgb);
            try
            {
                var source = BitmapSource.Create(bitmap.Width, bitmap.Height, 96, 96, PixelFormats.Bgr24, null,
                    data.Scan0, checked(data.Stride * bitmap.Height), data.Stride);
                source.Freeze();
                return source;
            }
            finally { bitmap.UnlockBits(data); }
        }

        private static Window Dialog(string title)
        {
            return new Window { Title = title, SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize, Background = SaitriWindow.Surface, Foreground = SaitriWindow.Ink,
                FontFamily = GuideTypography.Display };
        }

        private static Button ActionButton(string title, Action action)
        {
            var label = new TextBlock { Text = title, Foreground = SaitriWindow.Ink };
            var button = SaitriWindow.MakeButton(title, label, SaitriWindow.Subtle, SaitriWindow.Hover,
                SaitriWindow.Frame, double.NaN, 32);
            button.Padding = new Thickness(12, 3, 12, 3);
            button.Margin = new Thickness(6, 0, 0, 0);
            button.Click += delegate { action(); };
            return button;
        }

        private static bool Prepare(string name)
        {
            // SAITRI's modal dispatcher still allows input in SAI2, so the artist
            // can pick an unbound brush before entering selection mode.
            Window window = Dialog("SAI2 原生预览");
            window.Topmost = true;
            var panel = new StackPanel { Margin = new Thickness(18), Width = 320 };
            panel.Children.Add(new TextBlock { Text = "在 SAI2 中选中" + name + "，再点击取样。",
                TextWrapping = TextWrapping.Wrap, FontSize = 15, Foreground = SaitriWindow.Ink });
            panel.Children.Add(new TextBlock { Text = "可在 SAI2 的「窗口」菜单中开启「画笔预览」。",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 16), Foreground = SaitriWindow.Ink });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = ActionButton("取消", () => window.DialogResult = false);
            cancel.IsCancel = true;
            buttons.Children.Add(cancel);
            buttons.Children.Add(ActionButton("取样", () => window.DialogResult = true));
            panel.Children.Add(buttons);
            window.Content = panel;
            return window.ShowDialog() == true;
        }

        private static bool Confirm(Window owner, string name, BitmapSource sample, bool native, out bool retry)
        {
            Window window = Dialog("确认预览 · " + name);
            window.Owner = owner;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var panel = new StackPanel { Margin = new Thickness(18), Width = 330 };
            if (native) panel.Children.Add(new TextBlock { Text = "核对 SAI2 中选中的画笔和笔径，将此笔迹用于" + name + "？",
                TextWrapping = TextWrapping.Wrap, Foreground = SaitriWindow.Ink,
                Margin = new Thickness(0, 0, 0, 12) });
            panel.Children.Add(new Border { BorderBrush = SaitriWindow.Frame, Background = Brushes.White, BorderThickness = new Thickness(1),
                Height = 148, Child = new Image { Source = sample, Stretch = Stretch.Uniform, Margin = new Thickness(5) } });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0) };
            bool again = false;
            var cancel = ActionButton("取消", () => window.DialogResult = false);
            cancel.IsCancel = true;
            buttons.Children.Add(cancel);
            buttons.Children.Add(ActionButton(native ? "去 SAI2 选笔" : "重新框选", delegate { again = true; window.DialogResult = false; }));
            buttons.Children.Add(ActionButton("使用此预览", () => window.DialogResult = true));
            panel.Children.Add(buttons);
            window.Content = panel;
            bool saved = window.ShowDialog() == true;
            retry = again;
            return saved;
        }

        private sealed class RegionPicker : Window
        {
            internal Drawing.Rectangle Selected { get; private set; }
            private readonly Canvas canvas = new Canvas();
            private readonly Rectangle marque = new Rectangle { Stroke = Brushes.White, StrokeThickness = 2,
                Fill = new SolidColorBrush(Color.FromArgb(40, 73, 181, 168)), Visibility = Visibility.Hidden };
            private Point start;

            internal RegionPicker(Drawing.Rectangle bounds)
            {
                Title = "拖动框选 SAI2 画笔预览 · Esc 取消";
                WindowStyle = WindowStyle.None;
                AllowsTransparency = true;
                Background = new SolidColorBrush(Color.FromArgb(30, 0, 0, 0));
                ResizeMode = ResizeMode.NoResize;
                WindowStartupLocation = WindowStartupLocation.Manual;
                ShowInTaskbar = false;
                Topmost = true;
                Cursor = Cursors.Cross;
                Width = Height = 1;
                canvas.Background = Brushes.Transparent;
                canvas.Children.Add(marque);
                var hint = new Border { Background = new SolidColorBrush(Color.FromRgb(20, 28, 48)),
                    CornerRadius = new CornerRadius(5), Padding = new Thickness(10, 6, 10, 6),
                    Child = new TextBlock { Text = Title, Foreground = Brushes.White }, IsHitTestVisible = false };
                Canvas.SetLeft(hint, 12);
                Canvas.SetTop(hint, 10);
                canvas.Children.Add(hint);
                Content = canvas;
                ContentRendered += delegate { SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1),
                    bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0040); };
                KeyDown += delegate(object sender, KeyEventArgs args) { if (args.Key == Key.Escape) DialogResult = false; };
                canvas.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args) {
                    start = args.GetPosition(canvas); canvas.CaptureMouse(); marque.Visibility = Visibility.Visible;
                    UpdateSelection(start);
                };
                canvas.MouseMove += delegate(object sender, MouseEventArgs args) {
                    if (canvas.IsMouseCaptured) UpdateSelection(args.GetPosition(canvas));
                };
                canvas.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs args) {
                    if (!canvas.IsMouseCaptured) return;
                    canvas.ReleaseMouseCapture();
                    Rect box = UpdateSelection(args.GetPosition(canvas));
                    Point a = canvas.PointToScreen(box.TopLeft), b = canvas.PointToScreen(box.BottomRight);
                    Selected = Drawing.Rectangle.Intersect(bounds, Drawing.Rectangle.FromLTRB(
                        (int)Math.Floor(a.X), (int)Math.Floor(a.Y), (int)Math.Ceiling(b.X), (int)Math.Ceiling(b.Y)));
                    if (Selected.Width >= 3 && Selected.Height >= 3) DialogResult = true;
                };
            }

            private Rect UpdateSelection(Point end)
            {
                var point = new Point(Math.Max(0, Math.Min(end.X, canvas.ActualWidth)),
                    Math.Max(0, Math.Min(end.Y, canvas.ActualHeight)));
                var rect = new Rect(start, point);
                Canvas.SetLeft(marque, rect.Left); Canvas.SetTop(marque, rect.Top);
                marque.Width = rect.Width; marque.Height = rect.Height;
                return rect;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { internal int Left, Top, Right, Bottom; }
        private delegate bool WindowCallback(IntPtr window, IntPtr unused);
        [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, WindowCallback callback, IntPtr unused);
        [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr unused);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out NativeRect rect);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Drawing.Point point);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    }
}
