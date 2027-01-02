using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class SaiShortcutInput : IDisposable
    {
        private const uint ForegroundEvent = 3;
        private const uint ObjectCreate = 0x8000, ObjectFocus = 0x8005;
        private const int CaretObject = -8;
        private const int WmInput = 0x00FF;
        private const uint InputSink = 0x100;
        private const uint Remove = 1;
        private const uint ReadInput = 0x10000003;
        private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(InputHeader));
        private static readonly uint PacketSize = (uint)Marshal.SizeOf(typeof(KeyboardPacket));
        private static readonly uint BufferSize = (uint)Marshal.SizeOf(typeof(InputBuffer));
        private static readonly uint DeviceSize = (uint)Marshal.SizeOf(typeof(RawDevice));
        private static readonly uint ThreadInfoSize = (uint)Marshal.SizeOf(typeof(ThreadInfo));

        private readonly IntPtr receiver;
        private readonly Func<int, string> matchChord;
        private readonly Action<string> record;
        private readonly PhotoshopCommands photoshop;
        private readonly WindowEvent foregroundCallback, focusCallback;
        private readonly bool[] held = new bool[256];
        private IntPtr eventHook, focusHook, drawingWindow, photoshopCanvas;
        private uint drawingThread, drawingProcess;
        private int activatedAt;
        private bool registered, drawingFocus;
        internal static bool CanTrack { get { return DrawingApps.IsSai || DrawingApps.IsPhotoshop; } }
        internal bool Available { get; private set; }
        internal event Action DrawingChanged;
        internal IntPtr DrawingWindow
        {
            get { return DrawingApps.IsSai && drawingWindow != IntPtr.Zero && drawingWindow == GetForegroundWindow() &&
                HasDrawingFocus() ? drawingWindow : IntPtr.Zero; }
        }

        // A Photoshop frame can host several tabs. Remember the drawing
        // surface as well as the foreground frame for the entire gesture.
        internal IntPtr PickerCanvas
        {
            get
            {
                if(DrawingApps.IsSai)return ShortcutWindow;
                return DrawingApps.IsPhotoshop && registered && photoshopCanvas!=IntPtr.Zero &&
                    drawingWindow==GetForegroundWindow()&&HasDrawingFocus()?photoshopCanvas:IntPtr.Zero;
            }
        }
        internal uint PickerProcess {get{return drawingProcess;}}
        internal bool WatchingPainter { get {return drawingWindow!=IntPtr.Zero&&drawingWindow==GetForegroundWindow();} }
        internal Func<bool> CheckPhotoshopCanvas(IntPtr canvas)
        {
            var root=drawingWindow;var thread=drawingThread;var process=drawingProcess;
            return ()=>DrawingApps.IsPhotoshop && canvas!=IntPtr.Zero && root==GetForegroundWindow() &&
                PhotoshopCanvas(root,thread,process)==canvas && GetAsyncKeyState(1)>=0 && GetAsyncKeyState(2)>=0 &&
                GetAsyncKeyState(27)>=0;
        }

        internal IntPtr ShortcutWindow
        {
            get
            {
                IntPtr target = DrawingWindow;
                if (target == IntPtr.Zero || !IsWindowVisible(target) || !IsWindowEnabled(target) ||
                    !BrushPicker.HasDocument(target)) return IntPtr.Zero;
                var info = new ThreadInfo { Size = ThreadInfoSize };
                return GetGUIThreadInfo(drawingThread,ref info) && info.Active == target && info.Flags == 0 &&
                    info.Focus != IntPtr.Zero && info.Capture == IntPtr.Zero && info.Menu == IntPtr.Zero &&
                    info.MoveSize == IntPtr.Zero && info.Caret == IntPtr.Zero && GetForegroundWindow() == target ?
                    target : IntPtr.Zero;
            }
        }

        private void NotifyDrawingChanged()
        {
            var notify = DrawingChanged;
            if (notify != null) notify();
        }

        internal SaiShortcutInput(IntPtr hwnd, Func<int, string> matchChord, Action<string> record)
        {
            receiver = hwnd;
            this.matchChord = matchChord;
            this.record = record;
            photoshop = new PhotoshopCommands(delegate {
                return DrawingApps.IsPhotoshop && CanTrack && registered && drawingWindow!=IntPtr.Zero &&
                    drawingWindow==GetForegroundWindow() && HasDrawingFocus();
            },PsBridge.DrawingAsync,record);
            foregroundCallback = OnForeground;
            focusCallback = OnFocus;
            DrawingApps.Changed += ActivateApp;
            ActivateApp();
        }

        private void ActivateApp()
        {
            StopWatching();
            // Foreground notifications contain no keystrokes. Unsupported profiles
            // do not even subscribe to these notifications.
            if (CanTrack)
                eventHook = SetWinEventHook(ForegroundEvent, ForegroundEvent, IntPtr.Zero, foregroundCallback, 0, 0, 0);
            Available = eventHook != IntPtr.Zero;
            if (Available) SetForeground(GetForegroundWindow(), Environment.TickCount);
            NotifyDrawingChanged();
        }

        private void OnForeground(IntPtr hook, uint kind, IntPtr hwnd, int objectId, int childId, uint thread, uint time)
        {
            if (hook!=eventHook || eventHook == IntPtr.Zero || !CanTrack) return;
            // Old notifications can arrive after another application has already gained focus.
            SetForeground(hwnd == GetForegroundWindow() ? hwnd : IntPtr.Zero, unchecked((int)time));
            NotifyDrawingChanged();
        }

        private void SetForeground(IntPtr hwnd, int since)
        {
            if (hwnd == drawingWindow && (hwnd != IntPtr.Zero || !registered)) return;
            StopReceiving();
            if (hwnd == IntPtr.Zero || !IsDrawingWindow(hwnd, out drawingThread, out drawingProcess)) return;
            drawingWindow = hwnd;
            activatedAt = since;
            focusHook = SetWinEventHook(ObjectCreate, ObjectFocus, IntPtr.Zero, focusCallback, drawingProcess, drawingThread, 0);
            if (DrawingApps.IsPhotoshop)
            {
                if (focusHook == IntPtr.Zero) { Available=false; return; }
                UpdatePhotoshopFocus(since);
                return;
            }
            drawingFocus = HasDrawingFocus();
            if (CanTrack && drawingFocus) SeedHeldKeys();
            registered = CanTrack && RegisterKeyboard(InputSink, receiver);
            Available = registered;
        }

        private void OnFocus(IntPtr hook, uint kind, IntPtr hwnd, int objectId, int childId, uint thread, uint time)
        {
            if (hook != focusHook || drawingWindow == IntPtr.Zero || GetForegroundWindow() != drawingWindow) return;
            if (kind != ObjectFocus && objectId != CaretObject) return;
            if (DrawingApps.IsPhotoshop)
            {
                UpdatePhotoshopFocus(unchecked((int)time));
                return;
            }
            bool drawing = HasDrawingFocus();
            if (drawingFocus == drawing) return;
            if (drawing && CanTrack && registered) SeedHeldKeys();
            else Array.Clear(held, 0, held.Length);
            drawingFocus = drawing;
            NotifyDrawingChanged();
        }

        private static bool IsDrawingWindow(IntPtr hwnd, out uint thread, out uint processId)
        {
            thread = GetWindowThreadProcessId(hwnd, out processId);
            if (!CanTrack || thread == 0) return false;
            bool floating=DrawingApps.IsPhotoshop && HasClass(hwnd,"OWL.DocumentWindow");
            if (!floating && !HasClass(hwnd,DrawingApps.IsPhotoshop ? "Photoshop" : "sflRootWindow")) return false;
            try
            {
                using (var process = Process.GetProcessById(unchecked((int)processId)))
                    return DrawingApps.MatchesProcess(process.ProcessName)
                        && (floating || process.MainWindowHandle == hwnd);
            }
            catch (ArgumentException) { return false; } // The window or process closed during lookup.
            catch (InvalidOperationException) { return false; }
            catch (Win32Exception) { return false; }
        }

        private static bool HasClass(IntPtr hwnd, string expected)
        {
            var name = new StringBuilder(64);
            return GetClassName(hwnd, name, name.Capacity) > 0 && String.Equals(name.ToString(), expected, StringComparison.Ordinal);
        }

        private bool HasDrawingFocus()
        {
            if (DrawingApps.IsPhotoshop)
                return photoshopCanvas!=IntPtr.Zero && photoshopCanvas==PhotoshopCanvas(drawingWindow,drawingThread,drawingProcess);
            var info = new ThreadInfo { Size = ThreadInfoSize };
            if (!GetGUIThreadInfo(drawingThread, ref info) || info.Active != drawingWindow ||
                info.Focus == IntPtr.Zero || info.Caret != IntPtr.Zero || info.Flags != 0) return false;
            return info.Focus == drawingWindow ||
                (IsChild(drawingWindow, info.Focus) && HasClass(info.Focus, "sflChildWindow"));
        }

        // PSViewC is also used by palettes, the toolbar and the options bar.
        // Only the direct child of OWL.Document is the Photoshop drawing surface.
        // The OWL.Document container itself reports disabled even on a live canvas.
        private static IntPtr PhotoshopCanvas(IntPtr root,uint thread,uint process)
        {
            var info=new ThreadInfo {Size=ThreadInfoSize};
            uint owner;
            if (root==IntPtr.Zero || thread==0 || process==0 || !IsWindowVisible(root) || !IsWindowEnabled(root) ||
                !GetGUIThreadInfo(thread,ref info) || info.Active!=root || info.Flags!=0 || info.Focus==IntPtr.Zero ||
                info.Menu!=IntPtr.Zero || info.MoveSize!=IntPtr.Zero || info.Caret!=IntPtr.Zero ||
                (info.Capture!=IntPtr.Zero && info.Capture!=info.Focus) ||
                GetWindowThreadProcessId(info.Focus,out owner)!=thread || process!=owner ||
                !IsChild(root,info.Focus) || !IsWindowVisible(info.Focus) || !IsWindowEnabled(info.Focus) ||
                !HasClass(info.Focus,"PSViewC") || !HasClass(GetParent(info.Focus),"OWL.Document"))
                return IntPtr.Zero;
            return info.Focus;
        }

        private void UpdatePhotoshopFocus(int since)
        {
            var next=PhotoshopCanvas(drawingWindow,drawingThread,drawingProcess);
            if (next==photoshopCanvas) return;
            unchecked { actionEpoch++; }
            photoshop.Cancel();
            Array.Clear(held,0,held.Length);
            photoshopCanvas=next;
            drawingFocus=next!=IntPtr.Zero;
            if (drawingFocus && CanTrack)
            {
                activatedAt=since;
                SeedHeldKeys();
                if (!registered) registered=RegisterKeyboard(InputSink,receiver);
                Available=registered;
            }
            else if (registered) registered=!RegisterKeyboard(Remove,IntPtr.Zero);
            NotifyDrawingChanged();
        }

        internal void ProcessMessage(int msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg != WmInput || drawingWindow == IntPtr.Zero || !registered || !CanTrack) return;
            // Check the foreground again before reading the packet. A RAWINPUT notification can
            // outlive its registration when the painter switches windows, opens a dialog or types.
            if (GetForegroundWindow() != drawingWindow || unchecked(GetMessageTime() - activatedAt) < 0) return;
            if (!HasDrawingFocus())
            {
                if (DrawingApps.IsPhotoshop)
                {
                    UpdatePhotoshopFocus(GetMessageTime());
                    return;
                }
                bool changed = drawingFocus;
                if (changed) Array.Clear(held, 0, held.Length);
                drawingFocus = false;
                if (changed) NotifyDrawingChanged();
                return;
            }
            if (!drawingFocus)
            {
                SeedModifiers();
                drawingFocus = true;
                NotifyDrawingChanged();
            }
            uint bytes = BufferSize;
            InputBuffer buffer;
            uint read = GetRawInputData(lParam, ReadInput, out buffer, ref bytes, HeaderSize);
            if (read == UInt32.MaxValue || read < PacketSize) return;
            KeyboardPacket packet = buffer.Keyboard;
            if (packet.Header.Type != 1 || packet.Code == 0xFF || packet.Key == 0 || packet.Key >= 255 ||
                packet.Extra == SaiLiveKeys.CommandTag) return;
            ProcessKey(packet.Key, packet.Code, packet.Flags);
        }

        private void ProcessKey(int key, ushort scan, ushort flags)
        {
            // RAWKEYBOARD reports generic Ctrl/Alt/Shift. Keep the sides separate so that
            // releasing one of two pressed modifiers leaves the other active.
            if (key == 0x10) key = scan == 0x36 ? 0xA1 : 0xA0;
            if (key == 0x11) key = (flags & 2) == 0 ? 0xA2 : 0xA3;
            if (key == 0x12) key = (flags & 2) == 0 ? 0xA4 : 0xA5;
            bool down = (flags & 1) == 0;
            if (held[key] == down) return;
            held[key] = down;
            if (!down || (key >= 0xA0 && key <= 0xA5) || key == 0x5B || key == 0x5C) return;
            unchecked { actionEpoch++; }
            int chord = key;
            if (held[0xA2] || held[0xA3]) chord |= 1 << 16;
            if (held[0xA4] || held[0xA5]) chord |= 1 << 17;
            if (held[0xA0] || held[0xA1]) chord |= 1 << 18;
            if (held[0x5B] || held[0x5C]) chord |= 1 << 19;
            string match = matchChord(chord);
            if (match == null) return;
            if (DrawingApps.IsPhotoshop) photoshop.Add(unchecked((int)drawingProcess),match);
            else record(match);
        }

        private void SeedHeldKeys()
        {
            // A key already held while entering the canvas must not become a new shortcut
            // merely because Windows delivers an auto-repeat in the new foreground window.
            for (int key = 8; key < 255; key++) held[key] = GetAsyncKeyState(key) < 0;
        }

        private void SeedModifiers()
        {
            for (int key = 0xA0; key <= 0xA5; key++) held[key] = GetAsyncKeyState(key) < 0;
            held[0x5B] = GetAsyncKeyState(0x5B) < 0;
            held[0x5C] = GetAsyncKeyState(0x5C) < 0;
        }

        private static bool RegisterKeyboard(uint flags, IntPtr target)
        {
            var device = new RawDevice { Page = 1, Usage = 6, Flags = flags, Target = target };
            return RegisterRawInputDevices(ref device, 1, DeviceSize);
        }

        private void StopReceiving()
        {
            unchecked { actionEpoch++; }
            photoshop.Cancel();
            photoshopCanvas=IntPtr.Zero;
            drawingThread=drawingProcess=0;
            drawingWindow = IntPtr.Zero;
            drawingFocus = false;
            if (focusHook != IntPtr.Zero)
            {
                UnhookWinEvent(focusHook);
                focusHook = IntPtr.Zero;
            }
            if (registered) registered = !RegisterKeyboard(Remove, IntPtr.Zero);
            Array.Clear(held, 0, held.Length);
        }

        public void Dispose()
        {
            DrawingApps.Changed -= ActivateApp;
            StopWatching();
        }

        private void StopWatching()
        {
            var hook = eventHook;
            eventHook = IntPtr.Zero;
            if (hook != IntPtr.Zero) UnhookWinEvent(hook);
            StopReceiving();
            Available = false;
        }

        private delegate void WindowEvent(IntPtr hook, uint kind, IntPtr hwnd, int objectId, int childId, uint thread, uint time);
        [StructLayout(LayoutKind.Sequential)]
        private struct RawDevice { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)]
        private struct InputHeader { public uint Type, Size; public IntPtr Device, Param; }
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardPacket
        {
            public InputHeader Header;
            public ushort Code, Flags, Reserved, Key;
            public uint Message, Extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct InputBuffer { public KeyboardPacket Keyboard; public long UnionPadding; }
        [StructLayout(LayoutKind.Sequential)]
        private struct ThreadInfo
        {
            public uint Size, Flags;
            public IntPtr Active, Focus, Capture, Menu, MoveSize, Caret;
            public int Left, Top, Right, Bottom;
        }
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WindowEvent callback, uint processId, uint threadId, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] private static extern bool RegisterRawInputDevices(ref RawDevice devices, uint count, uint size);
        [DllImport("user32.dll")] private static extern uint GetRawInputData(IntPtr handle, uint command, out InputBuffer data, ref uint size, uint headerSize);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint threadId, ref ThreadInfo info);
        [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern int GetMessageTime();
    }

    // One asynchronous, read-only document/tool check per short burst. No key
    // stream or press timings are retained, only totals for known catalog rows.
    internal sealed class PhotoshopCommands
    {
        private readonly Func<bool> focused;
        private readonly Func<int,Task<bool>> drawing;
        private readonly Action<string> record;
        private readonly DispatcherTimer timer;
        private readonly Stopwatch age=new Stopwatch();
        private Dictionary<string,int> next=new Dictionary<string,int>(), checking;
        private int pid, total, version;
        internal PhotoshopCommands(Func<bool> focused,Func<int,Task<bool>> drawing,Action<string> record)
        {
            this.focused=focused;this.drawing=drawing;this.record=record;
            timer=new DispatcherTimer(DispatcherPriority.Background) { Interval=TimeSpan.FromMilliseconds(90) };
            timer.Tick+=Check;
        }
        internal void Cancel()
        {
            version++;
            timer.Stop();
            next.Clear();
            if (checking!=null) checking.Clear();
            total=pid=0;
            age.Reset();
        }
        internal void Add(int processId,string command)
        {
            if (processId<=0 || command==null) return;
            if (pid!=processId || age.ElapsedMilliseconds>750) Cancel();
            if (total>=32) return;
            if (total++==0)
            {
                pid=processId;
                age.Restart();
                if (checking==null) timer.Start();
            }
            int count;
            next.TryGetValue(command,out count);
            next[command]=count+1;
        }
        private async void Check(object sender,EventArgs args)
        {
            timer.Stop();
            if (checking!=null || total==0) return;
            if (!focused() || age.ElapsedMilliseconds>750) { Cancel(); return; }
            int generation=version;
            long elapsed=age.ElapsedMilliseconds;
            var watch=Stopwatch.StartNew();
            checking=next;
            next=new Dictionary<string,int>();
            total=0;
            age.Reset();
            bool verified=false;
            try { verified=await drawing(pid); }
            catch (Exception) { /* A busy or closed Photoshop cannot confirm a shortcut. */ }
            var rows=checking;
            checking=null;
            if (generation==version && verified && elapsed+watch.ElapsedMilliseconds<=750 && focused())
                foreach (var pair in rows)
                    for(int i=0;i<pair.Value;i++) record(pair.Key);
            if (total>0) timer.Start();
        }
    }
}
