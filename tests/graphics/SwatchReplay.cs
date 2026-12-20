using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Synthetic images only. The host belongs to SampleMatch and never activates.
internal static class SwatchReplay
{
    const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;

    static BitmapSource Sample(int width,int height,bool checker,bool painted)
    {
        var data=new int[width*height];
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            // A cropped SAI panel need not start at the edge of a checker tile.
            int paper=checker&&(((x+7)/12+(y+3)/12)%2==0)?unchecked((int)0xffdcdcdc):-1;
            bool hit=painted&&x>=12&&x<width-12&&Math.Abs(y-height*.5-12*Math.Sin(x*.05))<8;
            data[y*width+x]=hit?unchecked((int)0xff315aa4):paper;
        }
        return BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,data,width*4);
    }

    static int[] Pixels(BitmapSource bitmap)
    {
        var data=new int[bitmap.PixelWidth*bitmap.PixelHeight];
        bitmap.CopyPixels(data,bitmap.PixelWidth*4,0);
        return data;
    }

    static void TestPersonal(Assembly assembly,Image image,Action<bool,string> check,Action<int> pump)
    {
        var swatch=assembly.GetType("AtriKeys.UserSwatch",true);
        var profile=Activator.CreateInstance(assembly.GetType("AtriKeys.SaiProfile",true),true);
        profile.GetType().GetProperty("SettingsPath",Instance).SetValue(profile,"synthetic",null);
        var tool=Activator.CreateInstance(assembly.GetType("AtriKeys.SaiTool",true),true);
        var parameters=new Dictionary<string,string>{{"curdens","80"}};
        tool.GetType().GetField("Kind",Instance).SetValue(tool,"pencil");
        tool.GetType().GetField("Parameters",Instance).SetValue(tool,parameters);
        string file=(string)swatch.GetMethod("Destination",Static).Invoke(null,new[]{profile,tool});
        string ink=Path.ChangeExtension(file,".ink"),paper=Path.ChangeExtension(file,".paper.png");
        var blank=Sample(540,234,true,false);
        var finish=Sample(540,234,true,true);
        var start=Pixels(blank);
        var end=Pixels(finish);
        Action<BitmapSource> save=b=>swatch.GetMethod("ImportBitmap",Static).Invoke(null,new[]{profile,tool,b});
        Action<bool,string> read=(thumb,expected)=>{
            var args=new object[]{profile,tool,thumb,null};
            var photo=(BitmapSource)swatch.GetMethod("ReadTracked",Static).Invoke(null,args);
            check(photo!=null&&args[3].ToString()==expected,"personal sample state "+expected);
            image.GetType().GetMethod("SetSample",Instance).Invoke(image,new object[]{photo,args[3]});
        };
        Func<bool> bound=()=>image.GetType().GetProperty("Trial",Instance).GetValue(image,null)!=null;
        save(finish);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(blank));
        using(var stream=File.Create(paper))encoder.Save(stream);
        using(var stream=File.Create(ink))
        using(var zip=new DeflateStream(stream,CompressionMode.Compress))
        using(var writer=new BinaryWriter(zip))
        {
            writer.Write(.012);
            // Right to left, distinguish from the default horizontal reveal.
            for(int i=0;i<end.Length;i++)
                writer.Write(start[i]==end[i]?0:unchecked((int)0xff000000)|(4095-i%540*7));
        }
        read(true,"Current");
        check(bound(),"personal thumbnail missing timing");
        read(false,"Current");
        check(bound(),"personal detail missing timing");
        image.GetType().GetMethod("Replay",Instance).Invoke(image,null);
        pump(60);
        var motion=image.GetType().GetField("motion",Instance).GetValue(image);
        check(motion!=null,"recorded personal sample uses generic reveal");
        if(motion!=null)
        {
            var frame=motion.GetType().GetMethod("Frame",Instance);
            Func<double,int[]> at=t=>Pixels((BitmapSource)frame.Invoke(motion,new object[]{t}));
            var equal=StructuralComparisons.StructuralEqualityComparer;
            check(equal.Equals(at(0),start),"personal multicolour paper mismatch");
            var middle=at(.5);
            bool match=true;
            for(int i=0;i<end.Length;i++)
                if((i%540<200&&middle[i]!=start[i])||(i%540>400&&middle[i]!=end[i]))match=false;
            check(match,"personal time map not followed");
            check(equal.Equals(at(1),end),"personal playback endpoint mismatch");
        }
        parameters["curdens"]="60";
        read(false,"Stale");
        check(!bound(),"changed recipe reused recorded timing");
        parameters["curdens"]="80";
        save(finish);
        read(false,"Current");
        check(!bound()&&!File.Exists(ink)&&!File.Exists(paper),"replacement retained old sidecars");
    }

    internal static void Test(Assembly assembly,Window host,Action<bool,string> check,Action<int> pump)
    {
        var prefs=assembly.GetType("AtriKeys.StudioPreferences",true);
        var settings=prefs.GetField("Current",Static).GetValue(null);
        var mode=prefs.GetField("Motion",Instance);
        var previous=mode.GetValue(settings);
        var type=assembly.GetType("AtriKeys.SwatchImage",true);
        var state=assembly.GetType("AtriKeys.SwatchState",true);
        var image=(Image)Activator.CreateInstance(type,true);
        var clock=assembly.GetType("AtriKeys.InkClock",true);
        var active=(IList)clock.GetField("active",Static).GetValue(null);
        var progress=(DependencyProperty)type.GetField("ProgressProperty",Static).GetValue(null);
        var motion=type.GetField("motion",Instance);
        Func<bool> pending=()=>(bool)type.GetProperty("PendingReplay",Instance).GetValue(image,null);
        var equal=StructuralComparisons.StructuralEqualityComparer;
        Action<BitmapSource,string> load=(bitmap,kind)=>type.GetMethod("SetSample",Instance)
            .Invoke(image,new object[]{bitmap,Enum.Parse(state,kind)});
        Action replay=()=>type.GetMethod("Replay",Instance).Invoke(image,null);
        Action delay=()=>type.GetMethod("PlayAfter",Instance).Invoke(image,new object[]{4000});
        var stack=new StackPanel();
        var slot=new Border{Width=300,Height=140,Child=image};
        Action hover=()=>clock.GetMethod("Hover",Static).Invoke(null,new object[]{slot,image});
        Func<bool> waiting=()=>clock.GetField("hoverView",Static).GetValue(null)==image;
        stack.Children.Add(slot);
        stack.Children.Add(new Border{Height=450});
        var scroll=new ScrollViewer{Content=stack,Width=340,Height=180};
        host.Content=scroll;
        host.UpdateLayout();
        try
        {
            mode.SetValue(settings,"reduced");
            var ps=Sample(880,352,false,true);
            load(ps,"Missing");
            pump(55);
            check(active.Count==0&&(double)image.GetValue(progress)==1,"reduced motion auto-started a swatch");
            check(image.ActualWidth>0&&Math.Abs(image.ActualHeight*2.5-image.ActualWidth)<2,"PS sample aspect");
            hover();
            check(!waiting(),"reduced motion queued a hover");
            delay();pump(55);
            check(active.Count==1&&(double)image.GetValue(progress)==1&&motion.GetValue(image)==null,
                "stagger blanked the swatch or allocated a buffer before its turn");
            replay();replay();
            check(active.Count==1&&(double)image.GetValue(progress)==0,"manual replay failed or stacked clocks");
            pump(55);
            var buffer=motion.GetValue(image);
            check(buffer!=null,"manual replay has no image");
            if(buffer!=null)
            {
                var frame=buffer.GetType().GetMethod("Frame",Instance);
                Func<double,int[]> at=t=>Pixels((BitmapSource)frame.Invoke(buffer,new object[]{t}));
                check(equal.Equals(at(0),Pixels(Sample(880,352,false,false))),"PS first frame is not clean white paper");
                check(equal.Equals(at(1),Pixels(ps)),"PS last frame lost sample detail");
            }
            scroll.ScrollToVerticalOffset(300);pump(55);
            check(active.Count==0&&(double)image.GetValue(progress)==1,"offscreen swatch kept running");
            check(motion.GetValue(image)==null,"offscreen swatch retained replay buffers");
            replay();
            check(active.Count==0,"late replay restarted an offscreen swatch");
            scroll.ScrollToTop();pump(55);
            mode.SetValue(settings,"full");
            hover();
            check(waiting()&&active.Count==0,"mouse entry started playback without a dwell");
            slot.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,0){RoutedEvent=Mouse.MouseLeaveEvent});
            check(!waiting(),"passing over the card queued a replay");
            hover();
            scroll.ScrollToVerticalOffset(12);pump(60);
            check(!waiting()&&active.Count==0,"scroll within the visible row did not cancel hover");
            hover();pump(260);
            check(!waiting()&&active.Count==1,"stationary hover did not start the swatch");
            var startTime=clock.GetField("start",Instance);
            var before=startTime.GetValue(active[0]);
            hover();
            check(!waiting()&&before.Equals(startTime.GetValue(active[0])),"hover restarted a live clock");
            double partial=(double)image.GetValue(progress);
            delay();pump(55);
            check((double)image.GetValue(progress)==partial,"stagger lost the in-flight frame");
            clock.GetMethod("FinishIn",Static).Invoke(null,new object[]{scroll});
            hover();replay();
            check(!waiting()&&active.Count==1&&(double)image.GetValue(progress)==0,
                "manual replay did not supersede queued hover");
            var panel=Sample(244,86,true,true);
            load(ps,"Missing");
            load(null,"Missing");pump(55);
            check(!pending(),"replaced sample queued a stale replay");
            replay();
            check(pending(),"lost replay while waiting for a sample");
            scroll.ScrollToVerticalOffset(300);pump(55);
            check(!pending(),"a pending replay survived scroll-out");
            scroll.ScrollToTop();pump(55);
            load(panel,"PanelCurrent");pump(75);
            buffer=motion.GetValue(image);
            check(active.Count==1&&buffer!=null,"return to the gallery did not play the new swatch");
            if(buffer!=null)
            {
                var frame=buffer.GetType().GetMethod("Frame",Instance);
                Func<double,int[]> at=t=>Pixels((BitmapSource)frame.Invoke(buffer,new object[]{t}));
                var start=Pixels(Sample(244,86,true,false));
                var end=Pixels(panel);
                check(equal.Equals(at(0),start),"panel revealed part of the checker as ink");
                var mid=at(.5);
                check(!equal.Equals(mid,start)&&!equal.Equals(mid,end),"panel replay did not advance");
                check(equal.Equals(at(1),end),"panel last frame differs from source");
                check(equal.Equals(at(0),start),"panel replay did not rewind cleanly");
            }
            TestPersonal(assembly,image,check,pump);
            replay();
            slot.Child=null;
            pump(55);
            check(active.Count==0&&motion.GetValue(image)==null,"unloaded swatch retained its clock or replay buffers");
            replay();
            check(active.Count==0,"late replay started after unload");
        }
        finally
        {
            mode.SetValue(settings,previous);
            host.Content=null;
        }
    }
}
