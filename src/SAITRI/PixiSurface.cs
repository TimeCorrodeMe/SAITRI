using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace AtriKeys
{
    // The native controls and this non-interactive browser share one WPF visual tree.
    internal sealed class PixiSurface : Grid, IDisposable
    {
        private IPixiPage page;
        private bool active, starting, disposed, failedThisActivation, initializationAllowed, waitingForDisplay;
        private double headerHeight = 60;
        private string queuedEffect;
        internal bool IsSceneReady { get; private set; }
        internal bool IsSceneActive { get { return IsSceneReady && active && IsVisible; } }
        internal string LastError { get; private set; }

        internal PixiSurface()
        {
            IsHitTestVisible = false;
            Focusable = false;
            ClipToBounds = true;
            IsVisibleChanged += delegate { ApplyActivity(); };
            Loaded += delegate { ApplyActivity(); };
        }

        internal void SetActive(bool value)
        {
            if (disposed) return;
            if (!value) { failedThisActivation = false; queuedEffect = null; }
            active = value;
            ApplyActivity();
        }

        // Constructing the first Chromium composition controller can occupy the UI
        // thread briefly. The native reveal opens this gate after its final frame.
        internal void AllowInitialization()
        {
            if (initializationAllowed || disposed) return;
            initializationAllowed = true;
            ApplyActivity();
        }

        internal void SetHeaderHeight(double height)
        {
            if (Double.IsNaN(height) || Double.IsInfinity(height)) return;
            headerHeight = Math.Max(0, height);
            if (IsSceneReady) Send(LayoutMessage());
        }

        private string LayoutMessage()
        {
            return "{\"type\":\"layout\",\"headerHeight\":" + Number(headerHeight) +
                ",\"dark\":" + (SaitriWindow.IsDark ? "true" : "false") + "}";
        }

        internal void Play(string effect, double x = .5, double y = .5, int direction = 1)
        {
            switch (effect)
            {
                case "open": case "close": case "page": case "stats": case "edit": case "press": case "search": break;
                default: return;
            }
            if (disposed || !active) return;
            string message = "{\"type\":\"" + effect + "\",\"x\":" + Unit(x) + ",\"y\":" + Unit(y) +
                ",\"direction\":" + (direction < 0 ? "-1" : "1") + "}";
            if (IsSceneActive) Send(message);
            else queuedEffect = message;
        }

        internal void PlayBar(double x, double y, double width)
        {
            if (IsSceneActive)
                Send("{\"type\":\"bar\",\"x\":" + Unit(x) + ",\"y\":" + Unit(y) + ",\"width\":" + Unit(width) + "}");
        }

        internal void PlayPageTurn(Rect bounds, double offset, double duration)
        {
            if (IsSceneActive)
                Send("{\"type\":\"turn\",\"x\":" + Unit(bounds.X) + ",\"y\":" + Unit(bounds.Y) +
                    ",\"width\":" + Unit(bounds.Width) + ",\"height\":" + Unit(bounds.Height) +
                    ",\"offset\":" + Number(offset) + ",\"duration\":" + Number(duration) + "}");
        }

        internal void EndPageTurn()
        {
            if (IsSceneActive) Send("{\"type\":\"endTurn\"}");
        }

        private static string Number(double number) { return number.ToString("0.####", CultureInfo.InvariantCulture); }
        private static string Unit(double number) { return Number(Double.IsNaN(number) ? 0 : Math.Max(0, Math.Min(1, number))); }

        private void ApplyActivity()
        {
            if (disposed) return;
            bool visible = IsVisible && IsLoaded && active;
            if (IsSceneReady && page != null)
            {
                if (visible)
                {
                    page.Element.Visibility = Visibility.Visible;
                    Send(LayoutMessage());
                }
                Send(visible ? "{\"type\":\"active\",\"active\":true}" : "{\"type\":\"active\",\"active\":false}");
                if (page != null)
                {
                    page.Element.Opacity = visible ? 1 : 0;
                    if (!visible) page.Element.Visibility = Visibility.Hidden;
                }
            }
            else if (visible && initializationAllowed && !starting && page == null && !failedThisActivation) StartPage();
        }

        // Windows exposes a WinDisc placeholder after an RDP disconnect. The
        // composition view creates its D3D surface in Loaded, outside StartPage.
        // Keep WPF controls active and defer only the particle layer until reconnect.
        private bool DisplayReady()
        {
            var display = System.Windows.Forms.Screen.PrimaryScreen;
            bool available = display != null && display.DeviceName != "WinDisc";
            if (!available && !waitingForDisplay)
            {
                waitingForDisplay = true;
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
            }
            if (available) StopWaitingForDisplay();
            return available;
        }

        private void DisplayChanged(object sender, EventArgs args)
        {
            Dispatcher.BeginInvoke(new Action(ApplyActivity));
        }

        private void StopWaitingForDisplay()
        {
            if (!waitingForDisplay) return;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            waitingForDisplay = false;
        }

        private async void StartPage()
        {
            if (!DisplayReady()) return;
            starting = true;
            try
            {
                await Task.Run((Action)PixiRuntime.Prepare);
                if (disposed || !active || !IsVisible || !DisplayReady()) return;
                var current = CreatePage();
                page = current;
                Children.Add(current.Element);
                await current.Start();
            }
            catch (Exception ex) { Fail(ex.GetBaseException().Message); }
            finally { starting = false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private IPixiPage CreatePage() { return new BrowserPage(Ready, Fail); }

        private void Ready()
        {
            if (disposed || page == null) return;
            IsSceneReady = true;
            LastError = null;
            ApplyActivity();
            if (IsSceneActive && queuedEffect != null) Send(queuedEffect);
            queuedEffect = null;
        }

        private void Send(string message)
        {
            if (page == null || disposed) return;
            try { page.Send(message); }
            catch (Exception ex) { Fail(ex.GetBaseException().Message); }
        }

        private void Fail(string error)
        {
            if (disposed) return;
            LastError = error;
            failedThisActivation = true;
            ResetPage();
        }

        private void ResetPage()
        {
            IsSceneReady = false;
            var old = page;
            page = null;
            if (old != null)
            {
                Children.Remove(old.Element);
                old.Dispose();
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            StopWaitingForDisplay();
            ResetPage();
        }

        private interface IPixiPage : IDisposable
        {
            FrameworkElement Element { get; }
            Task Start();
            void Send(string json);
        }

        // Auxiliary assembly types are isolated here so the guide can start before
        // the offline SDK is resolved, and remains usable if no Edge runtime is installed.
        private sealed class BrowserPage : IPixiPage
        {
            private const string Origin = "https://saitri.local/";
            private const string Home = Origin + "index.html";
            private readonly WebView2CompositionControl view;
            private readonly Action ready;
            private readonly Action<string> failure;
            private static bool loaderConfigured;
            private bool closed;

            internal BrowserPage(Action ready, Action<string> failure)
            {
                this.ready = ready;
                this.failure = failure;
                view = new WebView2CompositionControl {
                    DefaultBackgroundColor = Color.Transparent, IsHitTestVisible = false,
                    Focusable = false, IsTabStop = false, AllowExternalDrop = false
                };
                Element.Opacity = 0;
                KeyboardNavigation.SetTabNavigation(view, KeyboardNavigationMode.None);
            }

            public FrameworkElement Element { get { return view; } }

            public async Task Start()
            {
                var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AtriShortcutGuide", "PixiBrowser");
                if (!loaderConfigured)
                {
                    CoreWebView2Environment.SetLoaderDllFolderPath(PixiRuntime.DirectoryPath);
                    loaderConfigured = true;
                }
                var env = await CoreWebView2Environment.CreateAsync(null, userData);
                if (closed) return;
                await view.EnsureCoreWebView2Async(env);
                if (closed) return;
                var core = view.CoreWebView2;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreDefaultScriptDialogsEnabled = false;
                core.PermissionRequested += delegate(object s, CoreWebView2PermissionRequestedEventArgs e) { e.State = CoreWebView2PermissionState.Deny; };
                core.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; };
                core.DownloadStarting += delegate(object s, CoreWebView2DownloadStartingEventArgs e) { e.Cancel = true; };
                core.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e) { e.Cancel = e.Uri != Home; };
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += ServeAsset;
                core.ProcessFailed += delegate { NotifyFailure("WebView2 renderer stopped"); };
                core.WebMessageReceived += delegate(object s, CoreWebView2WebMessageReceivedEventArgs e) {
                    if (closed || e.Source != Home) return;
                    string message = e.WebMessageAsJson;
                    if (message == "\"ready\"") ready();
                    else if (message == "\"unavailable\"") NotifyFailure("PixiJS scene initialization failed");
                };
                core.NavigationCompleted += delegate(object s, CoreWebView2NavigationCompletedEventArgs e) {
                    if (!e.IsSuccess) NotifyFailure("WebView2 navigation: " + e.WebErrorStatus);
                };
                core.Navigate(Home);
            }

            private void NotifyFailure(string message)
            {
                if (!closed)
                    view.Dispatcher.BeginInvoke(new Action(delegate { if (!closed) failure(message); }));
            }

            private void ServeAsset(object sender, CoreWebView2WebResourceRequestedEventArgs e)
            {
                string url = e.Request.Uri;
                Stream source = null;
                string mime = "text/plain";
                if (url.StartsWith(Origin, StringComparison.Ordinal) && e.Request.Method == "GET")
                {
                    string path = url.Substring(Origin.Length);
                    if (path == "index.html") mime = "text/html; charset=utf-8";
                    else if (path.EndsWith(".js", StringComparison.Ordinal)) mime = "application/javascript; charset=utf-8";
                    else if (path.EndsWith(".css", StringComparison.Ordinal)) mime = "text/css; charset=utf-8";
                    if (mime != "text/plain" && path.IndexOfAny(new char[] { '/', '\\', '?', '#' }) < 0)
                        source = typeof(PixiSurface).Assembly.GetManifestResourceStream("AtriKeys.pixi." + path);
                }
                string headers = "Content-Type: " + mime + "\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store";
                e.Response = view.CoreWebView2.Environment.CreateWebResourceResponse(source,
                    source == null ? 404 : 200, source == null ? "Not Found" : "OK", headers);
            }

            public void Send(string json) { view.CoreWebView2.PostWebMessageAsJson(json); }

            public void Dispose()
            {
                if (closed) return;
                closed = true;
                view.Dispose();
            }
        }

        private static class PixiRuntime
        {
            private static readonly object Gate = new object();
            private static bool installed;
            internal static string DirectoryPath { get; private set; }
            internal static void Prepare()
            {
                lock (Gate)
                {
                    if (installed) return;
                    string arch = Environment.Is64BitProcess
                        ? (String.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64",
                            StringComparison.OrdinalIgnoreCase) ? "arm64" : "x64") : "x86";
                    DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "AtriShortcutGuide", "WebView2SDK", BuildInfo.WebView2Version + "-" + arch);
                    Directory.CreateDirectory(DirectoryPath);
                    foreach (var name in new[] { "Microsoft.Web.WebView2.Core", "Microsoft.Web.WebView2.Wpf" })
                        Materialize("AtriKeys.sdk." + name + ".dll", name + ".dll");
                    Materialize("AtriKeys.sdk." + arch + ".WebView2Loader.dll", "WebView2Loader.dll");
                    AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                    installed = true;
                }
            }

            private static Assembly Resolve(object sender, ResolveEventArgs args)
            {
                var name = new AssemblyName(args.Name).Name;
                if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.Wpf") return null;
                return Assembly.LoadFrom(Path.Combine(DirectoryPath, name + ".dll"));
            }

            private static void Materialize(string resourceName, string fileName)
            {
                string output = Path.Combine(DirectoryPath, fileName);
                if (File.Exists(output)) return;
                using (Stream source = typeof(PixiSurface).Assembly.GetManifestResourceStream(resourceName))
                {
                    if (source == null) throw new FileNotFoundException(resourceName);
                    string temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            source.CopyTo(stream);
                        File.Move(temporary, output);
                    }
                    finally { if (File.Exists(temporary)) File.Delete(temporary); }
                }
            }
        }
    }
}
