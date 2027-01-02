using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AtriKeys
{
    internal sealed class NativeHost : IDisposable
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupValue = "SAITRI";
        private const int HotkeyId = 1;
        private const int BrushHotkeyId = 2, PreviousBrushId = 3, SideBrushId = 4;
        private const int WmHotkey = 0x0312;
        private const int WmSettingChange = 0x001A;
        private const uint ControlAltNoRepeat = 0x4003;
        private const int PanelKey = (int)Forms.Keys.Oemtilde;
        internal const string PanelShortcut = "Ctrl + Alt + `";
        private const uint KeepZOrderAndFocus = 0x0004 | 0x0010 | 0x0200;
        private const int DwmTransitionsForceDisabled = 3;
        private readonly GuideWindow window;
        private StudioWindow studio;
        private Rectangle studioArea;
        private readonly double preferredWidth;
        private readonly double preferredHeight;
        private readonly double minimumWidth;
        private readonly double minimumHeight;
        private readonly SessionInstance session;
        private RegisteredWaitHandle signalWait;
        private HwndSource messageWindow;
        private SaiShortcutInput shortcutInput;
        private SaiLiveKeys liveKeys;
        private BrushPicker brushPicker;
        private DispatcherTimer brushMonitor;
        private int brushChord,previousChord,sideChord;
        private ShortcutUsage usage;
        private DispatcherTimer usageSaveTimer;
        private int panelChord;
        private Forms.NotifyIcon tray;
        private Forms.ContextMenuStrip menu;
        private Forms.ToolStripMenuItem startupItem;
        private Icon icon;
        private IntPtr previousWindow;
        private bool registered;
        private bool disposed;
        private bool sessionEnding;
        private bool panelRequested;
        private bool exitRequested;

        public NativeHost(GuideWindow window, SessionInstance session)
        {
            this.window = window;
            this.session = session;
            preferredWidth = double.IsNaN(window.Width) ? 420 : window.Width;
            preferredHeight = double.IsNaN(window.Height) ? 650 : window.Height;
            minimumWidth = window.MinWidth;
            minimumHeight = window.MinHeight;
        }

        public string HotkeyLabel { get; private set; }

        public void Start()
        {
            Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Topmost = true;
            window.DismissRequested += HidePanel;
            window.Closing += OnWindowClosing;
            Application.Current.SessionEnding += OnSessionEnding;

            HwndSourceParameters parameters = new HwndSourceParameters(session.HostWindowName);
            parameters.WindowStyle = unchecked((int)0x80000000); // hidden WS_POPUP
            parameters.ExtendedWindowStyle = 0x80 | 0x08000000; // tool window, no activation
            parameters.Width = 0;
            parameters.Height = 0;
            messageWindow = new HwndSource(parameters);
            messageWindow.AddHook(OnMessage);

            // Only the toggle belongs to the desktop. Never grab a second shortcut on failure.
            registered = !Program.IsPreview && RegisterHotKey(messageWindow.Handle, HotkeyId, ControlAltNoRepeat, PanelKey);
            if (registered) panelChord = (1 << 16) | (1 << 17) | PanelKey;
            HotkeyLabel = registered ? PanelShortcut : "双击托盘图标";
            window.SetHotkeyLabel(HotkeyLabel);
            usage = new ShortcutUsage();
            window.WorkspaceRequested += ShowStudio;
            GuideData.CatalogChanged += window.RefreshGuide;
            SaiKeySync.LibraryBusy = delegate { return studio != null && studio.UpdatingLibrary; };
            ProfileSync.Start();
            AutoPack.Start();
            CreateTray();
            // Preview mode does not register global shortcuts or count usage.
            if (!Program.IsPreview)
            {
                usageSaveTimer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher);
                usageSaveTimer.Interval = TimeSpan.FromSeconds(2);
                usageSaveTimer.Tick += SavePendingUsage;
                shortcutInput = new SaiShortcutInput(messageWindow.Handle,
                    chord => chord == panelChord || (chord!=0&&(chord==brushChord||chord==previousChord||chord==sideChord)) ||
                        (liveKeys != null && liveKeys.Claims(chord)) ?
                        null : usage.MatchChord(chord), RecordUsage);
                liveKeys = new SaiLiveKeys(messageWindow.Handle, () => shortcutInput.ShortcutWindow,
                    chord => RecordUsage(usage.MatchChord(chord)));
                brushPicker = new BrushPicker(shortcutInput);
                brushMonitor = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher)
                    { Interval = TimeSpan.FromMilliseconds(450) };
                brushMonitor.Tick += CheckBrushHotkey;
                shortcutInput.DrawingChanged += UpdateBrushHotkey;
                GuideData.CatalogChanged += UpdateBrushHotkey;
                OrbitBook.Changed += UpdateBrushHotkey;
                UpdateBrushHotkey();
                if (!registered)
                    tray.ShowBalloonTip(5000, "SAITRI", PanelShortcut + " 不可用。双击托盘图标打开手册。", Forms.ToolTipIcon.Info);
            }
            signalWait = ThreadPool.RegisterWaitForSingleObject(session.ShowSignal, OnShowSignal, null, Timeout.Infinite, false);
        }

        private void CheckBrushHotkey(object sender, EventArgs args) { UpdateBrushHotkey(); }

        // Reserve brush actions only while an eligible canvas owns focus.
        // A local manual entry or an active key plan takes precedence.
        private bool RegisterBrushAction(int id,int desired,ref int current)
        {
            bool conflict=desired!=0&&(desired==panelChord||usage.MatchChord(desired)!=null||
                liveKeys!=null&&liveKeys.Claims(desired));
            if(current!=0&&(current!=desired||conflict))
            {
                UnregisterHotKey(messageWindow.Handle,id);
                current=0;
            }
            if(desired==0||current==desired)return true;
            if(conflict||!RegisterHotKey(messageWindow.Handle,id,0x4000|SaiLiveKeys.Modifiers(desired),
                (uint)(desired&255)))return false;
            current=desired;
            if(DrawingApps.IsSai)ProfileSync.CheckOnDemand();
            return true;
        }

        private void UpdateBrushHotkey()
        {
            if(disposed)return;
            if(liveKeys!=null)liveKeys.Update();
            brushMonitor.IsEnabled=shortcutInput.WatchingPainter;
            bool active=shortcutInput.PickerCanvas!=IntPtr.Zero;
            var settings=OrbitBook.Current;
            if(!active&&!brushPicker.DrawingStroke)brushPicker.Cancel();
            int open=active?settings.Open:0,back=active?settings.Previous:0;
            int side=active&&settings.Side>0?settings.Side:0;
            // Free stale bindings before registering any replacement. A key
            // can move from the tablet to the keyboard in a single save.
            if(brushChord!=0&&brushChord!=open)RegisterBrushAction(BrushHotkeyId,0,ref brushChord);
            if(previousChord!=0&&previousChord!=back)RegisterBrushAction(PreviousBrushId,0,ref previousChord);
            if(sideChord!=0&&sideChord!=side)RegisterBrushAction(SideBrushId,0,ref sideChord);
            bool opens=RegisterBrushAction(BrushHotkeyId,open,ref brushChord);
            bool returns=RegisterBrushAction(PreviousBrushId,back,ref previousChord);
            bool maps=RegisterBrushAction(SideBrushId,side,ref sideChord);
            if(!active)return;
            if(opens&&open!=0||maps&&side!=0)brushPicker.Prepare();
            int blocked=!opens?open:!returns?back:!maps?side:0;
            string issue=blocked==0?null:ShortcutUsage.DisplayKeys(blocked)+" 已占用，请在环形选笔中改键";
            if(BrushPicker.SetConflict(issue)&&issue!=null)
                tray.ShowBalloonTip(4500,"SAITRI · 环形选笔",issue,Forms.ToolTipIcon.Info);
        }

        private void RecordUsage(string chordId)
        {
            usage.Record(chordId);
            if (!usageSaveTimer.IsEnabled) usageSaveTimer.Start();
        }

        private void SavePendingUsage(object sender, EventArgs args)
        {
            usageSaveTimer.Stop();
            usage.Flush();
            usageSaveTimer.Interval = TimeSpan.FromSeconds(usage.SaveFailed ? 30 : 2);
            if (usage.SaveFailed) usageSaveTimer.Start();
        }

        private void CreateTray()
        {
            menu = new Forms.ContextMenuStrip { ImageScalingSize = Forms.SystemInformation.SmallIconSize };
            menu.Items.Add("打开速查窗", null, delegate { ShowPanel(); }).Tag = "quick-guide";
            menu.Items.Add("打开主窗口", null, delegate { ShowStudio(); }).Tag = "expand";
            if (!Program.IsPreview)
            {
                startupItem = new Forms.ToolStripMenuItem("登录时启动");
                startupItem.Click += ToggleStartup;
                menu.Items.Add(startupItem);
                menu.Opening += delegate { ReadStartupState(); };
            }
            menu.Opening += delegate { ApplyTrayTheme(); };
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { RequestExit(); }).Tag = "close";
            using (var stream = typeof(NativeHost).Assembly.GetManifestResourceStream("AtriKeys.nocturne.tray.ico"))
                icon = new Icon(stream, Forms.SystemInformation.SmallIconSize);
            tray = new Forms.NotifyIcon();
            tray.Icon = icon;
            tray.Text = Program.IsPreview ? "SAITRI · 动效预览" : "SAITRI · " + HotkeyLabel;
            tray.ContextMenuStrip = menu;
            tray.MouseDoubleClick += delegate(object sender, Forms.MouseEventArgs args)
            {
                if (args.Button == Forms.MouseButtons.Left) ShowPanel();
            };
            tray.Visible = true;
        }

        private sealed class TrayColors : Forms.ProfessionalColorTable
        {
            private readonly bool dark = SaitriWindow.IsDark;
            internal Color Ink { get { return dark ? Color.FromArgb(232,239,239) : Color.FromArgb(29,48,59); } }
            internal Color Accent { get { return dark ? Color.FromArgb(195,236,235) : Color.FromArgb(38,102,104); } }
            public override Color ToolStripDropDownBackground { get { return dark ? Color.FromArgb(27,39,59) : Color.White; } }
            public override Color MenuBorder { get { return dark ? Color.FromArgb(50,67,91) : Color.FromArgb(221,231,232); } }
            public override Color MenuItemSelected { get { return dark ? Color.FromArgb(41,64,83) : Color.FromArgb(225,242,240); } }
            public override Color MenuItemBorder { get { return MenuItemSelected; } }
            public override Color ImageMarginGradientBegin { get { return ToolStripDropDownBackground; } }
            public override Color ImageMarginGradientMiddle { get { return ToolStripDropDownBackground; } }
            public override Color ImageMarginGradientEnd { get { return ToolStripDropDownBackground; } }
            public override Color SeparatorDark { get { return MenuBorder; } }
            public override Color SeparatorLight { get { return ToolStripDropDownBackground; } }
            public override Color CheckBackground { get { return dark ? Accent : MenuItemSelected; } }
            public override Color CheckSelectedBackground { get { return CheckBackground; } }
            public override Color CheckPressedBackground { get { return CheckBackground; } }
        }

        private void ApplyTrayTheme()
        {
            var palette = new TrayColors();
            if (menu.ForeColor == palette.Ink) return;
            menu.Renderer = new Forms.ToolStripProfessionalRenderer(palette) { RoundedEdges = false };
            menu.BackColor = palette.ToolStripDropDownBackground;
            menu.ForeColor = palette.Ink;
            foreach (Forms.ToolStripItem item in menu.Items)
            {
                if (item.Tag == null) continue;
                var old = item.Image;
                item.Image = TrayGlyph((string)item.Tag, palette.Accent, menu.ImageScalingSize.Width);
                if (old != null) old.Dispose();
            }
        }

        private static Bitmap TrayGlyph(string name, Color color, int size)
        {
            var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(color.R, color.G, color.B));
            var glyph = GuideIcons.Get(name, brush, size);
            glyph.Measure(new System.Windows.Size(size, size));
            glyph.Arrange(new Rect(0, 0, size, size));
            var surface = new System.Windows.Media.Imaging.RenderTargetBitmap(size, size, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            surface.Render(glyph);
            var image = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            var bounds = new Rectangle(0, 0, size, size);
            var data = image.LockBits(bounds, System.Drawing.Imaging.ImageLockMode.WriteOnly, image.PixelFormat);
            try
            {
                surface.CopyPixels(Int32Rect.Empty, data.Scan0, size * data.Stride, data.Stride);
            }
            finally { image.UnlockBits(data); }
            return image;
        }

        private static string StartupCommand()
        {
            return "\"" + Forms.Application.ExecutablePath + "\" --background";
        }

        private void ReadStartupState()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    string command = key == null ? null : key.GetValue(StartupValue) as string;
                    startupItem.Checked = string.Equals(command, StartupCommand(), StringComparison.OrdinalIgnoreCase);
                    startupItem.Enabled = true;
                }
            }
            catch (SecurityException) { startupItem.Enabled = false; }
            catch (UnauthorizedAccessException) { startupItem.Enabled = false; }
            catch (IOException) { startupItem.Enabled = false; }
        }

        private void ToggleStartup(object sender, EventArgs args)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) throw new IOException();
                    if (startupItem.Checked) key.DeleteValue(StartupValue, false);
                    else key.SetValue(StartupValue, StartupCommand(), RegistryValueKind.String);
                }
                ReadStartupState();
            }
            catch (SecurityException) { ReportStartupError(); }
            catch (UnauthorizedAccessException) { ReportStartupError(); }
            catch (IOException) { ReportStartupError(); }
        }

        private void ReportStartupError()
        {
            ReadStartupState();
            tray.ShowBalloonTip(5000, "SAITRI", "Windows 未能保存登录启动设置。", Forms.ToolTipIcon.Warning);
        }

        private void OnShowSignal(object state, bool timeout)
        {
            if (!window.Dispatcher.HasShutdownStarted)
                window.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
                {
                    if (disposed || sessionEnding || exitRequested) return;
                    bool openStudio = session.TakeStudioRequest();
                    // Preserve the active editor, selection and scroll position.
                    if (studio != null && studio.IsVisible && !studio.Tucking)
                    {
                        if (studio.WindowState == WindowState.Minimized) ShowStudio();
                        else studio.Activate();
                    }
                    else if (openStudio || (Program.IsPreview && !panelRequested)) ShowStudio();
                    else if (window.IsVisible && panelRequested) window.Activate();
                    else ShowPanel();
                }));
        }

        private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == WmSettingChange)
            {
                GuideWindow.RefreshTheme();
                if (studio != null) studio.UpdateThemeHint();
            }
            if (shortcutInput != null) shortcutInput.ProcessMessage(message, wParam, lParam);
            if (message == WmHotkey && liveKeys != null && liveKeys.Dispatch(wParam.ToInt32(),lParam))
            {
                handled = true;
                return IntPtr.Zero;
            }
            if (message == WmHotkey && wParam.ToInt32() == HotkeyId)
            {
                handled = true;
                Toggle();
            }
            if(message==WmHotkey&&(wParam.ToInt32()==BrushHotkeyId||wParam.ToInt32()==PreviousBrushId||wParam.ToInt32()==SideBrushId))
            {
                handled=true;
                bool back=wParam.ToInt32()==PreviousBrushId;
                int chord=back?previousChord:wParam.ToInt32()==SideBrushId?sideChord:brushChord;
                int packed=unchecked((int)lParam.ToInt64());
                if(!disposed&&chord!=0&&((packed>>16)&0xffff)==(chord&255)&&
                    (packed&15)==SaiLiveKeys.Modifiers(chord))brushPicker.BeginPick(chord,back);
            }
            return IntPtr.Zero;
        }

        private IntPtr EnsurePanelHandle()
        {
            var helper = new WindowInteropHelper(window);
            if (helper.Handle != IntPtr.Zero) return helper.Handle;
            IntPtr hwnd = helper.EnsureHandle();
            // The panel supplies its own transition, including its first and last transparent frame.
            int disable = 1;
            try { DwmSetWindowAttribute(hwnd, DwmTransitionsForceDisabled, ref disable, sizeof(int)); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            return hwnd;
        }

        public void WarmWhileHidden()
        {
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                if (disposed || exitRequested || sessionEnding || window.IsVisible) return;
                EnsurePanelHandle();
                var content = (FrameworkElement)window.Content;
                var size = new System.Windows.Size(preferredWidth, preferredHeight);
                content.Measure(size);
                content.Arrange(new Rect(size));
            }));
        }

        public void Toggle()
        {
            if (studio != null && studio.IsVisible && !studio.Tucking) ShowPanel();
            else if (panelRequested) HidePanel();
            else ShowPanel();
        }

        internal void ShowStudio()
        {
            if (disposed || sessionEnding || exitRequested) return;
            IntPtr foreground = GetForegroundWindow();
            IntPtr quickHandle = new WindowInteropHelper(window).Handle;
            bool first = studio == null;
            if (first)
            {
                studio = new StudioWindow(usage, () => shortcutInput != null && shortcutInput.Available);
                studio.UpdateRequested=ExitForUpdate;
                studio.SetShortcutLabel(HotkeyLabel);
                studio.QuickRequested += ShowPanel;
                studio.HideRequested += HideStudio;
            }
            IntPtr studioHandle = new WindowInteropHelper(studio).Handle;
            if (foreground != IntPtr.Zero && foreground != quickHandle && foreground != studioHandle)
                previousWindow = foreground;
            IntPtr anchor = window.IsVisible ? quickHandle : foreground;
            if (window.IsVisible)
            {
                panelRequested = false;
                window.RememberPosition();
                // Leave the transparent guide alive for its final render pass. A
                // return before the commit reverses the transition and cancels it.
                window.ConcealForStudio(delegate {
                    if (disposed || sessionEnding || panelRequested) return;
                    window.Hide();
                    window.EndHideMotion();
                });
            }
            if (first)
            {
                // Give a new workspace the same monitor as the guide, including non-primary screens.
                var screen = anchor == IntPtr.Zero ? Forms.Screen.FromPoint(Forms.Cursor.Position) : Forms.Screen.FromHandle(anchor);
                Rectangle area = screen.WorkingArea;
                studio.WindowStartupLocation = WindowStartupLocation.Manual;
                studioHandle = new WindowInteropHelper(studio).EnsureHandle();
                double scale = FitStudio(studioHandle,area);
                int width = (int)Math.Round(studio.Width * scale);
                int height = (int)Math.Round(studio.Height * scale);
                MoveIfNeeded(studioHandle, area.Left + (area.Width - width)/2,
                    area.Top + (area.Height - height)/2, width, height);
                studio.LocationChanged += delegate {
                    if (!studio.IsVisible || studio.WindowState == WindowState.Minimized) return;
                    var target = Forms.Screen.FromHandle(studioHandle).WorkingArea;
                    if (target != studioArea) FitStudio(studioHandle,target);
                };
                studio.DpiChanged += delegate {
                    FitStudio(studioHandle,Forms.Screen.FromHandle(studioHandle).WorkingArea);
                };
            }
            else if (!studio.IsVisible)
            {
                var area = Forms.Screen.FromHandle(studioHandle).WorkingArea;
                if (area != studioArea) FitStudio(studioHandle,area);
            }
            studio.Reveal();
            if (Program.IsPreview && first) studio.PlayIntro();
            if (GetForegroundWindow() != studioHandle) SetForegroundWindow(studioHandle);
        }

        private double FitStudio(IntPtr handle, Rectangle area)
        {
            studioArea = area;
            double scale = MonitorScale(area,handle);
            int gap = (int)Math.Round(12 * scale);
            studio.FitWorkArea(Math.Max(1, area.Width - 2 * gap) / scale,
                Math.Max(1, area.Height - 2 * gap) / scale);
            return scale;
        }

        private void HideStudio()
        {
            if (studio == null || !studio.IsVisible) return;
            if (Program.IsPreview) { RequestExit(); return; }
            studio.SaveView();
            bool restore = studio.IsActive;
            studio.TuckAway();
            if (restore && previousWindow != IntPtr.Zero && IsWindow(previousWindow) &&
                IsWindowVisible(previousWindow) && !IsIconic(previousWindow)) SetForegroundWindow(previousWindow);
            previousWindow = IntPtr.Zero;
        }

        public void ShowPanel()
        {
            if (disposed || exitRequested || sessionEnding) return;
            IntPtr foreground = GetForegroundWindow();
            bool fromStudio = studio != null && studio.IsVisible;
            IntPtr workspace = fromStudio ? new WindowInteropHelper(studio).Handle : IntPtr.Zero;
            if (fromStudio) studio.SaveView();
            bool fresh = !window.IsVisible;
            bool reversing = !fresh && !panelRequested;
            panelRequested = true;
            window.IsHitTestVisible = true;
            if (fresh) window.SetTransitionHidden();
            IntPtr hwnd = EnsurePanelHandle();
            if (foreground != hwnd && foreground != IntPtr.Zero && foreground != workspace)
                previousWindow = foreground;

            if (!reversing || fromStudio)
                PositionPanel(hwnd, foreground != IntPtr.Zero ? foreground : previousWindow, fresh);
            if (GetForegroundWindow() != hwnd) SetForegroundWindow(hwnd);
            if (!window.IsActive) window.Activate();
            // Transfer activation directly. Hiding the studio first briefly
            // activates an unrelated window underneath the two SAITRI views.
            if (fromStudio) studio.TuckAway();
            window.EndHideMotion();
            if (reversing)
            {
                window.FocusSearch(false);
                window.AnimateTransition(true, null);
                return;
            }
            window.PrepareForShow();
            if (fresh) window.RevealAfterLayout();
        }

        private void PositionPanel(IntPtr hwnd, IntPtr anchor, bool show)
        {
            Forms.Screen screen = anchor == IntPtr.Zero
                ? Forms.Screen.FromPoint(Forms.Cursor.Position) : Forms.Screen.FromHandle(anchor);
            Rectangle area = screen.WorkingArea;
            double scale = MonitorScale(area, hwnd);
            int margin = (int)Math.Round(16 * scale);
            // On tiny work areas the available drawing surface comes first.
            int maxWidth = Math.Max(1, area.Width - 2 * margin);
            int maxHeight = Math.Max(1, area.Height - 2 * margin);
            int width = Math.Min(maxWidth, Math.Max(1, (int)Math.Ceiling(preferredWidth * scale)));
            int height = Math.Min(maxHeight, Math.Max(1, (int)Math.Ceiling(preferredHeight * scale)));
            window.MinWidth = Math.Min(minimumWidth, width / scale);
            window.MinHeight = Math.Min(minimumHeight, height / scale);
            window.Width = width / scale;
            window.Height = height / scale;
            int x = area.Right - margin - width;
            int y = area.Top + (area.Height - height) / 2;
            MoveIfNeeded(hwnd, x, y, width, height);
            if (show)
            {
                window.Show();
                // WPF can renegotiate its device size when crossing DPI boundaries on Show.
                MoveIfNeeded(hwnd, x, y, width, height);
            }
        }

        internal static void MoveIfNeeded(IntPtr hwnd, int x, int y, int width, int height)
        {
            NativeRect current;
            if (GetWindowRect(hwnd, out current) && current.Left == x && current.Top == y &&
                current.Right - x == width && current.Bottom - y == height) return;
            SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, KeepZOrderAndFocus);
        }

        internal static double MonitorScale(Rectangle area, IntPtr hwnd)
        {
            var center = new NativePoint { X = area.Left + area.Width / 2, Y = area.Top + area.Height / 2 };
            IntPtr monitor = MonitorFromPoint(center, 2);
            try
            {
                uint x, y;
                if (GetDpiForMonitor(monitor, 0, out x, out y) == 0 && x > 0) return x / 96.0;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            using (Graphics graphics = Graphics.FromHwnd(hwnd)) return graphics.DpiX / 96.0;
        }

        public void HidePanel()
        {
            if (!panelRequested || disposed || exitRequested) return;
            panelRequested = false;
            window.BeginHideMotion();
            window.IsHitTestVisible = false;
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            IntPtr restore = previousWindow;
            if (GetForegroundWindow() == hwnd && restore != IntPtr.Zero && restore != hwnd &&
                IsWindow(restore) && IsWindowVisible(restore) && !IsIconic(restore))
                SetForegroundWindow(restore);
            window.AnimateTransition(false, delegate
            {
                if (disposed || panelRequested) return;
                window.Hide();
                window.EndHideMotion();
                previousWindow = IntPtr.Zero;
                window.RememberPosition();
            });
        }

        private bool ExitForUpdate(ReleaseInstall prepared)
        {
            if(Program.IsPreview||exitRequested||sessionEnding||disposed||SaiKeySync.Writing||studio.UpdatingLibrary)
                return false;
            Program.Update=prepared;
            RequestExit();
            if(!exitRequested)Program.Update=null;
            return exitRequested;
        }

        private void RequestExit()
        {
            if (exitRequested || disposed) return;
            if((SaiKeySync.Writing || (studio!=null&&studio.UpdatingLibrary))&&!sessionEnding)
            {
                var wait=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(180) };
                wait.Tick+=delegate { if(!SaiKeySync.Writing && (studio==null || !studio.UpdatingLibrary)){wait.Stop();RequestExit();} };
                wait.Start();
                return;
            }
            if(usage!=null)usage.Flush();
            bool draftSaved=studio==null||studio.SaveDraft();
            if((!draftSaved||(usage!=null&&usage.SaveFailed))&&
                MessageBox.Show("部分草稿或统计未能保存。仍要退出并放弃未保存的更改吗？","SAITRI",
                    MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            exitRequested = true;
            // A minimized window or a sleeping display may suspend WPF render ticks.
            // Quitting must still complete if the last frame cannot be delivered.
            if (!SaitriWindow.MotionEnabled || sessionEnding) { Shutdown(); return; }
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
            Action finish = delegate {
                timeout.Stop();
                if(!disposed) Shutdown();
            };
            timeout.Tick += delegate { finish(); };
            timeout.Start();
            if (window.IsVisible && panelRequested) window.PlayExit(finish);
            else if(studio != null && studio.IsVisible && studio.WindowState != WindowState.Minimized)
                studio.PlayExit(finish);
            else SaitriWindow.TrayFarewell(finish);
        }

        private void Shutdown()
        {
            Dispose();
            Application.Current.Shutdown();
        }

        private void OnWindowClosing(object sender, CancelEventArgs args)
        {
            if (disposed || sessionEnding || window.Dispatcher.HasShutdownStarted) return;
            args.Cancel = true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(HidePanel));
        }

        private void OnSessionEnding(object sender, SessionEndingCancelEventArgs args)
        {
            if (usage != null) usage.Flush();
            window.RememberPosition();
            if (studio != null) studio.SaveView();
            sessionEnding = true;
            Program.Update=null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (brushPicker != null)
            {
                shortcutInput.DrawingChanged -= UpdateBrushHotkey;
                GuideData.CatalogChanged -= UpdateBrushHotkey;
                OrbitBook.Changed -= UpdateBrushHotkey;
                brushMonitor.Stop();
                brushMonitor.Tick -= CheckBrushHotkey;
                if(brushChord!=0)UnregisterHotKey(messageWindow.Handle,BrushHotkeyId);
                if(previousChord!=0)UnregisterHotKey(messageWindow.Handle,PreviousBrushId);
                if(sideChord!=0)UnregisterHotKey(messageWindow.Handle,SideBrushId);
                brushPicker.Cancel();
                brushPicker.Close();
            }
            AutoPack.Stop();
            if (liveKeys != null) liveKeys.Dispose();
            SaiKeySync.LibraryBusy = null;
            ProfileSync.Stop();
            window.DisposeMotion();
            if (studio != null)
            {
                studio.EndUpdate();
                studio.UpdateRequested=null;
                studio.SaveView();
                studio.QuickRequested -= ShowPanel;
                studio.HideRequested -= HideStudio;
            }
            if (shortcutInput != null) shortcutInput.Dispose();
            if (usageSaveTimer != null)
            {
                usageSaveTimer.Stop();
                usageSaveTimer.Tick -= SavePendingUsage;
            }
            if (usage != null)
            {
                GuideData.CatalogChanged -= window.RefreshGuide;
                window.WorkspaceRequested -= ShowStudio;
                usage.Flush();
            }
            if (signalWait != null) signalWait.Unregister(null);
            if (messageWindow != null)
            {
                if (registered) UnregisterHotKey(messageWindow.Handle, HotkeyId);
                messageWindow.RemoveHook(OnMessage);
                messageWindow.Dispose();
            }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (menu != null)
            {
                foreach (Forms.ToolStripItem item in menu.Items)
                    if (item.Image != null) item.Image.Dispose();
                menu.Dispose();
            }
            if (icon != null) icon.Dispose();
            window.RememberPosition();
            window.DismissRequested -= HidePanel;
            window.Closing -= OnWindowClosing;
            Application.Current.SessionEnding -= OnSessionEnding;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
    }
}
