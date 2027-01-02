using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AtriKeys
{
    internal sealed class SaiGrid : IDisposable
    {
        private const int ToolPane = 131539;
        private const int GroupBar = 131684;
        private const int ToolGrid = 131686;
        private readonly SaiProfile profile;
        private readonly List<Rectangle> tabs = new List<Rectangle>();
        private IntPtr groups, cells;
        private uint processId;
        private int originalGroup = -1, groupIndex = -1, previousTool = -1, activeTool = -1;
        private int previousOffset,initialOffset;
        internal sealed class Position
        {
            internal IntPtr Window,Grid;
            internal int Offset,Height,Width;
            internal string Document;
        }
        private int columnCount, cellWidth, cellHeight, gridWidth, gridHeight, offset;
        private int verticalEdge, horizontalEdge;
        private bool disposed, switched;
        private Func<bool> shortcutActive;
        private string windowTitle;

        internal IntPtr MainWindow { get; private set; }
        internal string Error { get; private set; }
        internal bool Ready { get { return !disposed && originalGroup >= 0; } }
        internal SaiTool Selected
        {
            get { return Ready ? profile.Groups[groupIndex].Tools.FirstOrDefault(tool => tool.GridIndex == activeTool) : null; }
        }

        private SaiGrid(SaiProfile profile) { this.profile = profile; }

        internal static SaiGrid Open(SaiProfile profile)
        {
            var grid = new SaiGrid(profile);
            if (!grid.Initialize() && String.IsNullOrEmpty(grid.Error))
                grid.Error = "无法核对 SAI2 的画笔组和当前工具。请显示普通图层的工具面板。";
            return grid;
        }

        private bool Fail(string message)
        {
            Error = message;
            return false;
        }

        private bool Initialize()
        {
            if (profile == null || profile.Groups.Count == 0) return false;
            var processes = Process.GetProcessesByName("sai2");
            try
            {
                if (processes.Length != 1) return Fail("请只打开一份 SAI2。");
                var process = processes[0];
                MainWindow = process.MainWindowHandle;
                processId = (uint)process.Id;
                if (MainWindow == IntPtr.Zero) return false;
                windowTitle = Title();
            }
            catch (InvalidOperationException) { return false; }
            catch (Win32Exception) { return false; }
            finally { foreach (var process in processes) process.Dispose(); }

            EnumChildWindows(MainWindow, delegate(IntPtr child, IntPtr unused) {
                if (ValidControl(child, GroupBar)) groups = child;
                if (ValidControl(child, ToolGrid)) cells = child;
                return true;
            }, IntPtr.Zero);
            if (!Valid()) return false;
            using (var bar = Capture(groups))
            using (var grid = Capture(cells))
            {
                if (bar == null || grid == null || !ReadTabs(bar) || !ReadLines(grid)) return false;
                groupIndex = SelectedGroup(bar);
                if (groupIndex < 0 || !IdentifyScroll(grid)) return false;
                activeTool = SelectedSlot(grid);
                if (activeTool < 0) return Fail("请在 SAI2 中选中一支可见画笔。");
            }
            previousTool = activeTool;
            initialOffset = previousOffset = offset;
            originalGroup = groupIndex;
            return true;
        }

        private string Title()
        {
            var title = new StringBuilder(1024);
            GetWindowText(MainWindow, title, title.Capacity);
            return DocumentTitle(title.ToString());
        }

        // SAI 2 appends " (*)" on the very first mark of a clean canvas.
        // Keep the rest of the title, including parentheses in a file name.
        internal static string DocumentTitle(string title)
        {
            string key=title.TrimEnd(' ', '*');
            return key.EndsWith(" (*)",StringComparison.Ordinal)?key.Substring(0,key.Length-4):key;
        }

        private static bool HasClass(IntPtr window)
        {
            var name = new StringBuilder(48);
            return GetClassName(window, name, name.Capacity) > 0 && name.ToString() == "sflChildWindow";
        }

        private bool ValidControl(IntPtr handle, int id)
        {
            if (handle == IntPtr.Zero || GetDlgCtrlID(handle) != id || !IsWindowVisible(handle)) return false;
            var parent = GetParent(handle);
            uint owner;
            GetWindowThreadProcessId(handle, out owner);
            return owner == processId && IsChild(MainWindow,handle) && GetDlgCtrlID(parent) == ToolPane &&
                HasClass(parent) && HasClass(handle);
        }

        private bool Valid()
        {
            return !disposed && (shortcutActive == null || shortcutActive()) &&
                IsWindowEnabled(MainWindow) && !IsIconic(MainWindow) &&
                ValidControl(groups,GroupBar) && ValidControl(cells,ToolGrid) &&
                GetParent(groups) == GetParent(cells) && Title() == windowTitle;
        }

        private static Bitmap Capture(IntPtr handle)
        {
            Rectangle size;
            IntPtr result;
            if (SendMessageTimeout(handle,0,IntPtr.Zero,IntPtr.Zero,2,350,out result) == IntPtr.Zero ||
                !GetClientRect(handle,out size) || size.Width < 16 || size.Height < 8 ||
                size.Width > 4096 || size.Height > 4096) return null;
            var bitmap = new Bitmap(size.Width,size.Height,PixelFormat.Format24bppRgb);
            bool complete = false;
            try
            {
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    var dc = graphics.GetHdc();
                    try { complete = PrintWindow(handle,dc,1); }
                    finally { graphics.ReleaseHdc(dc); }
                }
                return complete ? bitmap : null;
            }
            finally { if (!complete) bitmap.Dispose(); }
        }

        private static bool Outline(Color color)
        {
            return color.B >= 248 && color.R == color.G && color.R >= 105 && color.R <= 150;
        }

        private static bool TabEdge(Color color)
        {
            return Outline(color) || (color.R == color.G && color.G == color.B && color.R == 228);
        }

        private bool ReadTabs(Bitmap bar)
        {
            for (int row = 0; row < bar.Height; row++)
            {
                int height = 0;
                for (int col = 0; col < bar.Width; col++)
                {
                    int left = col;
                    while (col < bar.Width && TabEdge(bar.GetPixel(col,row))) col++;
                    if (col-left < 15) continue;
                    int center = (left+col)/2;
                    int bottom = row + 10;
                    while (bottom < bar.Height && !TabEdge(bar.GetPixel(center,bottom))) bottom++;
                    while (bottom < bar.Height && !Enumerable.Range(left,col-left).All(pixel => TabEdge(bar.GetPixel(pixel,bottom)))) bottom++;
                    if (bottom >= bar.Height || bottom-row > 96) return false;
                    height = bottom-row;
                    tabs.Add(new Rectangle(left,row,col-left,height+1));
                }
                row += height;
            }
            return tabs.Count == profile.Groups.Count;
        }

        private int SelectedGroup(Bitmap bar)
        {
            if (bar == null) return -1;
            int found = -1;
            for (int index = 0; index < tabs.Count; index++)
            {
                var tab = tabs[index];
                if (bar.Width < tab.Right || bar.Height < tab.Bottom) return -1;
                if (!Outline(bar.GetPixel(tab.X + tab.Width/2,tab.Y))) continue;
                if (found >= 0) return -1;
                found = index;
            }
            return found;
        }

        private bool ReadLines(Bitmap grid)
        {
            gridWidth = grid.Width;
            gridHeight = grid.Height;
            var edge = grid.GetPixel(0,0);
            if (edge.R != 224 || edge.G != 224 || edge.B != 224) return false;
            var columns = Enumerable.Range(0,grid.Width).Where(col =>
                Enumerable.Range(0,grid.Height).All(row => grid.GetPixel(col,row) == edge)).ToArray();
            var rows = Enumerable.Range(0,grid.Height).Where(row =>
                Enumerable.Range(0,grid.Width).All(col => grid.GetPixel(col,row) == edge)).ToArray();
            int rowCount;
            return ReadDividers(columns,gridWidth,true,out cellWidth,out verticalEdge,out columnCount) &&
                ReadDividers(rows,gridHeight,false,out cellHeight,out horizontalEdge,out rowCount) &&
                cellWidth>=24 && cellHeight>=20;
        }

        // At higher DPI a divider spans multiple pixels. The last column
        // also absorbs the spare pixels after dividing the available width.
        // Validate the full sequence before using the pitch for hit testing.
        private static bool ReadDividers(int[] pixels,int extent,bool across,out int pitch,out int thickness,out int count)
        {
            pitch=thickness=count=0;
            if(pixels.Length<2 || pixels[0]!=0 || across && pixels.Last()!=extent-1)return false;
            int band=0;
            for(int i=1;i<pixels.Length;i++)
            {
                if(pixels[i]==pixels[i-1]+1)continue;
                if(count==0){pitch=pixels[i];thickness=i;}
                if(i-band!=thickness || pixels[i]!=(count+1)*pitch)return false;
                count++;band=i;
            }
            int last=pixels.Length-band;
            return count>0 && thickness<=pitch/4 && last>=thickness &&
                last<=thickness+(across?count-1:0);
        }

        private bool IdentifyScroll(Bitmap grid)
        {
            int candidate = -1;
            int maxRow = Math.Min(512,profile.Groups[groupIndex].Tools.Select(tool => tool.GridIndex / columnCount).DefaultIfEmpty(0).Max());
            for (offset=0; offset<=maxRow*cellHeight; offset+=cellHeight)
            {
                if (!VerifyRows(grid)) continue;
                if (candidate >= 0) return false;
                candidate = offset;
            }
            offset = candidate;
            return candidate >= 0;
        }

        private bool VerifyRows(Bitmap grid)
        {
            if (grid == null || grid.Width != gridWidth || grid.Height != gridHeight || groupIndex < 0) return false;
            var occupied = new HashSet<int>(profile.Groups[groupIndex].Tools.Select(tool => tool.GridIndex));
            int firstRow = (offset+cellHeight-1)/cellHeight;
            for (int row = firstRow; row*cellHeight-offset+cellHeight/2 < gridHeight; row++)
            for (int col = 0; col < columnCount; col++)
            {
                int left = col*cellWidth, top = row*cellHeight-offset;
                if (grid.GetPixel(left,top).R != 224) return false;
                bool ink = false;
                for (int scan = 3; scan < cellHeight/2 && !ink; scan++)
                    for (int pixel = 3; pixel < cellWidth-3; pixel++)
                        if (grid.GetPixel(left+pixel,top+scan).G < 135) { ink = true; break; }
                if (occupied.Contains(row*columnCount+col) != ink) return false;
            }
            return true;
        }

        private int SelectedSlot(Bitmap grid)
        {
            if (grid == null || grid.Width != gridWidth || grid.Height != gridHeight) return -1;
            int match = -1;
            foreach (var tool in profile.Groups[groupIndex].Tools)
            {
                int left = tool.GridIndex%columnCount*cellWidth+verticalEdge;
                int top = tool.GridIndex/columnCount*cellHeight-offset+horizontalEdge;
                int line = Math.Max(0,top+2);
                if (line+4 >= Math.Min(top+cellHeight-2,gridHeight)) continue;
                if (!Outline(grid.GetPixel(left,line)) || !Outline(grid.GetPixel(left,line+4))) continue;
                if (match >= 0) return -1;
                match = tool.GridIndex;
            }
            return match;
        }

        private bool Click(IntPtr handle, Point point)
        {
            Rectangle bounds;
            if (!Valid() || !GetClientRect(handle,out bounds) || !bounds.Contains(point) ||
                !IsWindowEnabled(handle) || (handle != groups && handle != cells)) return false;
            var position = new IntPtr(point.X | (point.Y << 16));
            switched = true;
            IntPtr result;
            bool down = SendMessageTimeout(handle,0x0201,new IntPtr(1),position,2,500,out result) != IntPtr.Zero;
            bool up = SendMessageTimeout(handle,0x0202,IntPtr.Zero,position,2,500,out result) != IntPtr.Zero;
            return down && up;
        }

        private bool SwitchGroup(int index)
        {
            if (!Valid() || index < 0 || index >= tabs.Count) return false;
            using (var bar = Capture(groups))
                if (SelectedGroup(bar) != groupIndex) return false;
            if (index == groupIndex) return true;
            if (!RestoreGroup()) return false;
            var tab = tabs[index];
            if (!Click(groups,new Point(tab.Left + tab.Width/2,tab.Top + tab.Height/2))) return false;
            Thread.Sleep(35);
            using (var bar = Capture(groups))
                if (SelectedGroup(bar) != index) return false;
            groupIndex = index;
            previousTool = activeTool = -1;
            previousOffset = -1;
            using (var grid = Capture(cells))
            {
                if (!IdentifyScroll(grid)) return false;
                previousOffset = offset;
                previousTool = activeTool = SelectedSlot(grid);
            }
            return true;
        }

        private bool ScrollLine(bool down)
        {
            if (!Valid()) return false;
            IntPtr result;
            using (var grid = Capture(cells))
                if (!VerifyRows(grid) || SelectedSlot(grid) != activeTool) return false;
            if (SendMessageTimeout(cells,0x0115,new IntPtr(down?1:0),IntPtr.Zero,2,500,out result) == IntPtr.Zero)
                return false;
            switched = true;
            Thread.Sleep(30);
            offset += down ? cellHeight : -cellHeight;
            using (var grid = Capture(cells))
            {
                if (!VerifyRows(grid)) return false;
                activeTool = SelectedSlot(grid);
                return true;
            }
        }

        private bool SelectSlot(int slot)
        {
            if (!Valid() || slot < 0 || previousOffset < 0) return false;
            int left = slot%columnCount*cellWidth;
            int top = slot/columnCount*cellHeight-offset;
            while (top < 0 || top + cellHeight/2 >= gridHeight)
            {
                if (!ScrollLine(top>0)) return false;
                top = slot/columnCount*cellHeight-offset;
            }
            using (var grid = Capture(cells))
            {
                if (!VerifyRows(grid) || SelectedSlot(grid) != activeTool) return false;
                if (activeTool == slot) return true;
            }
            if (!Click(cells,new Point(left+cellWidth/2,top+cellHeight/2))) return false;
            Thread.Sleep(35);
            using (var grid = Capture(cells))
            {
                activeTool = SelectedSlot(grid);
                return activeTool == slot && VerifyRows(grid);
            }
        }

        internal bool Select(SaiTool tool,Func<bool> active=null)
        {
            if(tool==null||!tool.IsBrush||!profile.Brushes.Contains(tool))return Fail("请选择当前画笔库中的画笔。");
            return SelectStrokeTool(tool,active);
        }

        internal bool SelectStrokeTool(SaiTool tool,Func<bool> active)
        {
            shortcutActive=active;
            Error = null;
            if (!Ready || tool == null || !StrokeTool(tool) || !profile.Tools.Contains(tool))
                return Fail("请选择当前画笔库中的画笔。");
            int index = profile.Groups.FindIndex(group => group.Id == tool.GroupId);
            if (!SwitchGroup(index)) return Fail("无法核对画笔组「"+tool.Group+"」。");
            if (!SelectSlot(tool.GridIndex)) return Fail("无法核对「"+tool.Name+"」的选中位置。");
            return true;
        }

        internal Position Bookmark()
        {
            return new Position{Window=MainWindow,Grid=cells,Offset=initialOffset,Height=cellHeight,
                Width=gridWidth,Document=windowTitle};
        }

        internal bool ReturnTo(SaiTool tool,Position before,Func<bool> active)
        {
            shortcutActive=active;
            if(MainWindow!=before.Window||cells!=before.Grid||cellHeight!=before.Height||
                gridWidth!=before.Width||windowTitle!=before.Document||!Valid()||profile.HasChanged())return false;
            int index=profile.Groups.FindIndex(g=>g.Id==tool.GroupId);
            if(!SwitchGroup(index)||previousOffset<0||Math.Abs(before.Offset-offset)%cellHeight!=0)return false;
            while(before.Offset!=offset)
                if(!ScrollLine(offset<before.Offset))return false;
            return SelectSlot(tool.GridIndex)&&CommitSelection(tool);
        }

        internal static bool StrokeTool(SaiTool tool)
        {
            return tool!=null&&(tool.IsBrush||tool.Kind=="eraser");
        }

        // A key may select an eraser, bucket or a whole tab, including tools
        // that have no native key yet. Never activate a window on this route.
        internal bool SelectShortcut(int targetId, Func<bool> active)
        {
            shortcutActive = active;
            if (!Ready || !Valid() || profile.HasChanged()) return false;
            if (targetId < 0)
            {
                int index = profile.Groups.FindIndex(g => g.Id == -targetId);
                if (!SwitchGroup(index) || !Valid()) return false;
                using (var bar = Capture(groups))
                    if (SelectedGroup(bar) != index || !active()) return false;
                switched = false;
                return true;
            }
            var candidate = profile.Groups[groupIndex].Tools.FirstOrDefault(t => t.TargetId == targetId) ??
                profile.Tools.FirstOrDefault(t => t.TargetId == targetId);
            if(candidate==null||!SwitchGroup(profile.Groups.FindIndex(g=>g.Id==candidate.GroupId))||
                !SelectSlot(candidate.GridIndex)||!active()||!CommitSelection(candidate))return false;
            BrushShelf.Record(profile,candidate);
            return true;
        }

        internal bool IsSelected(SaiTool tool)
        {
            if (!Ready || tool == null || !Valid() || groupIndex < 0 ||
                tool.GroupId != profile.Groups[groupIndex].Id || tool.GridIndex != activeTool) return false;
            using (var bar = Capture(groups))
            using (var grid = Capture(cells))
                return SelectedGroup(bar) == groupIndex && SelectedSlot(grid) == activeTool && VerifyRows(grid);
        }

        // Batch sampling stays transactional. Only a verified, explicit user
        // selection may release the restore-on-dispose guard.
        internal bool CommitSelection(SaiTool tool)
        {
            if (profile.HasChanged() || !IsSelected(tool)) return false;
            switched = false;
            return true;
        }

        private bool RestoreGroup()
        {
            if (previousOffset < 0) return true;
            while (offset != previousOffset)
                if (!ScrollLine(offset < previousOffset)) return false;
            return previousTool < 0 || SelectSlot(previousTool);
        }

        internal bool Restore()
        {
            if (!switched) return true;
            if (!Ready || !SwitchGroup(originalGroup) || !RestoreGroup()) return false;
            switched = false;
            return true;
        }

        public void Dispose()
        {
            if (Ready && switched) Restore();
            disposed = true;
        }

        private delegate bool Visitor(IntPtr window, IntPtr context);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, Visitor visitor, IntPtr context);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rectangle rect);
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, int flags);
        [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent,IntPtr child);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr window,StringBuilder name,int length);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr window,StringBuilder title,int length);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr window,uint message,IntPtr param,IntPtr data,uint flags,uint timeout,out IntPtr result);
    }
}
