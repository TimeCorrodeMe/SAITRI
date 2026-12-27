using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace AtriKeys
{
    internal static class BrushSwitch
    {
        private static int reserved;
        internal static bool Busy { get { return Volatile.Read(ref reserved)!=0; } }
        internal static bool TryReserve() { return Interlocked.CompareExchange(ref reserved,1,0)==0; }
        internal static void Release() { Interlocked.Exchange(ref reserved,0); }

        internal static async Task<string> UseAsync(SaiProfile profile,SaiTool tool,Func<bool> canvas=null)
        {
            if(profile==null||tool==null||!tool.IsBrush||!profile.Brushes.Contains(tool))
                return "这支笔已不在当前画笔库中。";
            if(!TryReserve())return "正在切换画笔或采集样张，请稍后再试。";
            try
            {
                string result=await Task.Run(()=>Apply(profile,tool,canvas));
                if(result.Length==0)BrushShelf.Record(profile,tool);
                return result;
            }
            catch(Exception ex) { return "未能完成选笔。"+ex.GetBaseException().Message; }
            finally { Release(); }
        }

        private static bool CanContinue(IntPtr target)
        {
            IntPtr active=GetForegroundWindow();
            uint pid;
            GetWindowThreadProcessId(active,out pid);
            if(active!=target&&pid!=GetCurrentProcessId())return false;
            return (GetAsyncKeyState(1)&0x8000)==0 && (GetAsyncKeyState(2)&0x8000)==0;
        }

        private static string Apply(SaiProfile profile,SaiTool tool,Func<bool> canvas)
        {
            var processes=Process.GetProcessesByName("sai2");
            IntPtr target;
            try
            {
                if(processes.Length!=1)return processes.Length==0?"请先打开 SAI2 和普通图层的画布。":"请只保留一个 SAI2 窗口。";
                target=processes[0].MainWindowHandle;
            }
            finally { foreach(var process in processes)process.Dispose(); }
            if(!BrushBatch.Matches(profile))return "请核对画笔库。当前库与 SAI2 已保存的配置不一致或存在多份配置。";
            if(target==IntPtr.Zero||!CanContinue(target)||canvas!=null&&!canvas())return "窗口已切换或仍在落笔，本次选笔已取消。";
            if(canvas==null&&IsIconic(target))
            {
                ShowWindowAsync(target,9);
                for(int i=0;i<30&&IsIconic(target);i++)Thread.Sleep(20);
            }
            using(var grid=SaiGrid.Open(profile))
            {
                if(!grid.Ready)return grid.Error;
                if(grid.MainWindow!=target||!CanContinue(target)||canvas!=null&&!canvas()||profile.HasChanged())return "窗口或画笔库已变化，请重新选笔。";
                if(!grid.Select(tool,canvas)||!CanContinue(target)||!grid.IsSelected(tool))
                {
                    string error=grid.Error??"未能核对选笔结果。";
                    return grid.Restore()?error:error+" 请核对 SAI2 当前画笔。";
                }
                if(canvas==null&&target!=GetForegroundWindow()&&SetForegroundWindow(target))
                    for(int frame=0;frame<10&&target!=GetForegroundWindow();frame++)Thread.Sleep(15);
                if(target!=GetForegroundWindow()||!CanContinue(target)||!grid.CommitSelection(tool))
                    return grid.Restore()?"切换已取消，请回到 SAI2 后再试。":"请核对 SAI2 当前画笔。";
            }
            return "";
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window,int cmd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window,out uint processId);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
    }
}
