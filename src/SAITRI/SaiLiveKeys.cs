using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace AtriKeys
{
    // Registrations exist only while the same SAI2 canvas is in the foreground.
    // WM_HOTKEY is rechecked at dispatch; a queued message cannot target a
    // newly focused window, a settings dialog or another drawing application.
    internal sealed class SaiLiveKeys : IDisposable
    {
        internal const uint CommandTag = 0x53415452;
        private readonly Func<IntPtr> canvas;
        private readonly Action<int> count;
        private readonly Func<int,int,bool> register;
        private readonly Action<int> unregister;
        private readonly Func<int,bool> down;
        private readonly Func<int[],bool> send;
        private readonly Dictionary<int,SaiKeyBinding> registered = new Dictionary<int,SaiKeyBinding>();
        private readonly List<SaiKeyBinding> requested = new List<SaiKeyBinding>();
        private IntPtr window;
        private int nextId = 100;
        private volatile int generation;
        private bool sending;
        // Keep the last successful canvas registration for the editor.
        // Leaving the canvas releases the actual hotkeys immediately.
        private static readonly HashSet<SaiKeyBinding> accepted = new HashSet<SaiKeyBinding>();
        internal static bool WasRegistered(SaiKeyBinding item){return accepted.Contains(item)&&!issues.ContainsKey(item);}
        private static readonly Dictionary<SaiKeyBinding,string> issues = new Dictionary<SaiKeyBinding,string>();

        internal SaiLiveKeys(IntPtr receiver,Func<IntPtr> canvas,Action<int> count)
            : this(canvas,count,(id,chord) => RegisterHotKey(receiver,id,0x4000 | Modifiers(chord),(uint)(chord & 255)),
                id => UnregisterHotKey(receiver,id),key => GetAsyncKeyState(key) < 0,SendChord) {}

        internal SaiLiveKeys(Func<IntPtr> canvas,Action<int> count,Func<int,int,bool> register,
            Action<int> unregister,Func<int,bool> down,Func<int[],bool> send)
        {
            this.canvas = canvas;
            this.count = count;
            this.register = register;
            this.unregister = unregister;
            this.down = down;
            this.send = send;
            GuideData.CatalogChanged += Reload;
            Reload();
        }

        internal static string Issue(SaiKeyBinding item)
        {
            string text;
            return item != null && issues.TryGetValue(item,out text) ? text : null;
        }

        private void Reload()
        {
            Release();
            requested.Clear();
            accepted.ExceptWith(issues.Keys);
            issues.Clear();
            if (DrawingApps.IsSai && ProfileSync.Linked && !Program.IsPreview)
                requested.AddRange(SaiKeySync.Active(ProfileSync.Current));
            accepted.IntersectWith(requested);
            Update();
        }

        internal static uint Modifiers(int chord)
        {
            return (uint)(((chord & 0x10000) != 0 ? 2 : 0) | ((chord & 0x20000) != 0 ? 1 : 0) |
                ((chord & 0x40000) != 0 ? 4 : 0));
        }

        internal void Update()
        {
            IntPtr next = requested.Count == 0 || !DrawingApps.IsSai || ProfileSync.SyncError != null ?
                IntPtr.Zero : canvas();
            if (next == window) return;
            Release();
            window = next;
            if (next == IntPtr.Zero) return;
            foreach (var binding in requested)
            {
                if (++nextId >= 0xbfff) nextId = 100;
                if (register(nextId,binding.After))
                {
                    registered[nextId] = binding;
                    accepted.Add(binding);
                    issues.Remove(binding);
                }
                else issues[binding] = "上次在画布上注册失败，键位可能被其他程序占用。";
            }
            // Do not activate half a swap if Windows refused the other key.
            var waiting = SaiKeySync.Waiting;
            if (waiting != null && requested.Any(m => m.Pending && issues.ContainsKey(m)))
            {
                foreach (var pair in registered.Where(p => p.Value.Pending).ToArray())
                {
                    unregister(pair.Key);
                    registered.Remove(pair.Key);
                    issues[pair.Value] = "同组按键被占用，本组临时切换已暂停。";
                }
            }
        }

        internal bool Claims(int chord)
        {
            foreach (var item in registered.Values) if (item.After == chord) return true;
            return false;
        }

        internal bool Dispatch(int id,IntPtr param)
        {
            SaiKeyBinding binding;
            if (!registered.TryGetValue(id,out binding)) return false;
            int packed = unchecked((int)param.ToInt64());
            if (((packed >> 16) & 0xffff) == (binding.After & 255) &&
                (packed & 15) == Modifiers(binding.After) && !sending)
                Trigger(binding);
            return true;
        }

        private bool Focused(IntPtr target, int token)
        {
            return token == generation && DrawingApps.IsSai && target != IntPtr.Zero &&
                !down(1) && !down(2) && !down(4) && !down(0x5b) && !down(0x5c) && canvas() == target;
        }

        private async void Trigger(SaiKeyBinding binding)
        {
            IntPtr target = window;
            int token = generation;
            if (!Focused(target,token)) return;
            sending = true;
            bool ok = false;
            try
            {
                if (binding.Id == 0)
                {
                    // Wait for extra physical modifiers to lift. Never synthesize
                    // the release of a key the artist is actually holding.
                    for (int i = 0; i < 50 && Focused(target,token); i++)
                    {
                        int held = (down(0x11) ? 0x10000 : 0) | (down(0x12) ? 0x20000 : 0) | (down(0x10) ? 0x40000 : 0);
                        int[] keys = CommandKeys(binding.Before,held);
                        if (keys != null && !down(binding.Before & 255))
                        {
                            if (Focused(target,token)) ok = send(keys);
                            break;
                        }
                        await Task.Delay(15);
                    }
                }
                else if (BrushSwitch.TryReserve())
                {
                    var profile = ProfileSync.Current;
                    try
                    {
                        ok = await Task.Run(delegate {
                            if (profile == null || !Focused(target,token) || !BrushBatch.Matches(profile)) return false;
                            using (var grid = SaiGrid.Open(profile))
                                return grid.MainWindow == target && grid.SelectShortcut(binding.Id,() => Focused(target,token));
                        });
                    }
                    finally { BrushSwitch.Release(); }
                }
                if (ok)
                {
                    issues.Remove(binding);
                    if (token == generation) count(binding.After);
                }
                else if (Focused(target,token)) issues[binding] = binding.Id == 0 ?
                    "命令未发出，请松开其他按键，确认两个程序以相同权限运行。" :
                    "未能核对工具，请显示普通图层工具面板并确认只打开了一份 SAI2。";
            }
            catch (Exception) { issues[binding] = "画布状态变化，本次操作已取消。"; }
            finally { sending = false; }
        }

        // Positive numbers press, negative numbers release. Only one chord can
        // be assigned per command. No sequences, text or arbitrary macros.
        internal static int[] CommandKeys(int chord,int held)
        {
            if (SaiKeyBinding.Reserved(chord) || (held & ~chord) != 0) return null;
            var keys = new List<int>();
            int extra = (chord & ~held);
            if ((extra & 0x10000) != 0) keys.Add(0x11);
            if ((extra & 0x20000) != 0) keys.Add(0x12);
            if ((extra & 0x40000) != 0) keys.Add(0x10);
            keys.Add(chord & 255);
            return keys.Concat(keys.AsEnumerable().Reverse().Select(key => -key)).ToArray();
        }

        private static bool SendChord(int[] keys)
        {
            var events = keys.Select(KeyboardEvent).ToArray();
            return SendInput((uint)events.Length,events,Marshal.SizeOf(typeof(Input))) == events.Length;
        }

        private static Input KeyboardEvent(int key)
        {
            int code = Math.Abs(key);
            bool extended = (code >= 0x21 && code <= 0x28) || code == 0x2d || code == 0x2e || code == 0x6f;
            return new Input { Type = 1, Data = new Events { Keyboard = new Keyboard {
                Key = (ushort)code, Flags = (extended ? 1u : 0u) | (key < 0 ? 2u : 0u), Extra = new UIntPtr(CommandTag) } } };
        }

        private void Release()
        {
            generation++;
            foreach (int id in registered.Keys) unregister(id);
            registered.Clear();
            window = IntPtr.Zero;
        }
        public void Dispose()
        {
            GuideData.CatalogChanged -= Reload;
            Release();
            requested.Clear();
            issues.Clear();accepted.Clear();
        }

        [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public Events Data; }
        [StructLayout(LayoutKind.Explicit)] private struct Events
        {
            [FieldOffset(0)] public Keyboard Keyboard;
            [FieldOffset(0)] public Mouse Mouse;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Keyboard
        {
            public ushort Key, Scan;
            public uint Flags, Time;
            public UIntPtr Extra;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Mouse
        {
            public int X, Y;
            public uint Data, Flags, Time;
            public UIntPtr Extra;
        }
        [DllImport("user32.dll")] private static extern uint SendInput(uint count,Input[] events,int size);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    }
}
