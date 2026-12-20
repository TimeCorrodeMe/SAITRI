using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Run against a copied assembly. Draw only the WPF visuals in our own non-activating
// window. Never enter SAITRI.Main, start its keyboard listeners or capture the desktop.
internal static class SampleMatch
{
    const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    static int checks, failures, comparisons, motionSamples;
    static long pixels, mismatches;
    static bool activated;
    static Type paper;
    static MethodInfo replay;
    static Array studies;

    static void Check(bool success, string message)
    {
        checks++;
        if (!success) { failures++; Console.WriteLine("FAIL " + message); }
    }

    static void Pump(int milliseconds)
    {
        var loop = new DispatcherFrame();
        var tick = new DispatcherTimer(DispatcherPriority.Background) {
            Interval = TimeSpan.FromMilliseconds(milliseconds)
        };
        tick.Tick += delegate { tick.Stop(); loop.Continue = false; };
        tick.Start();
        Dispatcher.PushFrame(loop);
    }

    static FrameworkElement Create(object study, bool actual, bool trial)
    {
        var view = (FrameworkElement)Activator.CreateInstance(paper, Instance, null,
            new object[] { study, actual, trial }, null);
        view.Focusable = false;
        return view;
    }

    static int[] Capture(FrameworkElement view, int w, int h)
    {
        view.UpdateLayout();
        var transform = PresentationSource.FromVisual(view).CompositionTarget.TransformToDevice;
        // WPF rounds layout to a device pixel. At 125%, 126 DIP falls halfway
        // between pixels 157 and 158. Capture the complete arranged visual.
        if (!view.IsVisible || Math.Abs(view.ActualWidth - w) * transform.M11 > .5001
            || Math.Abs(view.ActualHeight - h) * transform.M22 > .5001)
            throw new InvalidOperationException(String.Format(
                "Unexpected layout for {0} x {1} DIP: actual {2} x {3}, visible={4}, transform={5}",
                w, h, view.ActualWidth, view.ActualHeight, view.IsVisible, transform));
        int width = (int)Math.Round(view.ActualWidth * transform.M11);
        int height = (int)Math.Round(view.ActualHeight * transform.M22);
        var bitmap = new RenderTargetBitmap(width,height,96 * transform.M11,96 * transform.M22,PixelFormats.Pbgra32);
        bitmap.Render(view);
        int[] result = new int[width*height];
        bitmap.CopyPixels(result, width*4, 0);
        return result;
    }

    static int Difference(int[] a, int[] b)
    {
        if (a.Length != b.Length) throw new InvalidOperationException("Capture dimensions differ");
        int n = 0;
        for (int i=0;i<a.Length;i++) if (a[i] != b[i]) n++;
        return n;
    }

    static bool HasInk(int[] frame)
    {
        for (int i=1;i<frame.Length;i++)
            if (frame[i] != frame[0] && (frame[i] & unchecked((int)0xff000000)) != 0) return true;
        return false;
    }

    static void Compare(int[] actual, int[] expected, string label)
    {
        int delta = Difference(actual,expected);
        pixels += expected.Length;
        mismatches += delta;
        comparisons++;
        Check(delta==0, label+" differs by "+delta+" pixels out of "+expected.Length);
    }

    static int[] Pixels(BitmapSource source)
    {
        var bitmap=new FormatConvertedBitmap(source,PixelFormats.Bgr32,null,0);
        var pixels=new int[bitmap.PixelWidth*bitmap.PixelHeight];
        bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
        for(int i=0;i<pixels.Length;i++)pixels[i]&=0xffffff;
        return pixels;
    }

