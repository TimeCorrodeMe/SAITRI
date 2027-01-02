using System;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace AtriKeys
{
    internal sealed partial class BrushPicker
    {
        private readonly DispatcherTimer contactTimer=new DispatcherTimer(DispatcherPriority.Input)
            {Interval=TimeSpan.FromMilliseconds(10)};
        private SaiShortcutInput.StrokeScope stroke;
        private OrbitBorrow borrowed;
        private bool borrowedLeft;

        // SAI captures the mouse while drawing. Its normal shortcut window
        // becomes unavailable during that capture, even on the same canvas.
        internal bool DrawingStroke {get{return stroke!=null&&stroke.Active;}}

        private void DropLoan()
        {
            contactTimer.Stop();
            contactTimer.Tick-=CheckStroke;
            if(stroke!=null)stroke.Dispose();
            stroke=null;borrowed=null;
        }

        private bool SafeForTool(SaiShortcutInput.StrokeScope scope)
        {
            return !closed&&scope.Ready&&!Down(1)&&!Down(2)&&!Down(4)&&!Down(27)&&
                !Down(32)&&!Down(91)&&!Down(92)&&Modifiers()==0;
        }

        private async Task StartLoan(OrbitCatalog entry,OrbitBrush choice,bool left)
        {
            switching=true;
            SaiShortcutInput.StrokeScope scope=null;
            try
            {
                if(entry.Profile!=null&&(entry.Profile!=Library()||ProfileSync.Busy)||
                    entry.Photoshop!=null&&PsOrbit.Loaded!=entry.Photoshop)return;
                scope=stroke=new SaiShortcutInput.StrokeScope(input,anchor);
                var loan=await OrbitBorrow.TakeAsync(entry,choice,()=>SafeForTool(scope));
                if(stroke!=scope||closed)return;
                if(!SafeForTool(scope)){Cancel();return;}
                borrowed=loan;borrowedLeft=left;
                scope.Arm();
                contactTimer.Tick+=CheckStroke;contactTimer.Start();
                Signal(null,-1,choice,false,left);
                cue.Borrow(choice.Name,"抬笔返回 · "+OrbitArt.DisplayName(loan.Original,65,11.5,false),false);
                dismiss.Interval=TimeSpan.FromMilliseconds(1150);dismiss.Start();
            }
            catch(OperationCanceledException){if(stroke==scope)Cancel();}
            catch(Exception ex)
            {
                if(stroke!=scope||closed)return;
                if(input.PickerCanvas==IntPtr.Zero){Cancel();return;}
                Notice(ex is InvalidOperationException?ex.Message:"无法核对当前工具，借笔已取消。",1900);
            }
            finally{switching=false;}
        }

        private async void CheckStroke(object sender,EventArgs args)
        {
            var scope=stroke;
            if(scope==null||borrowed==null)return;
            var phase=scope.Sample(pointer(),Down(1),Down(2)||Down(4)||Down(27)||Down(32)||
                Down(91)||Down(92)||Modifiers()!=0);
            if(phase==OrbitContact.Phase.Ready)return;
            if(phase==OrbitContact.Phase.Cancel){Cancel();return;}
            if(IsVisible)Hide();
            dismiss.Stop();
            if(phase==OrbitContact.Phase.Drawing)return;

            var loan=borrowed;
            contactTimer.Stop();
            switching=true;
            try
            {
                bool returned=await Task.Run(()=>loan.Return(()=>SafeForTool(scope)));
                if(stroke!=scope||closed)return;
                bool show=SafeForTool(scope);
                Cancel();
                if(!show)return;
                anchor=pointer();
                if(!returned){Notice("工具或画布已变化，未自动回切。",1350);return;}
                Signal(null,-1,null,false,borrowedLeft);
                cue.Borrow(loan.Original,"已返回",true);
                cue.Dismiss();dismiss.Interval=TimeSpan.FromMilliseconds(480);dismiss.Start();
            }
            catch(Exception)
            {
                if(stroke!=scope||closed)return;
                if(scope.Active)Notice("自动回切未完成，请核对当前工具。",1600);
                else Cancel();
            }
            finally{switching=false;if(stroke==scope)DropLoan();}
        }
    }
}
