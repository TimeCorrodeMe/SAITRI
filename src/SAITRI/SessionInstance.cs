using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AtriKeys
{
    // The desktop session owns a single host across versions, directories and modes.
    // Retain the original installed application's mutex and activation signal.
    internal sealed class SessionInstance : IDisposable
    {
        private readonly string name;
        internal readonly string HostWindowName;
        private readonly Mutex mutex;
        private readonly EventWaitHandle show, studio;
        private bool owner;

        internal SessionInstance(string name = @"Local\AtriKeys.Sai2.Helper.v1",
            string hostWindowName = "AtriKeys.Sai2.HotkeyWindow.v1")
        {
            this.name = name;
            HostWindowName = hostWindowName;
            // Queue even a launch that arrives before the WPF dispatcher starts.
            show = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Show");
            studio = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Studio");
            mutex = new Mutex(false, name + ".Mutex");
        }

        internal WaitHandle ShowSignal { get { return show; } }
        internal bool TakeStudioRequest() { return studio.WaitOne(0); }

        internal bool TryStart(bool preview, bool background)
        {
            try { owner = mutex.WaitOne(0); }
            catch (AbandonedMutexException) { owner = true; }
            if (owner) return !HasLegacyPreview(background);
            if (!background)
            {
                if (preview) studio.Set();
                Activate(FindWindow(null, HostWindowName), show);
            }
            return false;
        }

        // Older previews used a per-build suffix on both the hidden host and its
        // event. Ask an existing one to show itself without closing its editor.
        private bool HasLegacyPreview(bool background)
        {
            string prefix = HostWindowName + ".Preview.";
            var title = new StringBuilder(256);
            bool found = false;
            EnumWindows(delegate(IntPtr hwnd, IntPtr data)
            {
                if (IsWindowVisible(hwnd) || GetWindowText(hwnd, title, title.Capacity) <= prefix.Length) return true;
                string caption = title.ToString();
                if (!caption.StartsWith(prefix, StringComparison.Ordinal)) return true;
                EventWaitHandle signal;
                if (!EventWaitHandle.TryOpenExisting(name + caption.Substring(HostWindowName.Length) + ".Show", out signal))
                    return true;
                using (signal)
                {
                    if (!background) Activate(hwnd, signal);
                }
                found = true;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        private static void Activate(IntPtr hwnd, EventWaitHandle signal)
        {
            uint processId;
            if (hwnd != IntPtr.Zero && GetWindowThreadProcessId(hwnd, out processId) != 0)
                AllowSetForegroundWindow(processId);
            signal.Set();
        }

        public void Dispose()
        {
            if (owner) mutex.ReleaseMutex();
            mutex.Dispose();
            studio.Dispose();
            show.Dispose();
        }

        private delegate bool EnumProc(IntPtr hwnd, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder title, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string windowName);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint processId);
    }
}
