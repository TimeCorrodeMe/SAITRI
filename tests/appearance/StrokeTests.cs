using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

internal static partial class Orbit
{
    static void StrokePlans(object catalog)
    {
        Func<string,string> title=value=>(string)Call(T("SaiGrid"),"DocumentTitle",value);
        Check(title("SAI - 画布1 (*)")==title("SAI - 画布1")&&title("SAI - 画布1 *")==title("SAI - 画布1"),
            "the first mark on a new SAI canvas is not a document switch");
        Check(title("SAI - 图 (2) (*)")!=title("SAI - 图 (3) (*)")&&title("SAI - 图 (2) (*)")=="SAI - 图 (2)",
            "keep file names and disambiguating suffixes");
        var pens=(IList)F(catalog,"All");
        var extra=(IList)F(catalog,"Erasers");
        var plan=New("OrbitPlan");
        Check(extra.Count==1&&(bool)F(extra[0],"Eraser")&&pens.Count==12,"SAI eraser available without altering brush catalog");
        Check((bool)Call(T("SaiGrid"),"StrokeTool",F(extra[0],"Sai"))&&
            !(bool)P(F(extra[0],"Sai"),"IsBrush"),"eraser allowed only by stroke tool route");
        Check(!(bool)Call(T("SaiGrid"),"StrokeTool",New("SaiTool")),"an unknown SAI tool is not a brush");
        var original=Call(catalog,"Home",plan) as IList;
        string id=(string)F(extra[0],"Id");
        Call(plan,"Assign",4,id);
        ((bool[])F(plan,"Once"))[4]=true;
        var home=(IList)Call(catalog,"Home",plan);
        Check(home[4]==extra[0]&&(bool)Call(plan,"Temporary",4,extra[0]),"explicit eraser on first page");
        Check(!(bool)Call(plan,"Temporary",4,original[4]),"a different brush cannot inherit a borrowed slot");
        Check(!(bool)Call(plan,"Temporary",8,extra[0]),"no later page borrowed by index");
        foreach(int count in new[]{4,6,8})
        foreach(bool left in new[]{false,true})
        {
            var settings=Call(plan,"Copy");
            int last=count-1;
            Set(settings,"Count",count);Set(settings,"Left",left);Set(settings,"Start",2);
            Call(settings,"Assign",last,id);
            var meter=New("OrbitMeter",settings,Call(catalog,"Home",settings));
            var center=(Point)P(meter,"Center");
            Action<Vector> trial=delta=>{
                Check((bool)Call(meter,"Begin",center,0,0),"begin calibration rehearsal");
                Call(meter,"Sample",center+delta,100,true);
            };
            for(int i=0;i<3;i++)trial(new Vector(0,1));
            for(int i=0;i<3;i++)trial(new Vector(90,0));
            var position=(Point)Call(New("OrbitLayout",settings),"PointAt",left?-360.0/count:360.0/count,94.0);
            trial(position-new Point(220,220));
            Check((int)F(meter,"preview")==last&&((string)F(meter,"last")).Contains("临时一笔"),
                "trial points to the mirrored, rotated home brush and identifies the loan");
            trial(new Vector(0,0));
            Check((int)F(meter,"preview")==-1&&(string)F(meter,"last")=="轻按","tap clears the previous preview");
            Call(meter,"Undo");
            Check((int)P(F(meter,"Calibration"),"Count")==5&&(int)F(meter,"preview")==-1,
                "step back discards only the last measurement");
        }
        Call(plan,"Assign",2,id);
        Check(!((bool[])F(plan,"Once"))[4]&&((bool[])F(plan,"Once"))[2],"borrow moves to the new slot");
        Call(plan,"Assign",2,F(pens[0],"Id"));
        Check(!(bool)Call(plan,"Temporary",2,pens[0]),"replacement clears previous borrow");
        ((bool[])F(plan,"Once"))[2]=true;
        Call(plan,"Assign",6,F(pens[1],"Id"));Call(plan,"Assign",2,F(pens[1],"Id"));
        Check((bool)Call(plan,"Temporary",6,pens[0])&&!(bool)Call(plan,"Temporary",2,pens[1]),"swapping pins carries both modes");
        Set(plan,"Count",4);
        Check(!(bool)Call(plan,"Temporary",6,pens[0]),"a hidden slot is suspended");
        Set(plan,"Count",8);
        Check((bool)Call(plan,"Temporary",6,pens[0]),"expanding to eight keeps its tool");
        var custom=New("OrbitTuning");Set(custom,"Travel",47);Set(custom,"Slop",9);Set(custom,"Hold",190);
        Set(plan,"Tuning",custom);
        var clone=Call(plan,"Copy");
        Call(clone,"Assign",6,null);
        Set(F(clone,"Tuning"),"Hold",200);
        Check((bool)Call(plan,"Temporary",6,pens[0])&&(int)F(custom,"Hold")==190,"draft owns both arrays and calibration");
        string file=Path.GetFullPath("stroke-plans.json");
        var book=New("OrbitBook",file,false);
        var shelf=Call(book,"Draft","test");
        ((IList)F(shelf,"Plans"))[0]=plan;
        Check((bool)Call(book,"SaveControls",shelf,0x71,0x72,0x7c,220),"persist alongside original bindings");
        string json=File.ReadAllText(file);
        Check(!json.Contains("Offset")&&!json.Contains("Crossings")&&!json.Contains("trace"),"no input path or durations persisted");
        var opened=New("OrbitBook",file,false);
        var read=Call(opened,"CurrentPlan","test");
        Check((bool)Call(read,"Temporary",6,pens[0])&&(int)F(F(read,"Tuning"),"Travel")==47,"per-plan controls survive reload");
        var defaultPlan=Call(opened,"CurrentPlan","other");
        Check(F(defaultPlan,"Tuning")==null&&!((bool[])F(defaultPlan,"Once")).Any(v=>v),"other library unaffected");
        Set(custom,"Slop",99);
        Check(!(bool)Call(book,"SaveControls",shelf,0x71,0x72,0x7c,220)&&File.ReadAllText(file)==json,"reject malformed tuning, preserve prior settings");
        File.WriteAllText(file,"{\"Open\":113,\"Libraries\":[{\"Scope\":\"old\",\"Plans\":[{\"Name\":\"legacy\",\"Zone\":1,\"Flick\":true}]}]}");
        var legacy=Call(New("OrbitBook",file,false),"CurrentPlan","old");
        Check((string)F(legacy,"Name")=="legacy"&&F(legacy,"Tuning")==null&&
            !((bool[])F(legacy,"Once")).Any(v=>v)&&(double)F(New("OrbitLayout",legacy),"FlickDistance")==52,"accept legacy JSON without rewriting");
    }

