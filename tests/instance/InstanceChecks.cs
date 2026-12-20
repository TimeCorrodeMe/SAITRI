using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Interop;
using AtriKeys;

// Exercise the production gate without starting the app, tray or real host.
// Give each run its own kernel objects and hidden window title.
internal static class InstanceChecks
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }

    private static void Launch(string id, string option)
    {
        var copy = Path.GetFullPath(@"second\InstanceChecks.exe");
        using (var child = Process.Start(new ProcessStartInfo(copy, id + " " + option) {
            WorkingDirectory = Path.GetDirectoryName(copy), UseShellExecute = false, CreateNoWindow = true
        }))
        {
            if (!child.WaitForExit(10000) || child.ExitCode != 0)
                throw new InvalidOperationException("Second copy was not redirected: " + option);
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string id = args.Length == 0 ? Guid.NewGuid().ToString("N") : args[0];
        string name = @"Local\SAITRI.Tests." + id;
        string title = "SAITRI.Tests.Host." + id;
        using (var gate = new SessionInstance(name, title))
        {
            if (args.Length > 0)
                return gate.TryStart(args[1] == "--preview", args[1] == "--background") ? 1 : 0;

            Check(gate.TryStart(false, true), "first background host owns the session");
            Launch(id, "--background");
            Check(!gate.ShowSignal.WaitOne(0), "a second background launch stays silent");
            Launch(id, "--preview");
            Check(gate.ShowSignal.WaitOne(0) && gate.TakeStudioRequest(), "a preview from another directory requests the studio before startup completes");
            Launch(id, "normal");
            Check(gate.ShowSignal.WaitOne(0) && !gate.TakeStudioRequest(), "a normal launch reuses the current view");
        }
        using (var gate = new SessionInstance(name, title))
        {
            Check(gate.TryStart(true, false), "a preview can start after the original host exits");
            Launch(id, "normal");
            Check(gate.ShowSignal.WaitOne(0), "a normal launch reuses an active preview");
        }

        const string suffix = ".Preview.3.0.0+dev.test";
        using (var legacy = new EventWaitHandle(false, EventResetMode.AutoReset, name + suffix + ".Show"))
        using (var host = new HwndSource(new HwndSourceParameters(title + suffix) {
            WindowStyle = unchecked((int)0x80000000), Width = 0, Height = 0
        }))
        {
            Launch(id, "--background");
            Check(!legacy.WaitOne(0), "a background launch respects a legacy preview");
            Launch(id, "--preview");
            Check(legacy.WaitOne(0), "a legacy preview receives its original activation signal");
        }
        return 0;
    }
}
