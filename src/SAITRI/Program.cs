using System;
using System.Reflection;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Windows;

[assembly: AssemblyTitle("SAITRI")]
[assembly: AssemblyDescription("SAITRI · 画笔工作台与快捷键手册")]
[assembly: AssemblyProduct("SAITRI")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace AtriKeys
{
    internal static class Program
    {
        internal static bool IsPreview { get; private set; }
        internal static ReleaseInstall Update;

        [STAThread]
        private static void Main(string[] args)
        {
            try
            {
                IsPreview = Array.IndexOf(args, "--preview") >= 0;
                bool background = Array.IndexOf(args, "--background") >= 0;
                string launch=null;
                using (var session = new SessionInstance())
                {
                    if (!session.TryStart(IsPreview, background)) return;
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    var window = new GuideWindow();
                    app.MainWindow = window;
                    using (var host = new NativeHost(window, session))
                    {
                        host.Start();
                        if (background) host.WarmWhileHidden();
                        else if (IsPreview) host.ShowStudio();
                        else
                        {
                            host.ShowPanel();
                            window.PlayIntro();
                        }
                        app.Run();
                    }
                    if(Update!=null)
                    {
                        try { launch=Update.Apply(); }
                        catch(Exception ex)
                        {
                            Update.Discard();
                            MessageBox.Show("未能完成更新。"+ex.GetBaseException().Message,"SAITRI",
                                MessageBoxButton.OK,MessageBoxImage.Warning);
                        }
                    }
                }
                if(launch!=null)
                    Process.Start(new ProcessStartInfo(launch){WorkingDirectory=Path.GetDirectoryName(launch),UseShellExecute=true});
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.GetBaseException().Message, "SAITRI", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
