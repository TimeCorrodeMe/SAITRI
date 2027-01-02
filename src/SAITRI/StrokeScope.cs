using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace AtriKeys
{
    internal sealed partial class SaiShortcutInput
    {
        private volatile int actionEpoch;

        // Track a single drawing surface. A SAI tool button, scroll bar or
        // navigator in the same foreground frame must not consume the stroke.
        internal sealed class StrokeScope : IDisposable
        {
            private readonly SaiShortcutInput input;
            private readonly IntPtr root,view;
            private readonly uint thread,process;
            private readonly int epoch;
            private readonly bool ps;
            private readonly string document;
            private readonly WindowEvent callback;
            private IntPtr hook;
            private volatile bool stopped;
            private readonly OrbitContact contact=new OrbitContact();

            internal StrokeScope(SaiShortcutInput owner,Point origin)
            {
                input=owner;root=owner.drawingWindow;thread=owner.drawingThread;
                process=owner.drawingProcess;epoch=owner.actionEpoch;ps=DrawingApps.IsPhotoshop;
                view=ps?owner.photoshopCanvas:WindowFromPoint(origin);
                if(view==IntPtr.Zero||root==IntPtr.Zero||thread==0||process==0||
                    !ps&&!SaiSurface(view,root))throw new InvalidOperationException("请把笔移到画布内再借笔。");
                if(!ps)document=Document(root);
                callback=CaptureChanged;
            }

            private static string Document(IntPtr window)
            {
                var title=new StringBuilder(1024);
                return GetWindowText(window,title,title.Capacity)<=0?null:SaiGrid.DocumentTitle(title.ToString());
            }

            private static bool SaiSurface(IntPtr handle,IntPtr frame)
            {
                Rectangle size;
                if(!IsChild(frame,handle)||!HasClass(handle,"sflChildWindow")||
                    !GetClientRect(handle,out size)||size.Width<160||size.Height<120)return false;
                for(var item=handle;item!=IntPtr.Zero&&item!=frame;item=GetParent(item))
                    if(GetDlgCtrlID(item)==131539)return false;
                return true;
            }

            internal bool Active
            {
                get
                {
                    if(stopped||epoch!=input.actionEpoch||root!=input.drawingWindow||root!=GetForegroundWindow()||
                        !IsWindowVisible(view)||!IsWindowEnabled(root)||!input.HasDrawingFocus())return false;
                    if(ps)return DrawingApps.IsPhotoshop&&view==input.photoshopCanvas;
                    return DrawingApps.IsSai&&document!=null&&IsChild(root,view)&&document==Document(root);
                }
            }

            internal void Arm()
            {
                // Events are confined to the painter's UI thread and are
                // removed when this single loan ends, including on shutdown.
                hook=SetWinEventHook(8,9,IntPtr.Zero,callback,process,thread,0);
            }

            private void CaptureChanged(IntPtr id,uint kind,IntPtr hwnd,int obj,int child,uint source,uint time)
            {
                if(stopped||id!=hook||id==IntPtr.Zero)return;
                if(kind==8&&!OnSurface(hwnd))
                {
                    // Returning to the original tool uses SAI's own tabs and
                    // grid. Their brief capture is not a second canvas press.
                    int idOfControl=GetDlgCtrlID(hwnd);
                    if(!ps&&contact.State==OrbitContact.Phase.Return&&
                        (idOfControl==131684||idOfControl==131686)&&IsChild(root,hwnd))return;
                    stopped=true;return;
                }
                contact.Edge(kind==8);
                if(contact.State==OrbitContact.Phase.Cancel)stopped=true;
            }

            private bool OnSurface(IntPtr handle)
            {
                return handle==view||handle!=IntPtr.Zero&&IsChild(view,handle);
            }

            internal OrbitContact.Phase Sample(Point point,bool pressed,bool cancel)
            {
                var info=new ThreadInfo{Size=ThreadInfoSize};
                if(cancel||!Active||!GetGUIThreadInfo(thread,ref info)||info.Caret!=IntPtr.Zero||
                    info.Menu!=IntPtr.Zero||info.MoveSize!=IntPtr.Zero||
                    info.Capture!=IntPtr.Zero&&!OnSurface(info.Capture))return OrbitContact.Phase.Cancel;
                bool drawing=info.Capture!=IntPtr.Zero;
                return contact.Read(true,pressed,drawing,
                    drawing||!pressed||OnSurface(WindowFromPoint(point)));
            }

            internal bool Ready
            {
                get
                {
                    return Active&&input.PickerCanvas==(ps?view:root)&&
                        GetAsyncKeyState(4)>=0&&GetAsyncKeyState(32)>=0&&
                        GetAsyncKeyState(1)>=0&&GetAsyncKeyState(2)>=0&&GetAsyncKeyState(27)>=0;
                }
            }

            public void Dispose()
            {
                stopped=true;
                if(hook!=IntPtr.Zero){UnhookWinEvent(hook);hook=IntPtr.Zero;}
            }

            [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point pt);
            [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr hwnd);
            [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd,out Rectangle rect);
            [DllImport("user32.dll",CharSet=CharSet.Unicode)]
            private static extern int GetWindowText(IntPtr hwnd,StringBuilder title,int length);
        }
    }
}
