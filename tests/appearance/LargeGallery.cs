using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Offscreen WPF only. No entry point, input hooks, live SAI2 refresh or external profile.
static class LargeGallery
{
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static Assembly lib;
    static Window studio;
    const int total=1024;
    static bool activated;
    static int checks;
    static FrameworkElement Root {get{return (FrameworkElement)studio.Content;}}
    static Panel Cards {get{return Field<Panel>("customCards");}}
    static ScrollViewer Scroll {get{return Field<ScrollViewer>("customScroll");}}
    static TextBox Search {get{return Field<TextBox>("customSearch");}}
    static IList Results {get{return Field<IList>("customResults");}}
    static Type T(string name){return lib.GetType("AtriKeys."+name,true);}
    static object New(string name,params object[] args){return Activator.CreateInstance(T(name),I,null,args,Inv);}
    static object Get(object x,string name){return x.GetType().GetField(name,I).GetValue(x);}
    static U Field<U>(string name){return (U)Get(studio,name);}
    static void Set(object x,string name,object value){x.GetType().GetField(name,I).SetValue(x,value);}
    static void Call(string name,params object[] args){
        T("StudioWindow").GetMethods(I).Single(m=>m.Name==name&&m.GetParameters().Length==args.Length).Invoke(studio,args);
    }
    static string Label(int n){return "样笔 "+n.ToString("D4",Inv);}
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);checks++;}

    static void Fixture(){
        var utf8=new UTF8Encoding(false);
        File.WriteAllText("绘画软件.ini","sai2\n",utf8);
        File.WriteAllText("窗口设置.ini","page=stats\ntheme=light\nmotion=reduced\npickOnClick=0\n",utf8);
        var profile=New("SaiProfile");
        string root=Directory.CreateDirectory("synthetic").FullName;
        foreach(var p in new[]{"SettingsPath","ToolsPath"})T("SaiProfile").GetProperty(p,I).SetValue(profile,root,null);
        T("SaiProfile").GetProperty("ToolCount",I).SetValue(profile,total,null);
        var groups=(IList)Get(profile,"Groups");
        var tools=(IList)Get(profile,"Tools");
        var brushes=(IList)Get(profile,"Brushes");
        for(int i=1;i<=8;i++){
            var g=New("SaiToolGroup");
            Set(g,"Id",i); Set(g,"Name","笔组 "+i); Set(g,"Keys","");
            groups.Add(g);
        }
        for(int i=1;i<=total;i++){
            int group=(i-1)%8+1;
            var tool=New("SaiTool");
            Set(tool,"Id",i);Set(tool,"TargetId",i);Set(tool,"GridIndex",(i-1)/8);
            Set(tool,"GroupId",group);Set(tool,"Group","笔组 "+group);
            Set(tool,"Kind","pencil");Set(tool,"Name",Label(i));
            Set(tool,"Keys",i%20==0?"D":"");Set(tool,"Tip","");Set(tool,"Texture","");
            Set(tool,"Density",90);Set(tool,"Size",6.0+i%28);
            Set(tool,"Parameters",new Dictionary<string,string>());
            tools.Add(tool);brushes.Add(tool);((IList)Get(groups[group-1],"Tools")).Add(tool);
        }
        T("ProfileSync").GetProperty("Current",S).SetValue(null,profile,null);
        var store=New("ShortcutUsage",Path.GetFullPath("synthetic.tsv"),new Func<DateTime>(()=>new DateTime(2024,3,1)));
        studio=(Window)New("StudioWindow",store,new Func<bool>(()=>false));
        // Disable only the periodic SAI2 panel read and directory scan.
        Set(Field<IDictionary>("sections")["brushes"],"Refresh",null);
        studio.ShowActivated=false;studio.Topmost=false;studio.ShowInTaskbar=false;
        studio.WindowStartupLocation=WindowStartupLocation.Manual;
        studio.WindowState=WindowState.Normal;studio.Opacity=0;
        studio.Left=-25000;studio.Top=-25000;studio.Width=1180;studio.Height=800;
        studio.PreviewGotKeyboardFocus+=delegate(object sender,KeyboardFocusChangedEventArgs e){e.Handled=true;};
        studio.Activated+=delegate{activated=true;};
        studio.Show();FlushLayout();
        Check(!activated&&!studio.IsActive&&Field<string>("currentPage")=="stats","offscreen precondition");
    }
    static void FlushLayout(){
        Root.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
        Root.UpdateLayout();
    }
    static Button[] Visible(){
        var scroll=Scroll;
        return Cards.Children.OfType<Button>().Where(b=>{
            if(!b.IsVisible||!b.IsArrangeValid)return false;
            double y=b.TranslatePoint(new Point(),scroll).Y;
            return y<scroll.ViewportHeight&&y+b.ActualHeight>0;
        }).ToArray();
    }
    static void State(string phase,int count,int required){
        var visible=Visible();
        var map=Field<IDictionary>("customButtons");

        Check(Results.Count==count,phase+" result count");
        Check(Cards.IsVisible&&Scroll.ViewportHeight>0&&visible.Length>0,phase+" empty viewport");
        Check(visible.Any(b=>AutomationProperties.GetName(b).Contains(Label(required))),phase+" missing "+Label(required));
        Check(map.Count==Cards.Children.Count,phase+" stale card map");
        Check(Field<IDictionary>("customPreviews").Count==map.Count,phase+" stale preview map");
        Check(VisualTreeHelper.GetChildrenCount(Cards)<=64,phase+" materialized too many cards");
        int previous=-1;
        foreach(Button card in Cards.Children){
            var tool=map.Keys.Cast<object>().Single(t=>map[t]==card);
            int index=Results.IndexOf(tool);
            Check(index>=0&&(previous<0||index==previous+1),phase+" wrong result order");
            previous=index;
        }
    }
    static void WaitImages(string phase){
        // Synthetic pencils use the image fallback. Check the pixels have
        // actually arrived, including after rapid recycling of adjacent rows.
        var start=Stopwatch.StartNew();
        var images=Field<IDictionary>("customPreviews");
        while(Visible().Any(b=>((Image)((Border)images[b]).Child).Source==null)){
            if(start.ElapsedMilliseconds>10000)throw new Exception(phase+" missing preview");
            Thread.Sleep(10);
            FlushLayout();
        }
    }
    static void Click(Button button){
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
        FlushLayout();
    }
    static object Invoke(object target,string name,params object[] args){
        return target.GetType().GetMethod(name,I).Invoke(target,args);
    }
    static FrameworkElement Pad(Button card){
        var layout=(Grid)card.Content;
        return layout.Children.OfType<FrameworkElement>().Single(p=>p.GetType().Name=="CardTrial");
    }
    static int[] Render(Grid layout){
        FlushLayout();
        int w=(int)layout.ActualWidth,h=(int)layout.ActualHeight;
        var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        image.Render(layout);
        var pixels=new int[w*h];
        image.CopyPixels(pixels,w*4,0);
        return pixels;
    }
    static void CardTrials(){
        // No OS pointer capture or injection. Exercise the same contact path
        // used by the WPF handlers in a non-activating, offscreen gallery.
        var card=Visible()[0];
        var pad=Pad(card);
        var layout=(Grid)card.Content;
        var preview=(Image)((Border)Field<IDictionary>("customPreviews")[card]).Child;
        var original=preview.Source;
        var before=Render(layout);
        Check(Visible().All(c=>Get(Pad(c),"ink")==null),"gallery allocated idle paint buffers");
        Check(layout.InputHitTest(new Point(25,25))==pad&&
            layout.InputHitTest(new Point(25,layout.ActualHeight-40))!=pad,"preview hit area stole the caption");
        Invoke(pad,"Record",new Point(14,17),.95,false);
        Check(Field<object>("activeTrial")==null&&Get(pad,"ink")==null,"hover painted a stroke");
        Invoke(pad,"Begin",new Point(18,24),.25);
        Invoke(pad,"Record",new Point(pad.ActualWidth-20,24),.98,false);
        for(int i=0;i<100&&Get(pad,"ink")==null;i++){Thread.Sleep(5);FlushLayout();}
        Check(Get(pad,"ink")!=null&&Field<object>("activeTrial")==pad,"personal trial lost pending packets");
        var painting=Render(layout);
        Check(!painting.SequenceEqual(before)&&preview.Source==original&&
            ((TextBlock)Get(layout,"trialStatus")).IsVisible&&!((DockPanel)Get(layout,"line")).IsVisible,
            "trial label, layer or original changed");
        var mouseMeter=(FrameworkElement)Get(layout,"pressure");
        Check(AutomationProperties.GetName(mouseMeter)=="鼠标 · 固定力度"&&(int)Get(mouseMeter,"count")==0,
            "mouse reported a fake pressure value");
        // A stationary mouse-up and a fast drag both leave the source intact.
        var up=new MouseButtonEventArgs(Mouse.PrimaryDevice,100,MouseButton.Left){RoutedEvent=Mouse.MouseUpEvent};
        pad.RaiseEvent(up);
        Check(up.Handled&&Get(pad,"ink")==null&&Field<object>("activeTrial")==null&&
            Field<object>("customTool")==null&&preview.Source==original&&Render(layout).SequenceEqual(before),
            "release did not restore card pixels or opened details");
        Invoke(pad,"Begin",new Point(18,24),1.0);
        Invoke(pad,"Record",new Point(-1,24),1.0,false);
        FlushLayout();
        Check(Get(pad,"ink")==null&&Get(pad,"pending")==null&&Field<object>("activeTrial")==null,
            "drag outside allowed late material load to write to a recycled card");
        Invoke(pad,"Begin",new Point(18,24),1.0);
        var escape=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(pad),200,Key.Escape)
            {RoutedEvent=Keyboard.PreviewKeyDownEvent};
        pad.RaiseEvent(escape);
        Check(escape.Handled&&Field<object>("activeTrial")==null,"Escape left trial active");
        Invoke(pad,"Begin",new Point(18,24),1.0);
        pad.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,300){RoutedEvent=Mouse.LostMouseCaptureEvent});
        Check(Field<object>("activeTrial")==null,"lost capture left trial active");
        Invoke(pad,"Begin",new Point(18,24),1.0);
        Invoke(studio,"OnDeactivated",EventArgs.Empty);
        Check(Field<object>("activeTrial")==null,"window deactivation left trial active");
        Invoke(pad,"Begin",new Point(18,24),1.0);
        Scroll.ScrollToVerticalOffset(12);FlushLayout();
        Check(Field<object>("activeTrial")==null&&Scroll.VerticalOffset>0,"scroll did not cancel trial");
        Scroll.ScrollToTop();FlushLayout();
        Invoke(pad,"Begin",new Point(18,24),1.0);
        Search.Text=Label(1);FlushLayout();
        Check(Field<object>("activeTrial")==null,"filter retained the active trial");
        Search.Clear();FlushLayout();
        Call("ShowGallery",false);FlushLayout();
        var builtins=Field<WrapPanel>("brushCards").Children;
        card=(Button)builtins[1]; // contour pen, long taper
        pad=Pad(card);
        var paper=Field<IList>("swatches")[1];
        var clock=Get(paper,"clock");
        var phase=(DependencyProperty)paper.GetType().GetField("ProgressProperty",S).GetValue(null);
        var builtinLayout=(Grid)card.Content;
        var toggle=(Button)Get(builtinLayout,"play");
        Check(AutomationProperties.GetName(toggle).Contains("重播")&&toggle.IsVisible,"missing individual replay");
        Click(toggle);
        Check(AutomationProperties.GetName(toggle).Contains("完整样张")&&Field<object>("selectedStudy")==null,
            "individual replay opened details or did not start");
        Click(toggle);
        Check((double)((DependencyObject)paper).GetValue(phase)==1&&AutomationProperties.GetName(toggle).Contains("重播"),
            "individual replay could not jump to the complete sheet");
        Invoke(paper,"Replay");
        Set(clock,"start",(double)Get(clock,"start")-375);
        var tick=T("InkClock").GetMethod("Render",S);
        tick.Invoke(null,new object[]{null,EventArgs.Empty});
        double progress=(double)((DependencyObject)paper).GetValue(phase);
        double w=pad.ActualWidth,h=pad.ActualHeight;
        Set(pad,"hasPressure",true);
        Invoke(pad,"Begin",new Point(.1*w,.5*h),.05);
        var batch=new StylusPointCollection{new StylusPoint(.5*w,.5*h,1),new StylusPoint(.9*w,.5*h,.02f)};
        Invoke(pad,"RecordPen",batch,0);
        FlushLayout();
        var meter=(FrameworkElement)Get(builtinLayout,"pressure");
        var history=(double[])Get(meter,"samples");
        Check(!toggle.IsVisible&&AutomationProperties.GetName(meter)=="笔尖压感"&&(int)Get(meter,"count")==3&&
            history[0]<.1&&history[1]>.99&&history[2]<.03,"pressure feedback skipped a coalesced packet");
        Check((double)Get(toggle.Content,"Progress")==progress,"playback indicator moved under the trial");
        var live=(BitmapSource)Invoke(Get(pad,"ink"),"Flush");
        int width=live.PixelWidth;
        var pixels=new int[width*live.PixelHeight];
        live.CopyPixels(pixels,width*4,0);
        Func<int,int> thickness=x=>Enumerable.Range(0,live.PixelHeight).Count(y=>pixels[y*width+x]!=pixels[0]);
        Check(Enumerable.Range(width/4,width/2).All(x=>thickness(x)>0)&&
            thickness(width/2)>thickness(width/8)+4&&thickness(width/2)>thickness(width*7/8)+4,
            "fast pressure packets lost the continuous taper");
        Check(pixels.Take(width*live.PixelHeight/3).All(x=>x==pixels[0]),"demonstration contaminated trial paper");
        Thread.Sleep(45);
        tick.Invoke(null,new object[]{null,EventArgs.Empty});
        Check(progress>0&&progress<1&&(double)((DependencyObject)paper).GetValue(phase)==progress,
            "replay continued under the temporary ink");
        Invoke(pad,"Finish");
        Check(toggle.IsVisible&&!meter.IsVisible&&(int)Get(meter,"count")==0&&!(bool)Get(pad,"hasPressure"),
            "release left pressure feedback active");
        Check(((IList)T("InkClock").GetField("active",S).GetValue(null)).Contains(clock)&&
            (double)((DependencyObject)paper).GetValue(phase)==progress,"release rewound or ended the replay");
        Invoke(pad,"Begin",new Point(12,18),1.0);
        Check(AutomationProperties.GetName(meter)=="鼠标 · 固定力度","mouse reused pressure from a preceding stylus");
        Call("ShowGallery",true);FlushLayout();
        Check(Field<object>("activeTrial")==null&&Get(pad,"ink")==null,"hidden page kept a trial");
        Console.WriteLine("PASS offscreen paper hit area, temporary ink, pressure batches, restoration and replay pause");
    }
    static IEnumerable<TElement> Under<TElement>(DependencyObject root) where TElement:DependencyObject{
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var child=VisualTreeHelper.GetChild(root,i);
            if(child is TElement)yield return (TElement)child;
            foreach(var item in Under<TElement>(child))yield return item;
        }
    }
    static void StudyPlayback(){
        Call("Navigate","brushes");Call("ShowGallery",false);FlushLayout();
        Call("SelectPack",T("BrushPack").GetField("Classic",S).GetValue(null));FlushLayout();
        Call("OpenBrushStudy",Field<IList>("visibleStudies")[2],0);FlushLayout();
        var detail=Field<FrameworkElement>("brushDetail");
        var paper=Field<FrameworkElement>("trialPaper");
        var clock=Get(paper,"clock");
        var active=(IList)T("InkClock").GetField("active",S).GetValue(null);
        Func<string,Button> control=name=>Under<Button>(detail).Single(b=>AutomationProperties.GetName(b)==name);
        var slider=Under<Slider>(detail).Single(s=>AutomationProperties.GetName(s)=="笔迹回放进度");
        var phase=(DependencyProperty)paper.GetType().GetField("ProgressProperty",S).GetValue(null);
        Check(paper.ActualWidth>600&&slider.ActualWidth>250&&slider.IsVisible,"study surface or timeline missing");
        slider.Value=36;
        Check(Math.Abs((double)paper.GetValue(phase)-.36)<.0001&&!active.Contains(clock),"seek should be paused");
        Slider.IncreaseSmall.Execute(null,slider);
        Check(slider.Value==37&&Math.Abs((double)paper.GetValue(phase)-.37)<.0001,"keyboard scrub has no effect");
        Slider.DecreaseSmall.Execute(null,slider);
        Click(control("继续回放"));
        Check(active.Contains(clock)&&slider.Value>=36,"resume rewound playback");
        Click(control("半速回放"));
        Check((double)Get(clock,"duration")==3080&&active.Contains(clock),"half-speed clock disconnected");
        Click(control("暂停回放"));
        double saved=slider.Value;
        T("InkClock").GetMethod("Render",S).Invoke(null,new object[]{null,EventArgs.Empty});
        Check(saved>0&&saved<100&&slider.Value==saved&&!active.Contains(clock),"pause lost the current frame");
        Click(control("样张对照"));
        Check(!slider.IsVisible&&!paper.IsHitTestVisible&&!active.Contains(clock),"reference left the pad active");
        Click(control("查看落笔前的底色"));Click(control("放大样张"));
        Click(control("回放试画"));
        Check(slider.IsVisible&&paper.IsHitTestVisible&&slider.Value==saved&&!active.Contains(clock),"switching reference lost pause");
        Invoke(paper,"BeginInput",new Point(40,40),.15);
        Invoke(paper,"ContinueInput",new Point(460,140),.92);
        Invoke(paper,"EndInput");
        var ink=Get(paper,"ink");
        var pixels=(int[])Invoke(ink,"Snapshot");
        int before=((IList)Get(paper,"undo")).Count;
        Check(!active.Contains(clock)&&pixels.Any(x=>x!=pixels[0]),"trial should take over from playback");
        Click(control("样张对照"));Click(control("回放试画"));
        Check(!(bool)Get(paper,"demonstration")&&pixels.SequenceEqual((int[])Invoke(ink,"Snapshot")),"reference damaged freehand ink");
        foreach(double value in new[]{0d,42,75,13,98,5,42,100})slider.Value=value;
        Check(((IList)Get(paper,"undo")).Count==before+1&&slider.Value==100,"scrubbing polluted the undo history");
        Click(control("撤销试笔"));
        Check(!(bool)Get(paper,"demonstration")&&pixels.SequenceEqual((int[])Invoke(ink,"Snapshot")),"undo failed to restore trial");
        Click(control("重播笔迹"));
        Click(control("样张对照"));Check(!active.Contains(clock),"covered clock kept running");
        Click(control("回放试画"));Check(active.Contains(clock),"running demo did not resume");
        Call("StepStudy",1);FlushLayout();
        Check(!active.Contains(clock)&&Field<FrameworkElement>("trialPaper")!=paper,"previous study still rendering");
        Click(control("恢复原速"));Click(control("返回画笔列表"));
        Check(Field<object>("trialPaper")==null,"study did not close");
        var art=new Dictionary<string,ImageSource>();
        string[] purposes="起稿 勾线 勾线 铺色 明暗 明暗 接色 柔化 柔化 勾线 提光 眼神光 起稿 勾线 铺色 明暗 接色 干刷 提光".Split(' ');
        foreach(string pack in new[]{"Classic","Default"}){
            Call("SelectPack",T("BrushPack").GetField(pack,S).GetValue(null));FlushLayout();
            foreach(object study in Field<IList>("visibleStudies")){
                Call("OpenBrushStudy",study,0);FlushLayout();
                var page=Field<FrameworkElement>("brushDetail");
                var icon=Under<Grid>(page).Single(g=>g.GetType().Name=="StudyEmblem");
                string expected=purposes[(int)Get(study,"Index")-13];
                Check(AutomationProperties.GetName(icon)=="用途 · "+expected&&icon.ActualWidth>=70,
                    "incorrect or invisible illustration for "+Get(study,"Name"));
                Check(icon.Children.Count==3&&icon.Children.Cast<Image>().All(x=>x.Source.IsFrozen&&x.Source.Width==96&&
                    x.Source.Height==96&&x.RenderTransform==Transform.Identity),"artwork altered in reduced motion");
                var tool=((Image)icon.Children[1]).Source;
                if(art.ContainsKey(expected))Check(art[expected]==tool,"duplicate ink layers for "+expected);
                art[expected]=tool;
                Call("CloseBrushStudy");FlushLayout();
            }
        }
        Check(art.Values.Distinct().Count()==9,"missing or duplicated purpose illustration");
        Console.WriteLine("PASS detail scrub, pause, half-speed, reference, trial recovery and clock lifetime");
    }
    static void CheckDivider(Grid area,Func<string,Button> action,int[] before,int[] after,Image artwork){
        Click(action("滑动对照落笔前后"));
        var slide=Field<Slider>("workflowDivider");
        Check(slide.IsVisible&&AutomationProperties.GetName(slide)=="前后对照分界","comparison slider missing");
        var change=(Action<bool>)Get(slide,"Drag");
        change(true);
        if(artwork!=null){
            bool zoomed=((Border)artwork.Parent).RenderTransform.Value.M11>1;
            if(zoomed){
                var group=(DrawingGroup)((DrawingImage)artwork.Source).Drawing;
                var crop=group.Children.OfType<ImageDrawing>().Single();
                var image=(BitmapSource)crop.ImageSource;
                Check(image.IsFrozen&&image.PixelWidth<=1440&&image.PixelHeight<=688&&crop.Rect.Height<344&&
                    crop.Rect.Width<720,"magnified drag did not render just the visible region");
            }else Check(artwork.Source is BitmapSource,"drag re-rendered vector art");
        }
        slide.Value=25;FlushLayout();
        Check(((RectangleGeometry)Get(slide,"gate")).Rect.Width<area.ActualWidth*.5,"gate did not move");
        slide.Value=50;
        change(false);
        if(artwork!=null)Check(artwork.Source is DrawingImage&&artwork.Source.IsFrozen,"drag kept cached bitmap");
        var split=Render(area);
        int width=(int)area.ActualWidth,height=(int)area.ActualHeight;
        // The grip and the antialiased outline are the only new content.
        int outside=0;
        for(int y=6;y<height-6;y++)for(int x=6;x<width-6;x++){
            if(Math.Abs(x-width*.5)<21)continue;
            int k=y*width+x;
            if(split[k]!=(x<width*.5?before[k]:after[k]))outside++;
        }
        Check(outside==0,"changed pixels outside divider: "+outside);
        var centre=slide.TranslatePoint(new Point(slide.ActualWidth*.5,slide.ActualHeight*.5),Root);
        Check(Root.InputHitTest(centre)==slide&&Root.InputHitTest(centre+new Vector(42,0))!=slide,
            "comparison hit area prevents panning");
        Check((bool)Invoke(studio,"HandleWorkflowKey",Key.Escape,ModifierKeys.None)&&!slide.IsVisible&&
            after.SequenceEqual(Render(area)),"exit did not restore the final frame");
    }

    static void WorkflowArt(){
        Call("Navigate","workflow");FlushLayout();
        Func<string,Button> action=name=>Under<Button>(Field<ScrollViewer>("workflowDetail")).Single(
            b=>b.IsVisible&&AutomationProperties.GetName(b)==name);
        Func<string,Button> pack=name=>Under<Button>(Field<Grid>("workflowPacks")).Single(b=>AutomationProperties.GetName(b)==name);
        foreach(bool practice in new[]{false,true}){
            if(practice)Click(pack("基础练习"));
            int totalSteps=practice?7:12;
            Check(Field<IList>("workflowChoices").Count==totalSteps,"workflow length");
            ImageSource previous=null;
            BitmapSource lastPlate=null;
            for(int i=0;i<totalSteps;i++){
                Call("MoveWorkflow",i);FlushLayout();
                var area=Field<Grid>("workflowSample");
                var image=Under<Image>(area).Single(v=>v.GetType().Name=="WorkflowArtwork");
                var result=image.Source;
                Check(result.IsFrozen&&result.Width==720&&result.Height==344,"inactive motion kept a layer animation");
                var after=Render(area);
                Click(action("查看落笔前的底色"));
                Check(previous==null||image.Source==previous,"before should be the previous stage");
                var before=Render(area);
                Check(!after.SequenceEqual(before),"no visual change at "+(i+1));
                Click(action("查看落笔后的效果"));
                CheckDivider(area,action,before,after,image);
                Check(image.Source==result,"did not restore the selected stage");
                previous=result;
                Click(action("重播这一步 · R"));
                var plates=(BitmapSource[])Get(Field<object>("workflowPlates"),"plates");
                Check(!image.Source.IsFrozen&&plates.Length==2&&plates.All(p=>p.IsFrozen&&p.PixelWidth<=1440&&
                    p.PixelWidth*344==p.PixelHeight*720),"unbounded or static stage reveal");
                Check(lastPlate==null||plates[i%2]==lastPlate,"did not reuse the adjacent plate");
                lastPlate=plates[(i+1)%2];
                Click(action("重播这一步 · R"));
                Check(plates[(i+1)%2]==lastPlate,"repeated replay rebuilt the same plate");
                Click(action("放大当前步骤的局部"));
                Check(image.Source==result,"zoom retained a transient raster plate");
                var view=((Border)image.Parent).RenderTransform;
                var zoomed=view.Value;
                Check(zoomed.M11>1,"no localized view for "+(i+1));
                Click(action("查看落笔前的底色"));before=Render(area);Click(action("查看落笔后的效果"));
                CheckDivider(area,action,before,Render(area),image);
                Check(view.Value==zoomed,"lost area of interest during comparison");
                Click(action("返回完整示意图"));
                Check(view.Value.IsIdentity,"return to entire image");
                Click(action("重播这一步 · R"));
                lastPlate=plates[(i+1)%2];
                Click(action(practice?"本地模拟":"SAI2 实测"));
                var paper=Under<FrameworkElement>(area).Single(c=>c.GetType().Name=="BrushPaper");
                Check((int)Get(Get(paper,"study"),"Index")==i+(practice?25:13),"diagram shown as sample");
                Click(action("重播笔迹 · R"));
                var clock=Get(paper,"clock");
                var clocks=(IList)T("InkClock").GetField("active",S).GetValue(null);
                Check(clocks.Contains(clock),"sample replay did not start");
                Click(action("滑动对照落笔前后"));
                Check(!clocks.Contains(clock),"comparison did not stop sample replay");
                Click(action("查看落笔前的底色"));before=Render(area);
                Click(action("查看落笔后的效果"));after=Render(area);
                Check(!before.SequenceEqual(after),"reference and sample match unexpectedly");
                CheckDivider(area,action,before,after,null);
                Click(action("重播笔迹 · R"));
                Click(action("分层示意"));
                Check(!clocks.Contains(clock)&&image.Source==result,"switch left sample running");
            }
        }
        Console.WriteLine("PASS aligned before/after wipes on all 19 illustrations, enlarged details and samples");
        Click(pack("角色插画"));
        Check(!Field<Button>("workflowNext").IsEnabled,"portrait selection reset");
        Click(pack("基础练习"));
        Check(!Field<Button>("workflowNext").IsEnabled,"practice selection reset");
        var preferences=T("StudioPreferences").GetMethod("Read",S).Invoke(null,null);
        Check((bool)Get(preferences,"WorkflowPractice")&&(int)Get(preferences,"PracticeStep")==6&&
            (int)Get(preferences,"WorkflowStep")==11,"independent lesson positions did not persist");
        Click(action("画笔详情"));
        var trial=Field<FrameworkElement>("trialPaper");
        Check((int)Get(Get(trial,"study"),"Index")==31,"workflow switched to portrait when opening the brush");
        Invoke(trial,"BeginInput",new Point(38,30),.31);
        Invoke(trial,"ContinueInput",new Point(253,105),.88);Invoke(trial,"EndInput");
        var data=(int[])Invoke(Get(trial,"ink"),"Snapshot");
        Click(Under<Button>(Field<FrameworkElement>("brushDetail")).Single(b=>AutomationProperties.GetName(b)=="查看对应的绘画步骤"));
        Check(Field<string>("currentPage")=="workflow"&&!Field<Button>("workflowNext").IsEnabled,"wrong return step");
        Click(action("画笔详情"));
        Check(Field<FrameworkElement>("trialPaper")==trial&&data.SequenceEqual((int[])Invoke(Get(trial,"ink"),"Snapshot")),
            "viewing the instructions discarded practice ink");
        Call("CloseBrushStudy");FlushLayout();
        Console.WriteLine("PASS both lesson sequences, layer deltas, magnification, sources, bookmarks and freehand round trip");
    }
    static void TestViewport(){
        Call("Navigate","brushes");FlushLayout();
        State("open",total,1);WaitImages("open");
        CardTrials();
        Search.Text=Label(7);FlushLayout();State("filtered",1,7);
        Search.Clear();FlushLayout();State("cleared",total,1);

        // Preserve the same item even when a resize changes row height
        // without changing the number of columns.
        var middle=Scroll.ScrollableHeight*.49;
        Scroll.ScrollToVerticalOffset(middle);FlushLayout();
        var first=Visible().First();
        var map=Field<IDictionary>("customButtons");
        var anchor=map.Keys.Cast<object>().Single(tool=>map[tool]==first);
        int number=(int)Get(anchor,"Id");
        studio.Width=1130;FlushLayout();
        State("same-columns",total,number);
        studio.Width=1180;FlushLayout();
        var density=Field<Button>("personalDensity");
        Check(AutomationProperties.GetName(density)=="画笔视图","missing gallery view toolbar");
        double original=Visible().First().ActualWidth;
        Call("SetGalleryView","compact",0);FlushLayout();
        State("compact",total,number);
        Check(Visible().First().ActualWidth<original,"compact preset did not fit more brushes");
        Call("SetGalleryView","immersive",0);FlushLayout();
        State("immersive",total,number);
        Check(Visible().First().ActualWidth>original,"immersive preset did not enlarge the paper");
        Call("SetGalleryView","standard",1);FlushLayout();
        State("single-column",total,number);
        Check(Visible().First().ActualWidth>Scroll.ViewportWidth*.92,"single-column paper width");
        var reloaded=T("StudioPreferences").GetMethod("Read",S).Invoke(null,null);
        Check((int)Get(reloaded,"CardColumns")==1&&(string)Get(reloaded,"CardView")=="standard","custom layout not saved");
        File.WriteAllText("窗口设置.ini","smallCards=1\n");
        var legacy=T("StudioPreferences").GetMethod("Read",S).Invoke(null,null);
        Check((string)Get(legacy,"CardView")=="compact"&&(int)Get(legacy,"CardColumns")==0,"legacy compact setting lost");
        Call("SetGalleryView","compact",0);FlushLayout();
        var content=(Grid)Visible()[0].Content;
        var actions=(StackPanel)Get(content,"actions");
        Check(!actions.IsHitTestVisible&&actions.Opacity==0,"idle action captures selection");
        var enter=content.GetType().GetMethod("SetHover",I);
        enter.Invoke(content,new object[]{true});FlushLayout();
        Check(actions.IsHitTestVisible&&actions.Opacity==1,"hover did not reveal commands");
        enter.Invoke(content,new object[]{false});FlushLayout();
        Check(!actions.IsHitTestVisible&&actions.Opacity==0,"hover commands did not retreat");
        studio.Width=930;FlushLayout();
        State("narrow",total,number);
        studio.Width=1180;FlushLayout();
        Search.Text=Label(total);FlushLayout();
        State("last-single",1,total);
        Check(Scroll.VerticalOffset==0,"filter kept deep offset");
        Search.Text="无此画笔";FlushLayout();
        Check(Results.Count==0&&Cards.Children.Count==0&&map.Count==0,"empty result kept stale cards");
        Search.Clear();FlushLayout();
        var filters=Field<IDictionary>("customFilters");
        Click(filters.Keys.Cast<Button>().Single(b=>Object.Equals(filters[b],2)));
        State("group", (total+6)/8,2);
        Click(filters.Keys.Cast<Button>().Single(b=>filters[b]==null));
        State("all-groups",total,1);
        Check(!(bool)Get(Field<object>("preferences"),"PickOnClick"),"unexpected switch-on-click mode");
        Click(Visible().Single(b=>AutomationProperties.GetName(b).Contains(Label(1))));
        Check(Field<object>("customTool")==Results[0],"detail wrong tool");
        Call("StepCustom",-1);FlushLayout();
        Check(Field<object>("customTool")==Results[total-1],"previous did not wrap");
        Call("CloseCustomDetail");FlushLayout();State("detail-return",total,total);
        WaitImages("detail-return");
        for(int i=1;i<=10;i++){
            Scroll.ScrollToVerticalOffset(Scroll.ScrollableHeight*(i*7%11)/11.0);FlushLayout();
            Check(Visible().Length!=0,"blank fast drag");
        }
        Scroll.ScrollToEnd();FlushLayout();
        State("drag",total,total);WaitImages("drag");
        Call("RefreshCustomGallery");FlushLayout();
        State("reload",total,total);WaitImages("reload");
    }
    static object Shelf(string method,params object[] args){
        return T("BrushShelf").GetMethod(method,S).Invoke(null,args);
    }
    static void TestOrganization(){
        var profile=Field<object>("galleryProfile");
        var raw=(IList)Get(profile,"Brushes");
        var first=raw[0];var last=raw[total-1];
        var initial=raw.Cast<object>().ToArray();
        Check((bool)Shelf("SetTags",profile,first,"#草稿，线稿 原画 线稿"),"save brush tags");
        Check((bool)Shelf("SetTags",profile,last,"草稿本 线稿"),"save second set of tags");
        Check((bool)Shelf("ToggleFavorite",profile,last),"favorite after tags");
        Check((bool)Shelf("Create",profile,"常用",first),"create set after tags");
        Check((bool)Shelf("ToggleMember",profile,"常用",last),"add second member");
        Call("RefreshCustomGallery");FlushLayout();
        Search.Text="草稿";FlushLayout();State("tag substring",2,1);
        Search.Text="#草稿";FlushLayout();State("exact tag",1,1);
        Search.Text="#草稿 #线稿";FlushLayout();State("all tags",1,1);
        Search.Text="样笔 #线稿";FlushLayout();State("name and tag",2,total);
        Call("MovePersonalBrush",last,first,false);FlushLayout();
        Check(Results[0]==last&&Results[1]==first&&raw.Cast<object>().SequenceEqual(initial),
            "move in filtered view changed SAI profile or failed");
        Search.Clear();FlushLayout();State("move across library",total,total);
        ((IDictionary)T("BrushShelf").GetField("Cache",S).GetValue(null)).Clear();
        Call("RefreshCustomGallery");FlushLayout();
        Check(Results[0]==last&&Results[1]==first,"saved arrangement not restored");
        Check((bool)Shelf("IsFavorite",profile,last),"favorite lost during reorder");
        Check(((IDictionary)Shelf("TagIndex",profile)).Count==2,"tags lost on reload");
        Check((bool)Shelf("ToggleFavorite",profile,first),"add favorite");
        Click(Field<Button>("shelfFavorites"));
        Check(Results.Count==2&&Results[0]==first&&Results[1]==last,"favorites not in most recent first order");
        Call("MovePersonalBrush",first,last,true);FlushLayout();
        Check(Results[0]==last&&Results[1]==first&&((IList)Shelf("QuickList",profile))[0]==last,
            "favorite order did not reach quick picker");
        Click(Field<Button>("shelfFavorites"));
        var filter=T("StudioWindow").GetNestedType("ShelfFilter",BindingFlags.NonPublic);
        Call("SelectShelf",Enum.Parse(filter,"Collection"),"常用");FlushLayout();
        Check(Results.Count==2&&Results[0]==first&&Results[1]==last,"collection order changed by main list");
        Call("MovePersonalBrush",first,last,true);FlushLayout();
        Check(Results[0]==last&&Results[1]==first,"collection move");
        Call("SelectShelf",Enum.Parse(filter,"None"),null);FlushLayout();
        Check((bool)Shelf("ResetLayout",profile),"reset local sort");
        Check((bool)Shelf("SetTags",profile,last,""),"clear tags");
        Call("RefreshCustomGallery");FlushLayout();
        Check(Results.Cast<object>().SequenceEqual(initial),"reset did not restore original order");
        Search.Text="#线稿";FlushLayout();State("tag after removal",1,1);
        Search.Clear();FlushLayout();
        for(int i=0;i<120;i++)Search.Text=Label(i+1);
        FlushLayout();
        State("coalesced search",1,120);
        Search.Clear();FlushLayout();
        Call("ToggleDuplicateFilter");
        for(int i=0;i<100&&Field<object>("duplicateBrushes")==null;i++){Thread.Sleep(15);FlushLayout();}
        Check(Field<object>("shelfFilter").ToString()=="Duplicates"&&Results.Count==total,
            "duplicate filter did not compare synthetic brushes");
        Call("ToggleDuplicateFilter");FlushLayout();
        Check(Field<object>("shelfFilter").ToString()=="None","duplicate filter did not clear");
    }
    static void TestHistory(){
        var profile=Field<object>("galleryProfile");
        var all=(IList)Get(profile,"Brushes");
        var first=all[0];var last=all[total-1];
        Check(Shelf("Previous",profile)==null,"hover and trial should not populate recent history");
        Shelf("Record",profile,first);Shelf("Record",profile,first);Call("RefreshCollections");
        var previous=Field<Button>("shelfPrevious");
        Check(previous.Visibility==Visibility.Collapsed,"same brush twice is not a previous pen");
        Shelf("Record",profile,last);Call("RefreshCollections");FlushLayout();
        Check(Shelf("Previous",profile)==first&&previous.Visibility==Visibility.Visible&&
            ((string)previous.ToolTip).Contains(Label(1)),"previous brush resolves across the catalog");
        Click(Field<Button>("shelfRecent"));
        Check(Results.Count==2&&Results[0]==last&&Results[1]==first,"successfully switched brushes are in selection order");
        Shelf("Record",profile,first);Call("RefreshCollections");Call("UpdateRecentCards");FlushLayout();
        Check(Shelf("Previous",profile)==last&&Results[0]==first&&Results[1]==last,"returning swaps the recent pair");
        foreach(int width in new[]{760,1180}){
            studio.Width=width;studio.Height=width==760?520:800;
            FlushLayout();WaitImages("recent");
            foreach(string item in new[]{"shelfPrevious","shelfFavorites","shelfRecent","shelfSets","shelfOrganize"}){
                var b=Field<Button>(item);var point=b.TranslatePoint(new Point(),Root);
                Check(Math.Abs(point.Y-previous.TranslatePoint(new Point(),Root).Y)<2,"isolated shelf button "+item);
                Check(point.X>=0&&point.X+b.ActualWidth<=Root.ActualWidth+1&&b.ActualWidth>24&&
                    point.Y+b.ActualHeight<=Scroll.TranslatePoint(new Point(),Root).Y+1,
                    "clipped control "+item+" at "+width);
            }
            var img=new RenderTargetBitmap((int)Root.ActualWidth,(int)Root.ActualHeight,96,96,PixelFormats.Pbgra32);
            img.Render(Root);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(img));
            using(var output=File.Create("sai-recent-"+(int)Root.ActualWidth+".png"))png.Save(output);
        }
        Click(Field<Button>("shelfRecent"));
        Check(Results.Count==total,"leaving history restores the library");
    }
    [STAThread] static int Main(){
        try {
            Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
            Thread.CurrentThread.CurrentCulture=Inv;
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable",true);
            lib=Assembly.LoadFrom("SAITRI.exe");
            new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            Fixture();TestViewport();TestOrganization();TestHistory();StudyPlayback();WorkflowArt();
            Check(!studio.IsActive&&!activated,"test window activated");
            Console.WriteLine("SUMMARY "+checks+" gallery checks");
            return 0;
        }catch(Exception ex){Console.WriteLine(ex.GetBaseException());return 1;}
        finally{if(studio!=null)studio.Close();}
    }
}