    static void MeasureGestures()
    {
        var cal=New("OrbitCalibration");
        Func<int,int,int,bool> input=(x,y,ms)=>{
            int start=Int32.MaxValue-8;
            Check((bool)Call(cal,"Start",start),"begin measurement");
            Call(cal,"Move",new Vector(x*.52,y*.52),unchecked(start+ms/2),false);
            return (bool)Call(cal,"Move",new Vector(x,y),unchecked(start+ms),true);
        };
        Check(!input(2,2,6)&&!input(0,0,350)&&!input(20,0,86)&&(int)P(cal,"Count")==0,"reject pulses, holds and moving taps");
        Check(input(4,1,99)&&input(-1,0,116)&&input(1,-2,105),"three natural taps");
        Check((int)P(cal,"TapMs")==105,"median tap time");
        Check(!input(0,0,102)&&!input(22,0,100)&&!input(64,0,700),"short or slow swipes stay at this step");
        Call(cal,"Start",0);Call(cal,"Move",new Vector(128,0),52,false);
        Check(!(bool)Call(cal,"Move",new Vector(47,0),90,true),"returning toward center cannot become a sample");
        Check(input(-100,0,140)&&input(115,0,144)&&input(0,-90,180),"six accepted");
        var result=P(cal,"Result");
        Check((bool)Call(result,"Valid")&&(int)F(result,"Slop")==9&&(int)F(result,"Travel")==45&&(int)F(result,"Hold")==180,
            "noise margin, median reach and first crossings");
        Check(!(bool)Call(cal,"Start",900),"completed measurements are locked");
        Call(cal,"Undo");Check(!(bool)P(cal,"Done")&&P(cal,"Result")==null&&input(0,-90,180),"undo one sample");
        Check((int)F(Call(result,"Adjusted",0,1),"Hold")==190&&(int)F(result,"Hold")==180,"manual change is independent");
        Check(Call(result,"Adjusted",1,-18)==null&&Call(result,"Adjusted",2,-3)==null,"manual ranges stay separate");
        foreach(int size in new[]{-1,0,1})
        foreach(int zone in new[]{-1,0,1})
        foreach(double dpi in new[]{1,1.25,1.5,2.0,2.5})
        {
            var plan=New("OrbitPlan");Set(plan,"Tuning",result);Set(plan,"Flick",true);Set(plan,"Zone",zone);Set(plan,"RingSize",size);
            double units=dpi*(440.0+size*72)/440.0;
            Func<double,int,string> read=(dip,time)=>Call(New("OrbitPress",plan,true,220,0),"Sample",new Vector(0,-dip*dpi/units),true,time).ToString();
            Check(read(8.9,100)=="Previous"&&read(10,100)=="Cancel","calibrated tremor independent of dpi");
            Check(read(44,102)=="Cancel"&&read(45.1,101)=="Flick","travel independent of zone, scale and wheel size");
            Check(read(0,179)=="Previous"&&read(0,180)=="Ring","actual hold threshold");
        }
        foreach(int peak in new[]{0,4,12,19})
        foreach(int len in new[]{38,61,136,290})
        foreach(int delay in new[]{30,90,200,319})
        {
            cal=New("OrbitCalibration");
            for(int j=0;j<3;j++)Check(input(peak,0,90+j*20),"tap set");
            for(int j=0;j<3;j++)Check(input(len,j,delay),"travel set");
            var recommendation=P(cal,"Result");
            Check((bool)Call(recommendation,"Valid")&&(int)F(recommendation,"Slop")>peak&&
                (int)F(recommendation,"Travel")<len&&(int)F(recommendation,"Hold")>130,"recommendation replays measured input");
        }
    }

