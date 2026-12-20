using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

// Exercise the real trial controls offscreen in an isolated test directory.
static class BenchTrial
{
    const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    static FrameworkElement shell,page;
    static T Field<T>(object source,string name)
    {return (T)source.GetType().GetField(name,Instance).GetValue(source);}
    static void Check(bool ok,string reason)
    {if(!ok)throw new InvalidOperationException(reason);}

    static IEnumerable<T> Children<T>(DependencyObject parent) where T:DependencyObject
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
        {
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is T)yield return (T)child;
            foreach(var item in Children<T>(child))yield return item;
        }
    }
    static T Control<T>(string name) where T:FrameworkElement
    {
        var c=Children<T>(page).Single(b=>AutomationProperties.GetName(b)==name);
        Rect bounds=c.TransformToAncestor(shell).TransformBounds(new Rect(c.RenderSize));
        Check(bounds.Width>16&&bounds.Height>=20&&new Rect(shell.RenderSize).Contains(bounds),
            name+" clipped at "+shell.RenderSize);
        return c;
    }
    static void Click(string name)
    {Control<Button>(name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));}
    static void Ready(string text,int expected=4)
    {
        var timeout=DateTime.UtcNow.AddSeconds(8);
        do
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
            shell.Measure(new Size(760,520));
            shell.Arrange(new Rect(0,0,760,520));
            shell.UpdateLayout();
            if(Control<Button>("重播对比笔迹").IsEnabled&&Children<TextBlock>(page).Count(t=>t.Text==text)==expected)return;
            Thread.Sleep(10);
        }while(DateTime.UtcNow<timeout);
        throw new Exception("Trial did not finish with "+expected+" labels of "+text);
    }

    static void CheckFrames(Assembly assembly,int count)
    {
        var type=assembly.GetType("AtriKeys.PatternPaper",true);
        var phase=(DependencyProperty)type.GetField("Phase",Static).GetValue(null);
        var cards=Children<FrameworkElement>(page).Where(c=>c.GetType()==type).ToArray();
        Check(cards.Length==count,"Missing scene cards");
        var before=Control<Button>("对比落笔前");
        var after=Control<Button>("对比落笔后");
        Check(AutomationProperties.GetItemStatus(after)=="已选择","Scene opened on the bare paper");
        Click("对比落笔前");
        Check(AutomationProperties.GetItemStatus(before)=="已选择"&&cards.All(c=>(double)c.GetValue(phase)==0),
            "Not all cards rewound to the ground");
        Click("对比落笔后");
        Check(cards.All(c=>(double)c.GetValue(phase)==1),"Not all cards restored the ink");
        Click("重播对比笔迹");
        Check(cards.All(c=>(double)c.GetValue(phase)==0),"Replay skipped the first frame");
        Click("对比落笔后");
    }

    static void AllScenes(Assembly assembly,Window studio,IList all,IList set)
    {
        var find=assembly.GetType("AtriKeys.BenchMeasured",true).GetMethod("Find",Static);
        var open=studio.GetType().GetMethod("ShowStudyCompare",Instance);
        for(int start=0;start<all.Count;start+=4)
        {
            set.Clear();
            for(int i=start;i<Math.Min(start+4,all.Count);i++)set.Add(all[i]);
            open.Invoke(studio,new object[]{set});
            page=Field<FrameworkElement>(studio,"comparePage");
            int native=Math.Max(0,Math.Min(set.Count,25-start));
            Ready(native==0?"本地模拟":"SAI2 实测",native==0?set.Count:native);
            Check(Children<TextBlock>(page).Count(t=>t.Text=="本地模拟")==set.Count-native,
                "Practice preview was labelled as a SAI2 sample");
            foreach(var scene in new[]{"衣褶","肤色"})
            {
                Click("对比"+scene);
                Ready(native==0?"本地模拟":"SAI2 实测",native==0?set.Count:native);
                Check(Children<TextBlock>(page).Count(t=>t.Text=="本地模拟")==set.Count-native,
                    "Practice scene was labelled as a SAI2 sample");
                CheckFrames(assembly,set.Count);
                var cards=Children<FrameworkElement>(page).Where(c=>c.GetType().Name=="PatternPaper").ToArray();
                for(int j=0;j<cards.Length;j++)
                {
                    var expected=find.Invoke(null,new object[]{scene,start+j});
                    var actual=Field<object>(Field<object>(cards[j],"motion"),"plan");
                    if(j>=native)
                    {
                        Check(expected==null&&Field<int[]>(actual,"Changed").Length>100,
                            "Local practice scene missing or borrowed a reference");
                        continue;
                    }
                    Check(expected!=null&&Field<int[]>(actual,"Ink").SequenceEqual(Field<int[]>(expected,"Ink")),
                        "Wrong scene on brush "+(start+j)+" "+scene);
                }
            }
            Click("返回画笔");
        }
    }

    // Exercise mixed sources without launching SAI2 or changing a real library.
    static void MixedSources(Assembly assembly,Window studio)
    {
        var recipes=(Array)assembly.GetType("AtriKeys.MeasuredBrush").GetField("Recipes",Static).GetValue(null);
        var recipe=recipes.GetValue(14);
        var tool=(string)recipe.GetType().GetMethod("NativeTool",Instance).Invoke(recipe,new object[]{"自用勾线","",""});
        var practice=(string)recipe.GetType().GetMethod("NativeTool",Instance).Invoke(recipes.GetValue(26),
            new object[]{"个人提锋描线","",""});
        var folder=Directory.CreateDirectory(@"bench\settings\custool\nrm").FullName;
        File.WriteAllText(Path.Combine(folder,"_0.saitset"),"0=1\n.\n--EOF--\n");
        File.WriteAllText(Path.Combine(folder,"_1.saitgrp"),"name=U:测试\n0=1\n1=2\n2=3\n.\n--EOF--\n");
        File.WriteAllText(Path.Combine(folder,"1.saitdat"),tool);
        File.WriteAllText(Path.Combine(folder,"2.saitdat"),tool.Replace("自用勾线","改过笔径").Replace("cursize=I:120","cursize=I:170"));
        File.WriteAllText(Path.Combine(folder,"3.saitdat"),practice);
        var library=assembly.GetType("AtriKeys.SaiProfile").GetMethod("Load",Static).Invoke(null,new object[]{folder});
        studio.GetType().GetMethod("ShowBrushCompare",Instance).Invoke(studio,new[]{library,Field<object>(library,"Brushes")});
        page=Field<FrameworkElement>(studio,"comparePage");
        Ready("内置实测",1);
        Check(Children<TextBlock>(page).Count(t=>t.Text=="本地模拟")==1,
            "Imported practice preset did not retain its local demo");
        foreach(var scene in new[]{"衣褶","肤色"})
        {
            Click("对比"+scene);
            Ready("内置实测",1);
            Check(Children<TextBlock>(page).Count(t=>t.Text=="本地模拟")==2,
                "Resized tool or practice preset falsely marked as measured");
            CheckFrames(assembly,3);
        }
        Click("返回画笔");
    }

    [STAThread]
    static void Main()
    {
        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
        File.WriteAllText("窗口设置.ini","page=brushes\nmotion=reduced\ncompact=0\n");
        var assembly=Assembly.LoadFrom("SAITRI.exe");
        var usage=Activator.CreateInstance(assembly.GetType("AtriKeys.ShortcutUsage"),true);
        var studio=(Window)Activator.CreateInstance(assembly.GetType("AtriKeys.StudioWindow"),Instance,null,
            new object[]{usage,new Func<bool>(()=>false)},null);
        shell=(FrameworkElement)studio.Content;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        studio.GetType().GetMethod("FitWorkArea",Instance).Invoke(studio,new object[]{760d,520d});
        var study=assembly.GetType("AtriKeys.BrushStudy");
        var all=(IList)study.GetField("All",Static).GetValue(null);
        var set=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(study));
        foreach(int index in new[]{14,15,18,21})set.Add(all[index]);
        studio.GetType().GetMethod("ShowStudyCompare",Instance).Invoke(studio,new object[]{set});
        page=Field<FrameworkElement>(studio,"comparePage");
        Ready("SAI2 实测");
        foreach(string mode in new[]{"发束","眼线","衣褶","肤色","眼线"})Click("对比"+mode);
        Ready("本地模拟");
        Click("对比肤色");
        Ready("SAI2 实测");
        var size=Control<Slider>("试笔笔径");
        var pressure=Control<Slider>("试笔压感");
        Control<Button>("选择试笔笔色");Control<Button>("选择试笔底纸");
        for(int j=1;j<=26;j++)size.Value=j;
        Ready("26 px",5); // Four cards and the slider readout.
        Ready("本地模拟");
        Click("参数差异");
        shell.UpdateLayout();
        Check(Children<TextBlock>(page).Any(t=>t.Text.StartsWith("笔径　")&&t.Text.Contains("7.5 px")),
            "Original sizes were lost in the difference view");
        Click("参数差异");
        Click("重置试笔参数");
        Ready("SAI2 实测");
        pressure.Value=.65;
        Ready("本地模拟");
        Click("重置试笔参数");
        Ready("SAI2 实测");
        Check(size.Value==0&&pressure.Value==1,"Reset lost individual brush sizes");
        // Supply what the system colour picker would have returned, without opening a dialog.
        var controls=Children<Grid>(page).Single(c=>c.GetType().Name=="BenchControls");
        foreach(var field in new[]{"ink","paper"})
        {
            controls.GetType().GetField(field,Instance).SetValue(controls,0xb8cdef);
            Field<Action>(controls,"changed")();
            Ready("本地模拟");
            Click("重置试笔参数");
            Ready("SAI2 实测");
            Check(Field<int>(controls,field)==-1,"Reset did not restore "+field);
        }
        Click("对比原预览");
        Ready("SAI2 实测");
        Click("返回画笔");
        AllScenes(assembly,studio,all,set);
        MixedSources(assembly,studio);
        Console.WriteLine("PASS "+all.Count+" brushes on both scenes, native and simulated labels, rewind, replay and reset");

        var paths=(IList)assembly.GetType("AtriKeys.BrushPath").GetField("Bench",Static).GetValue(null);
        var scene=assembly.GetType("AtriKeys.BenchScene");
        Func<double,int,object> trial=(power,color)=>Activator.CreateInstance(scene,Instance,null,
            new object[]{paths[0],null,22,power,color,0xfff7ee},null);
        Func<object,int,object> draw=(s,id)=>scene.GetMethod("Render",Instance).Invoke(s,new object[]{null,null,all[id],CancellationToken.None});
        var target=draw(trial(1,0xa31a55),14);
        var ink=Field<int[]>(target,"Ink");
        var paper=Field<int[]>(target,"Paper");
        var visited=Field<int[]>(target,"Visits");
        Check(paper.All(p=>(p&0xffffff)==0xfff7ee)&&ink.Any(p=>(p&0xffffff)==0xa31a55),"Wrong foreground or paper");
        Check(Enumerable.Range(0,ink.Length).All(i=>(visited[i]!=0)==(ink[i]!=paper[i])),"Incomplete replay");
        Check(!ink.SequenceEqual(Field<int[]>(draw(trial(.5,0xa31a55),14),"Ink")),"Pressure curve has no effect");
        Check(!ink.SequenceEqual(Field<int[]>(draw(trial(1,0x226b99),14),"Ink")),"Ink control has no effect");
        Check(paper.SequenceEqual(Field<int[]>(draw(trial(1,0xa31a55),21),"Ink")),"Blur introduced colour on a blank ground");
        var skin=Activator.CreateInstance(scene,Instance,null,new object[]{paths[8],null,45,1d,0xf3b5a2,-1},null);
        Check(Field<int[]>(draw(skin,21),"Changed").Length>100,"The skin transition has no edge to blend");
        var packet=assembly.GetType("AtriKeys.PenPacket");
        var track=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(packet));
        foreach(var point in new[]{new[]{.1,.55,.1,0},new[]{.51,.26,.67,301},new[]{.91,.69,.22,687}})
            track.Add(Activator.CreateInstance(packet,Instance,null,
                new object[]{point[0],point[1],point[2],(int)point[3],(byte)2,point[3]==0},null));
        var data=(string)packet.GetMethod("Save",Static).Invoke(null,new object[]{track});
        Func<double,object> saved=power=>Activator.CreateInstance(scene,Instance,null,
            new object[]{null,data,26,power,0x5c6699,0xe8ecff},null);
        var recording=draw(saved(.55),14);
        Check(Field<int[]>(recording,"Paper").All(c=>(c&0xffffff)==0xe8ecff)
            &&Field<int>(saved(.55),"Duration")==687
            &&!Field<int[]>(recording,"Ink").SequenceEqual(Field<int[]>(draw(saved(1),14),"Ink")),
            "Paper and pressure controls failed on a recorded track");
        Console.WriteLine("PASS Trial scenes, race cancellation, size, pressure, colour, paper, blur, differences and source labels");
    }
}