    // Read the measured PNG independently. The static and animated views could
    // otherwise agree with one another while both still show a synthetic image.
    static int[] NativePixels(BitmapSource source)
    {
        if(source.PixelWidth!=540||source.PixelHeight!=234)
            throw new InvalidOperationException("Wrong SAI2 trial size: "+source.PixelWidth+"x"+source.PixelHeight);
        var result=new int[540*234];
        new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0).CopyPixels(result,540*4,0);
        return result;
    }

    static void HairStrands(int[] start,int[] early,int[] late,int[] finish)
    {
        // At the upper crest the three bristles contribute roughly 47%, 34%
        // and 19% of the red-channel contrast. An equal-weight tip must fail.
        Func<int[],int,int,int> ink=(image,top,bottom)=>{
            int total=0;
            for(int y=top;y<bottom;y++)
            for(int x=163;x<=173;x++)
            {
                int k=y*540+x;
                total+=((start[k]>>16)&255)-((image[k]>>16)&255);
            }
            return total;
        };
        int upper=ink(finish,42,65),lower=ink(finish,110,150),accent=ink(finish,74,104);
        Check(upper>0&&lower>0&&accent>0,"hair is missing a stroke");
        Check(Math.Abs(ink(finish,42,51)-.47*upper)<.03*upper &&
            Math.Abs(ink(finish,51,56)-.34*upper)<.03*upper &&
            Math.Abs(ink(finish,56,65)-.19*upper)<.03*upper,"hair bristles lost their relative weights");
        Check(ink(early,42,65)==upper && ink(early,110,150)==0 && ink(early,74,104)==0 &&
            ink(late,42,65)==upper && ink(late,110,150)==lower && ink(late,74,104)==0,
            "hair must draw the upper contour, lower contour and accent in order");
    }

    static void CheckTiming(int[] visits,int[] start,int[] finish,string name)
    {
        var times=new HashSet<int>();
        int mismatch=0;
        for(int i=0;i<visits.Length;i++)
        {
            if((visits[i]!=0)!=(start[i]!=finish[i]))mismatch++;
            if(visits[i]!=0)times.Add(visits[i]&4095);
        }
        Check(mismatch==0,name+" timing map does not match the painted pixels");
        Check(times.Count>100,name+" timing map has too few distinct arrivals for a continuous path");
    }

    // Keep the virtual pen profiles in sync with the two recorded SAI2 samples.
    static void CheckPressure(Assembly assembly,int preset,int[] expectedPeaks)
    {
        var packet=assembly.GetType("AtriKeys.PenPacket",true);
        var packets=(System.Collections.IEnumerable)packet.GetMethod("Preset",Static).Invoke(null,new object[]{preset});
        var peaks=new List<int>();
        int last=0,count=0,largestStep=0;
        foreach(object sample in packets)
        {
            int pressure=(int)Math.Round((ushort)packet.GetField("Force",Instance).GetValue(sample)*1024.0/65535);
            if((bool)packet.GetField("Begin",Instance).GetValue(sample))
            {
                Check(last<32&&pressure<32,"pressure should taper between strokes");
                peaks.Add(0);
            }
            else largestStep=Math.Max(largestStep,Math.Abs(pressure-last));
            peaks[peaks.Count-1]=Math.Max(peaks[peaks.Count-1],pressure);
            last=pressure;
            count++;
        }
        Check(last<32&&largestStep<64,"continuous pressure and a light finish");
        Check(count==(preset==4?623:373)&&peaks.Count==expectedPeaks.Length,"measured pen path changed");
        for(int i=0;i<Math.Min(peaks.Count,expectedPeaks.Length);i++)
            Check(peaks[i]==expectedPeaks[i],"pressure crest differs from SAI2 trial "+preset+" stroke "+i);
    }

    static void TestSaiTrials(Assembly assembly)
    {
        CheckPressure(assembly,4,new[]{1015,852,588});
        CheckPressure(assembly,5,new[]{999,598,716,833});
        var trial=assembly.GetType("AtriKeys.SaiPathTrial",true);
        var planType=assembly.GetType("AtriKeys.InkPlan",true);
        var motionType=assembly.GetType("AtriKeys.InkMotion",true);
        var paths=(Array)assembly.GetType("AtriKeys.BrushPath",true).GetField("Presets",Static).GetValue(null);
        var files=new[]{"sketch","lash","marker","block","plane","spray","blend","hair","dry","arc","water","glint","halftone",
            "qs-sketch","qs-arc","qs-lash","qs-flat","qs-plane","qs-veil","qs-water","qs-air","qs-soft","qs-hair","qs-light","qs-ice"};
        var labels=new[]{"素描铅笔","柔锋主线","薄涂叠色","硬边铺色","扁锋塑形","柔光喷枪","局部晕染",
            "主次发丝","枯墨飞白","长弧勾线","柔边水彩","碎光扁笔","漫画网点",
            "起稿铅笔","轮廓勾线","眼线睫毛","底色平涂","阴影扁笔","半透明叠色","混色水彩","柔边喷枪","边缘模糊","双线发丝","头发高光","虹膜光点"};
        Check(studies.Length==files.Length+7,"Missing old captures or practice brushes");
        Check(paths.Length==7,"expected all seven editor paths, including the simulated meteor");
        var painted=new HashSet<int>{4,6,10,11,13,14,15,16,17,18,19,20,21,22,23,24};
        for(int i=0;i<files.Length;i++)
        {
            int mode=i==7?5:i==1?6:0;
            int pattern=(int)trial.GetMethod("Pattern",Static).Invoke(null,new object[]{i});
            Check(pattern==mode,"wrong measured path for study "+i);
            string name="sai-"+files[i]+".png";
            int[] expected;
            using(var stream=assembly.GetManifestResourceStream("AtriKeys.brushes."+name))
                expected=NativePixels(new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0]);
            var study=studies.GetValue(i);
            Check((string)study.GetType().GetField("Name",Instance).GetValue(study)==labels[i],
                name+" assigned to the wrong brush");
            var source=study.GetType().GetField("Trial",Instance).GetValue(study);
            Check(source!=null&&((string)trial.GetField("Input",Instance).GetValue(source)).Contains("连续压感"),
                name+" missing continuous pen pressure");
            var sample=(BitmapSource)study.GetType().GetProperty("Sample",Instance).GetValue(study,null);
            Compare(NativePixels(sample),expected,name+" gallery still");
            var plan=planType.GetMethod("For",Static).Invoke(null,new[]{study});
            var motion=Activator.CreateInstance(motionType,Instance,null,new[]{plan},null);
            var draw=motionType.GetMethod("Frame",Instance);
            Func<double,int[]> frame=t=>NativePixels((BitmapSource)draw.Invoke(motion,new object[]{t}));
            var start=frame(0);
            if(painted.Contains(i))
            {
                using(var stream=assembly.GetManifestResourceStream("AtriKeys.brushes.sai-"+files[i]+".paper.png"))
                    Compare(start,NativePixels(new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0]),name+" original painted paper");
                if(i==11)Check((start[0]&0xffffff)==0x29334e,name+" missing the dark glint background");
                else Check(HasInk(start),name+" painted paper is blank");
                if(i==24)
                {
                    int left=0,right=0;
                    for(int p=0;p<start.Length;p++)if(start[p]!=expected[p]){if(p%540<270)left++;else right++;}
                    Check(left==0&&right>500,"iris trial must keep the left eye intact and light up the right one");
                }
                if(i==14)
                {
                    int top=0,bottom=0;
                    for(int y=2;y<234;y++)
                    {
                        int v=(start[y*540+270]&255)-(expected[y*540+270]&255);
                        if(y<117)top+=v;else bottom+=v;
                    }
                    Check(top>0&&Math.Abs(bottom-top)<top*.08,"joined arc must preserve the width of the continuous line");
                }
                var inkType=assembly.GetType("AtriKeys.BrushInk",true);
                var ink=Activator.CreateInstance(inkType,Instance,null,new object[]{study,540,234},null);
                Func<int[]> pad=()=> (int[])inkType.GetMethod("Snapshot",Instance).Invoke(ink,null);
                int[] paperPixels=Array.ConvertAll(start,c=>c&0xffffff);
                Compare(pad(),paperPixels,name+" freehand starts on the measured paper");
                inkType.GetMethod("Begin",Instance).Invoke(ink,new object[]{240.0,106.0,.8});
                inkType.GetMethod("Line",Instance).Invoke(ink,new object[]{302.0,131.0,.75});
                Check(Difference(pad(),paperPixels)>0,name+" freehand stroke has no effect");
                inkType.GetMethod("Clear",Instance).Invoke(ink,null);
                Compare(pad(),paperPixels,name+" cleared freehand restores the measured paper");
            }
            else Check(!HasInk(start)&&start[0]==expected[0],name+" starts on the original paper");
            CheckTiming((int[])planType.GetField("Visits",Instance).GetValue(plan),start,expected,name);
            var early=frame(.31);
            var late=frame(.68);
            Check(HasInk(early)&&Difference(start,early)>0&&Difference(early,late)>0&&Difference(late,expected)>0,
                name+" distinct intermediate frames");
            Compare(frame(1),expected,name+" motion endpoint");
            Compare(frame(.31),early,name+" rewind");
            if(i==7)HairStrands(start,early,late,expected);
            Compare(frame(1),expected,name+" replay endpoint");
            for(int j=0;j<paths.Length;j++)
            {
                var preset=paths.GetValue(j);
                Check((bool)preset.GetType().GetMethod("HasTrial",Instance).Invoke(preset,new[]{study})==(j+1==mode),
                    name+" wrong trial status for preset "+(j+1));
            }
            // The meteor remains available as a procedural gesture even though
            // there is no longer a measured star-stamp brush in the gallery.
            var meteor=paths.GetValue(6);
            var simulation=meteor.GetType().GetMethod("Render",Instance).Invoke(meteor,new[]{null,null,study});
            var simulated=(int[])planType.GetField("Ink",Instance).GetValue(simulation);
            Check(Difference(simulated,(int[])planType.GetField("Paper",Instance).GetValue(simulation))>0 &&
                Difference(simulated,expected)>0,name+" simulated meteor is blank or uses the measured path");
            if(mode==0)continue;
            var path=paths.GetValue(mode-1);
            var comparison=path.GetType().GetMethod("Render",Instance).Invoke(path,new[]{null,null,study});
            var playback=Activator.CreateInstance(motionType,Instance,null,new[]{comparison},null);
            Compare(NativePixels((BitmapSource)draw.Invoke(playback,new object[]{.31})),early,name+" comparison in motion");
            Compare(NativePixels((BitmapSource)draw.Invoke(playback,new object[]{1d})),expected,name+" comparison endpoint");
        }
    }

    // Feed the demo's pressure packets independently to a freehand pen. The
    // still, replay endpoint and new stroke must share a native recipe.
    static void TestPractice(Assembly assembly)
    {
        var practice=assembly.GetType("AtriKeys.PracticeTrial",true);
        var brush=assembly.GetType("AtriKeys.BrushInk",true);
        var planType=assembly.GetType("AtriKeys.InkPlan",true);
        var motionType=assembly.GetType("AtriKeys.InkMotion",true);
        var recipes=(Array)assembly.GetType("AtriKeys.MeasuredBrush",true).GetField("Recipes",Static).GetValue(null);
        for(int i=25;i<studies.Length;i++)
        {
            var study=studies.GetValue(i);
            var type=study.GetType();
            string name=(string)type.GetField("Name",Instance).GetValue(study);
            Check(!(bool)type.GetProperty("HasPathTrial",Instance).GetValue(study,null)
                &&type.GetField("Trial",Instance).GetValue(study)==null,name+" borrowed a SAI2 capture");
            var native=recipes.GetValue(i);
            double size=(int)native.GetType().GetField("Diameter",Instance).GetValue(native)/10.0;
            Check((string)type.GetField("Size",Instance).GetValue(study)==size.ToString(System.Globalization.CultureInfo.InvariantCulture)+" px",
                name+" diameter differs from native export");
            var still=NativePixels((BitmapSource)type.GetProperty("Sample",Instance).GetValue(study,null));
            var plan=planType.GetMethod("For",Static).Invoke(null,new[]{study});
            var motion=Activator.CreateInstance(motionType,Instance,null,new[]{plan},null);
            Func<double,int[]> frame=t=>NativePixels((BitmapSource)motionType.GetMethod("Frame",Instance).Invoke(motion,new object[]{t}));
            var start=frame(0); var middle=frame(.54);
            Check(start[3*540+3]==start[230*540+3]&&start[3*540+3]==start[230*540+536],
                name+" has inconsistent paper in the letterbox margins");
            CheckTiming((int[])planType.GetField("Visits",Instance).GetValue(plan),start,still,name);
            Check(Difference(start,middle)>100&&Difference(middle,still)>100,name+" replay did not advance");
            Compare(frame(1),still,name+" local replay endpoint");
            var pad=Activator.CreateInstance(brush,Instance,null,new object[]{study,540,234},null);
            var gesture=Activator.CreateInstance(practice,Instance,null,new object[]{i},null);
            foreach(object point in (System.Collections.IEnumerable)practice.GetField("path",Instance).GetValue(gesture))
            {
                var packet=point.GetType();
                Func<string,double> read=key=>(double)packet.GetProperty(key,Instance).GetValue(point,null);
                var draw=brush.GetMethod((bool)packet.GetField("Begin",Instance).GetValue(point)?"Begin":"Line",Instance);
                draw.Invoke(pad,new object[]{read("X")*540,read("Y")*234,read("Pressure")});
            }
            var pixels=(int[])brush.GetMethod("Snapshot",Instance).Invoke(pad,null);
            Compare(pixels,Array.ConvertAll(still,color=>color&0xffffff),name+" freehand vs gallery");
        }
    }

    static int[] BenchPixels(Assembly assembly,string name)
    {
        using(var stream=assembly.GetManifestResourceStream("AtriKeys.brushes."+name))
        {
            if(stream==null)throw new FileNotFoundException(name);
            return NativePixels(new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad).Frames[0]);
        }
    }

    // A scene must reproduce that scene's own SAI2 paper and ink, not the
    // original gallery sample. Read each expected PNG independently of the UI.
    static void TestBenchTrials(Assembly assembly)
    {
        var paths=(Array)assembly.GetType("AtriKeys.BrushPath",true).GetField("Bench",Static).GetValue(null);
        var sceneType=assembly.GetType("AtriKeys.BenchScene",true);
        var motionType=assembly.GetType("AtriKeys.InkMotion",true);
        var draw=motionType.GetMethod("Frame",Instance);
        var render=sceneType.GetMethod("Render",Instance);
        var measured=sceneType.GetMethod("Measured",Instance);
        for(int path=7;path<=8;path++)
        {
            var preset=paths.GetValue(path);
            int rgb=path==7?0x647caa:0xf3b5a2;
            string scene=path==7?"fold":"skin";
            Func<int,double,int,int,object> create=(size,power,color,ground)=>Activator.CreateInstance(
                sceneType,Instance,null,new object[]{preset,null,size,power,color,ground},null);
            var original=create(0,1d,rgb,-1);
            var modified=new[]{create(31,1d,rgb,-1),create(0,.7,rgb,-1),create(0,1d,0x123456,-1),create(0,1d,rgb,0xfff7ee)};
            int priorFailures=failures;
            for(int i=0;i<studies.Length;i++)
            {
                string name="sai-bench-"+scene+"-"+i.ToString("00");
                var study=studies.GetValue(i);
                var args=new object[]{null,null,study};
                if(i>=25)
                {
                    Check(measured.Invoke(original,args)==null,name+" inherited an old SAI2 scene");
                    continue;
                }
                Check(measured.Invoke(original,args)!=null,name+" missing measured scene");
                for(int j=0;j<modified.Length;j++)
                    Check(measured.Invoke(modified[j],args)==null,name+" edited control "+j+" kept a measured label");
                var plan=render.Invoke(original,new object[]{null,null,study,System.Threading.CancellationToken.None});
                var motion=Activator.CreateInstance(motionType,Instance,null,new[]{plan},null);
                Func<double,int[]> frame=t=>NativePixels((BitmapSource)draw.Invoke(motion,new object[]{t}));
                var start=BenchPixels(assembly,name+".paper.png");
                var finish=BenchPixels(assembly,name+".png");
                Compare(frame(0),start,name+" paper");
                CheckTiming((int[])plan.GetType().GetField("Visits",Instance).GetValue(plan),start,finish,name);
                var middle=frame(.5);
                Check(Difference(start,middle)>0&&Difference(middle,finish)>0,name+" no moving frame");
                Compare(frame(1),finish,name+" endpoint");
                Compare(frame(0),start,name+" rewind");
                Compare(frame(1),finish,name+" replay endpoint");
            }
            Console.WriteLine("{0} Bench {1}, 25 measured and 7 simulated brushes, parameter fallback and replay",
                failures==priorFailures?"PASS":"FAIL",scene);
        }
    }

    static void TestLab(Assembly assembly)
    {
        var type=assembly.GetType("AtriKeys.StrokePad",true);
        var pad=(FrameworkElement)Activator.CreateInstance(type,true);
        var bounds=new Rect(0,0,960,416);
        pad.Measure(bounds.Size);
        pad.Arrange(bounds);
        Func<string,object[],object> call=(name,args)=>type.GetMethod(name,Instance).Invoke(pad,args);
        Func<string> trace=()=>(string)call("Serialize",null);
        Func<int[]> pixels=()=>Pixels((BitmapSource)call("Snapshot",null));
        var recipe=type.GetProperty("Recipe",Instance).GetValue(pad,null);
        recipe.GetType().GetField("Minimum",Instance).SetValue(recipe,0d);
        Action<double,int> dot=(x,time)=>{
            var point=new Point(x,210);
            call("Start",new object[]{point,0d,(byte)2,time});
            call("Record",new object[]{point,1d,time+10,false});
            call("Finish",null);
        };
        dot(300,0);
        var first=trace();
        var original=pixels();
        Check(original[210*960+300]!=0xffffff,"stationary rise in pressure left no ink");
        dot(710,200);
        var both=trace();
        call("Clear",null);
        Check((bool)type.GetProperty("CanUndo",Instance).GetValue(pad,null),"clear lost undo");
        call("Undo",null);
        Check(trace()==both,"undo clear lost pen data");
        call("Pattern",new object[]{0});
        call("Pattern",new object[]{2});
        call("Undo",null);
        Check(trace()==both,"undo pattern lost pen data");
        call("Restore",new object[]{first});
        dot(560,500);
        var edited=trace();
        call("Clear",null);
        call("Undo",null);
        Check(trace()==edited,"undo clear lost the updated gesture");
        call("Undo",null);
        Check(trace()==first,"a new stroke should undo before a loaded gesture");
        call("Undo",null);
        Check(trace()==both,"undo loaded gesture lost pen data");
        call("Undo",null);
        Check(trace()==first&&Difference(original,pixels())==0,"undo after replacement lost original stroke");

        // The library card uses a thumbnail; its PNG should use the same full render as the editor.
        var draft=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"local-brush.saitri");
        var storage=assembly.GetType("AtriKeys.LabStorage",true);
        storage.GetMethod("Store",Static).Invoke(null,new object[]{draft,"Synthetic",recipe,both,false});
        var saved=storage.GetMethod("Read",Static).Invoke(null,new object[]{draft});
        Check((string)saved.GetType().GetField("Data",Instance).GetValue(saved)==both,"draft lost pressure or timing");
        var asset=assembly.GetType("AtriKeys.StudioWindow",true).GetMethod("LocalAsset",Static)
            .Invoke(null,new object[]{draft,true,"Synthetic"});
        var export=(BitmapSource)asset.GetType().GetProperty("PngSource",Instance).GetValue(asset,null);
        string file=Path.ChangeExtension(draft,"png");
        assembly.GetType("AtriKeys.BrushExchange",true).GetMethod("SavePng",Static).Invoke(null,new object[]{file,export});
        using(var stream=File.OpenRead(file))
            export=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        call("Pattern",new object[]{0});
        Check(export.PixelWidth==960&&export.PixelHeight==416&&Difference(Pixels(export),pixels())==0,
            "library exported a thumbnail or a different stroke");
    }

    // With 64 simultaneous WPF playbacks, the last card can still be mid-stroke
    // after a fixed delay. Wait for real endpoints without forcing a frame or
    // accepting a single pixel of difference. A stalled clock fails the test.
    static void AwaitEndpoints(FrameworkElement[,] views)
    {
        var phase=(DependencyProperty)paper.GetField("ProgressProperty",Static).GetValue(null);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        Pump(25); // allow Loaded and the first render to schedule playback
        foreach(var view in views)
            while((double)view.GetValue(phase)<1)
            {
                if(timer.ElapsedMilliseconds>5000)throw new TimeoutException("Stroke never reached the endpoint.");
                Pump(25);
            }
    }

    static void TestSize(Window host, int w, int h)
    {
        var grid = new Grid { Width=w, Height=h, HorizontalAlignment=HorizontalAlignment.Left,
            VerticalAlignment=VerticalAlignment.Top };
        var views = new FrameworkElement[studies.Length,3];
        var labels = new string[studies.Length];
        var expected = new int[studies.Length][];
        for (int i=0;i<studies.Length;i++)
        {
            object study=studies.GetValue(i);
            labels[i]=w+"x"+h+" "+(string)study.GetType().GetField("Name",Instance).GetValue(study);
            views[i,0]=Create(study,true,false);
            views[i,1]=Create(study,false,false);
            views[i,2]=Create(study,false,true);
            for (int k=0;k<3;k++) grid.Children.Add(views[i,k]);
        }
        host.Content=grid;
        host.UpdateLayout();
        AwaitEndpoints(views);
        int priorFailures=failures;
        for (int i=0;i<studies.Length;i++)
        {
            expected[i]=Capture(views[i,0],w,h);
            Check(HasInk(expected[i]),labels[i]+" missing reference");
            if(i==4||i==6||i==10||i==11||i>=13)
            {
                var showBase=paper.GetMethod("ShowBase",Instance);
                showBase.Invoke(views[i,0],new object[]{true});
                Check(Difference(Capture(views[i,0],w,h),expected[i])>0,labels[i]+" before/after is identical");
                showBase.Invoke(views[i,0],new object[]{false});
                Compare(Capture(views[i,0],w,h),expected[i],labels[i]+" comparison restored original");
            }
            Compare(Capture(views[i,1],w,h),expected[i],labels[i]+" first card");
            Compare(Capture(views[i,2],w,h),expected[i],labels[i]+" first trial");
        }
        for (int i=0;i<studies.Length;i++)
            for (int k=1;k<=2;k++) replay.Invoke(views[i,k],null);
        Pump(420);
        for (int i=0;i<studies.Length;i++)
        {
            for (int k=1;k<=2;k++)
            {
                var mid=Capture(views[i,k],w,h);
                int changed=Difference(mid,expected[i]);
                Check(changed>0,labels[i]+(k==1 ? " card" : " trial")+" replay never changed");
                Check(HasInk(mid),labels[i]+(k==1 ? " card" : " trial")+" replay is blank at midpoint");
                if (changed>0 && HasInk(mid)) motionSamples++;
            }
        }
        AwaitEndpoints(views);
        for (int i=0;i<studies.Length;i++)
        {
            Compare(Capture(views[i,1],w,h),expected[i],labels[i]+" replayed card");
            Compare(Capture(views[i,2],w,h),expected[i],labels[i]+" replayed trial");
        }
        if(w==280)
        {
            var useChart=paper.GetMethod("UseChart",Instance);
            var retained=new HashSet<int>{1,3,5,6,8};
            for(int i=0;i<studies.Length;i++)
            {
                object study=studies.GetValue(i);
                bool available=(bool)study.GetType().GetProperty("HasChart",Instance).GetValue(study,null);
                Check(available==retained.Contains(i),labels[i]+" wrong legacy chart availability");
                var reference=views[i,0];
                useChart.Invoke(reference,new object[]{true});
                int[] chart=Capture(reference,w,h);
                if(!retained.Contains(i))
                {
                    Compare(chart,expected[i],labels[i]+" unexpected legacy chart");
                    continue;
                }
                Check(HasInk(chart)&&Difference(chart,expected[i])>0,labels[i]+" old chart unavailable");
                useChart.Invoke(reference,new object[]{false});
                Compare(Capture(reference,w,h),expected[i],labels[i]+" restore path trial");
            }
        }
        Console.WriteLine("{0} {1}x{2}, {3} brushes, {4} endpoint comparisons",
            failures==priorFailures?"PASS":"FAIL",w,h,studies.Length,4*studies.Length);
        host.Content=null;
    }

    [STAThread]
    static int Main()
    {
        try
        {
            // Render the real brush visuals even on a disconnected Windows desktop.
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable",true);
            var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            var assembly=Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SAITRI.exe"));
            Console.WriteLine("SAITRI {0}, animation enabled {1}", assembly.GetName().Version,SystemParameters.ClientAreaAnimation);
            paper=assembly.GetType("AtriKeys.BrushPaper",true);
            replay=paper.GetMethod("Replay",Instance);
            studies=(Array)assembly.GetType("AtriKeys.BrushStudy",true).GetField("All",Static).GetValue(null);
            TestSaiTrials(assembly);
            TestPractice(assembly);
            TestBenchTrials(assembly);
            TestLab(assembly);
            var host=new Window {
                WindowStyle=WindowStyle.None, ShowInTaskbar=false, ShowActivated=false, Opacity=0,
                WindowStartupLocation=WindowStartupLocation.Manual, Left=-20000, Top=-20000,
                Width=940,Height=350, ResizeMode=ResizeMode.NoResize
            };
            host.Activated+=delegate { activated=true; };
            host.PreviewGotKeyboardFocus+=delegate(object sender, KeyboardFocusChangedEventArgs e) { e.Handled=true; };
            host.Show();
            SwatchReplay.Test(assembly,host,Check,Pump);
            TestSize(host,280,164);
            TestSize(host,500,126);
            TestSize(host,900,320);
            Check(!activated,"isolated host activated");
            host.Close();
            app.Shutdown();
            Console.WriteLine("SUMMARY {0} checks, {1} bitmap comparisons, {2} of {3} pixels differ, {4} moving frames, {5} failures",
                checks,comparisons,mismatches,pixels,motionSamples,failures);
            return failures==0?0:1;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 2; }
    }
}