    static void SingleStroke()
    {
        var sensor=New("OrbitContact");
        Func<bool,bool,bool,bool,string> step=(valid,down,capture,inside)=>Call(sensor,"Read",valid,down,capture,inside).ToString();
        Check(step(true,false,false,true)=="Ready"&&step(true,false,false,false)=="Ready","hover and approaching do not spend a loan");
        Check(step(true,true,false,true)=="Drawing"&&step(true,true,false,false)=="Drawing","drag through canvas edge");
        Check(step(true,false,false,false)=="Return","button release returns once");
        Check(step(true,true,false,true)=="Cancel","second press cancels delayed switch");
        sensor=New("OrbitContact");
        Check(step(true,true,false,false)=="Cancel"&&step(true,false,false,true)=="Cancel","panel clicks never draw");
        sensor=New("OrbitContact");
        Call(sensor,"Edge",true);Call(sensor,"Edge",false);
        Check(step(true,false,false,true)=="Return","a dot can fit between two timer samples");
        sensor=New("OrbitContact");
        Call(sensor,"Edge",true);
        Check(step(true,false,true,true)=="Drawing"&&step(true,false,false,true)=="Drawing","hold through capture transition");
        Call(sensor,"Edge",false);
        Check(step(true,true,false,true)=="Drawing"&&step(true,false,false,true)=="Return","both capture and primary button must finish");
        sensor=New("OrbitContact");
        Call(sensor,"Edge",true);Call(sensor,"Edge",false);Call(sensor,"Edge",true);
        Check(step(true,true,true,true)=="Cancel","two strokes inside one sample cannot restore late");
        sensor=New("OrbitContact");
        Check(step(true,true,true,true)=="Drawing"&&step(false,false,false,true)=="Cancel","focus lost mid-stroke");
    }

    static void StrokeEditor(FrameworkElement editor,Action<string,int,int> shot)
    {
        var wheel=F(editor,"wheel");
        Action<string> click=name=>{editor.UpdateLayout();Click(editor,name);editor.UpdateLayout();};
        click("临时用一笔");click("选择 3 号位临时工具");click("借用 测试橡皮");
        var eraser=Call(wheel,"Item",2);
        Check((bool)F(eraser,"Eraser")&&(bool)Call(P(editor,"Plan"),"Temporary",2,eraser),"eraser has its own page-one slot");
        click("切换 5 号位临时用笔");Call(wheel,"Indicate",2);
        Check((int)P(wheel,"Pages")==1,"borrow editor targets page one only");
        shot("loan-dark",1170,756);shot("loan-small",810,544);
        click("返回布局");Check((int)P(wheel,"Pages")>1,"normal paging restored");
        click("还原更改");
        click("手势校准");shot("measure-start",1120,760);
        var surface=F(editor,"tuning");
        Func<Point> center=()=>(Point)P(surface,"Center");
        Check(!(bool)Call(surface,"Begin",new Point(0,0),0,123),"ignore presses outside hub");
        Call(surface,"Begin",center(),0,0);Call(editor,"EndTrial");
        Check(!(bool)P(surface,"Busy")&&!(bool)P(F(surface,"Calibration"),"Done"),"deactivation cancels current sample");
        Action<int,int,int> gesture=(x,y,ms)=>{
            var c=center();
            Check((bool)Call(surface,"Begin",c,0,0),"start a local sample");
            Call(surface,"Sample",c+new Vector(x,y),ms,true);
        };
        gesture(2,2,112);
        Check(!(bool)Call(surface,"Begin",center(),-1,0)&&!(bool)Call(surface,"Begin",center(),124,0),
            "do not mix mouse, stylus and keyboard samples");
        gesture(0,-1,121);gesture(2,-2,96);
        shot("measure-reach",810,544);
        gesture(80,-30,129);gesture(72,47,131);gesture(-10,93,109);
        Check((bool)P(F(surface,"Calibration"),"Done")&&!(bool)F(editor,"dirty"),"recommendation is not applied automatically");
        gesture(102,0,94);shot("measure-result",1180,800);
        Check(((TextBlock)F(editor,"message")).Text.Contains("快划"),"test the real classifier before accepting");
        click("重做上次");gesture(-17,94,104);click("采用并开启快划");
        Check((bool)F(editor,"dirty")&&F(editor,"tuning")==null&&F(P(editor,"Plan"),"Tuning")!=null,"adoption stays in the draft");
        int before=(int)P(editor,"Delay");click("增大长按时长");
        Check((int)P(editor,"Delay")==before+10,"fine adjust time");
        click("恢复原始手感");Check(F(P(editor,"Plan"),"Tuning")==null&&(bool)F(P(editor,"Plan"),"Flick"),"reset controls keeps existing quick action");
        click("还原更改");click("布局与键位");
        Check(!(bool)F(editor,"dirty")&&!(bool)F(P(editor,"Plan"),"Flick"),"draft discarded completely");
    }
}
