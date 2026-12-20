using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using F = BrushFixtures;

// Synthetic descriptors, PNGs and an unattached WPF tree. Never open a Photoshop
// connection or depend on the speed of the filesystem or the dispatcher.
static partial class PsGalleryTests
{
    const BindingFlags Flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static Assembly product;
    static Window studio;
    static Type App(string name){return product.GetType("AtriKeys."+name,true);}
    static object New(string name,params object[] args){return Activator.CreateInstance(App(name),Flags&~BindingFlags.Static,null,args,null);}
    static object Call(object obj,string name,params object[] args)
    {
        var type=obj as Type;
        return (type??obj.GetType()).GetMethod(name,Flags).Invoke(type==null?obj:null,args);
    }
    static object Field(object obj,string name){return obj.GetType().GetField(name,Flags).GetValue(obj);}
    static void Set(object obj,string name,object value){obj.GetType().GetField(name,Flags).SetValue(obj,value);}
    static void Check(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException(message);
        Console.WriteLine("PASS "+message);
    }

    static void Tips()
    {
        // The gallery must reach masks beyond the 512-asset import limit.
        var masks=Enumerable.Range(1,520).Select(i=>{
            var data=F.Join(new byte[]{36},F.Raw(i.ToString("D36")),new byte[264],
                F.Number(0),F.Number(0),F.Number(1),F.Number(2),new byte[]{0,8,0,17,221});
            return F.Join(F.Number(data.Length),data,new byte[2]);
        }).ToArray();
        var body=F.Join(masks);
        File.WriteAllBytes("tips.psp",F.Join(new byte[]{0,6,0,2},F.Raw("8BIMsamp"),F.Number(body.Length),body));
        var tips=(IDictionary)Call(App("PsCatalog"),"LoadTips","tips.psp");
        Check(tips.Count==520,"index sampled brushes beyond the import batch limit");
        var image=(BitmapSource)Call(tips[520.ToString("D36")],"Read");
        var pixels=new byte[8];
        image.CopyPixels(pixels,8,0);
        Check(image.IsFrozen&&image.PixelWidth==2&&pixels[3]==17&&pixels[7]==221,"seek and decode the final tip");
    }

    static void Cache()
    {
        var cache=New("StudioWindow+PsImages",2);
        var first=BitmapSource.Create(1,1,96,96,PixelFormats.Bgr32,null,new int[]{1},4);
        var next=BitmapSource.Create(1,1,96,96,PixelFormats.Bgr32,null,new int[]{2},4);
        first.Freeze();next.Freeze();
        var gate=new ManualResetEventSlim();
        Func<BitmapSource> old=delegate{gate.Wait();return first;};
        Func<BitmapSource> fresh=()=>next;
        Func<string,Func<BitmapSource>,Task<BitmapSource>> get=(key,read)=>
            (Task<BitmapSource>)Call(cache,"Get",key,read);
        var pending=get("A",old);
        try
        {
            Check(pending==get("A",fresh),"share an unfinished decode");
            Call(cache,"Remove","A");
            Check(get("A",fresh).Result==next,"a replaced PNG bypasses its old unfinished read");
        }
        finally{gate.Set();}
        Check(pending.Result==first&&get("A",old).Result==next,"late completion cannot replace a new image");
        var b=get("B",fresh);
        get("A",fresh);get("C",fresh);
        Check(b!=get("B",fresh),"evict least recently viewed thumbnail");
    }

    static Task<BitmapSource> Image(object pen,int size)
    {
        return (Task<BitmapSource>)Call(studio,"LoadPsImage",pen,size);
    }

    static void Layout()
    {
        var shell=(FrameworkElement)studio.Content;
        shell.Measure(new Size(1180,800));
        shell.Arrange(new Rect(0,0,1180,800));
        shell.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background,new Action(delegate{}));
    }

    static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
        Layout();
    }

    static void Capture(string name,int width,int height)
    {
        var root=(FrameworkElement)studio.Content;
        root.Measure(new Size(width,height));
        root.Arrange(new Rect(0,0,width,height));
        root.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background,new Action(delegate{}));
        root.UpdateLayout();
        var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        image.Render(root);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var stream=File.Create(name+".png"))png.Save(stream);
        var panel=(Grid)Field(studio,"psPage");
        foreach(string id in new[]{"psFavorites","psRecent","psReturn","psBatch","psAuto","psGroupButton"})
        {
            var button=(Button)Field(studio,id);
            var pos=button.TranslatePoint(new Point(),panel);
            Check(pos.X>=-1&&pos.X+button.ActualWidth<=panel.ActualWidth+1&&button.ActualHeight>15&&
                pos.Y+button.ActualHeight<=((ScrollViewer)Field(studio,"psScroll")).TranslatePoint(new Point(),panel).Y,
                "visible Photoshop control "+id+" at "+width);
        }
    }

    static void ShelfIdentity(string path,IList all)
    {
        Func<IList> empty=()=>(IList)Activator.CreateInstance(all.GetType());
        Func<string,string,bool,object> preset=(uid,key,temporary)=>{
            var p=New("PsPreset");
            Set(p,"Uid",uid);Set(p,"Key",key);Set(p,"Name","圆笔");Set(p,"Group","常用");Set(p,"LiveOnly",temporary);
            return p;
        };
        File.WriteAllText(path,"favorites\nrecent\n");
        var shelf=New("PsShelf");var first=empty();
        var a=preset("stable","0",false);
        var b=preset("repeat","b",false);
        var c=preset("repeat","c",false);
        first.Add(a);first.Add(b);first.Add(c);Call(shelf,"Bind",first);
        Check((bool)Call(shelf,"ToggleFavorite",a)&&(bool)Call(shelf,"ToggleFavorite",b)&&(bool)Call(shelf,"Record",c),
            "presets with duplicate names and duplicate UIDs keep distinct identities");
        var second=empty();
        var renamed=preset("stable","changed",false);Set(renamed,"Name","重命名");Set(renamed,"Group","别组");
        var newB=preset("repeat","b",false);var newC=preset("repeat","c",false);
        second.Add(newC);second.Add(newB);second.Add(renamed);
        var next=New("PsShelf");Call(next,"Bind",second);
        Check(((IList)Field(next,"Favorites")).Cast<object>().SequenceEqual(new[]{newB,renamed})&&
            ((IList)Field(next,"Recent"))[0]==newC,"identity survives reorder, group moves, renaming and descriptor edits");
        var unclear=empty();
        unclear.Add(preset("repeat","c",false));unclear.Add(preset("repeat","c",false));
        Call(next,"Bind",unclear);
        Check(((IList)Field(next,"Recent")).Count==0&&!(bool)Call(next,"Record",unclear[0]),
            "unresolvable duplicate is never assigned to a random position");
        Call(next,"Bind",second);
        Check(((IList)Field(next,"Recent"))[0]==newC,"an absent preset is retained for future reads");
        File.WriteAllText(path,"favorites\nrecent\n");
        var liveShelf=New("PsShelf");var live=empty();live.Add(preset("","temporary",true));Call(liveShelf,"Bind",live);
        Check((bool)Call(liveShelf,"ToggleFavorite",live[0]),"favorite live-only brush");
        var saved=empty();saved.Add(preset("saved","disk",false));Call(liveShelf,"Bind",saved);
        Check((bool)Call(liveShelf,"IsFavorite",saved[0]),"unique live name and group transfer to a saved preset");
        var other=preset("other","extra",false);
        var duplicate=empty();duplicate.Add(other);duplicate.Add(saved[0]);
        Call(liveShelf,"Bind",duplicate);
        Check((bool)Call(liveShelf,"IsFavorite",saved[0])&&!(bool)Call(liveShelf,"IsFavorite",other),
            "a saved UID takes precedence after the live brush gains a namesake");
    }

    static void Shelf(IList all)
    {
        var shelf=Field(studio,"psShelf");
        var pins=(IList)Field(shelf,"Favorites");
        var recent=(IList)Field(shelf,"Recent");
        var fav=(Button)Field(studio,"psFavorites");
        var history=(Button)Field(studio,"psRecent");
        var previous=(Button)Field(studio,"psReturn");
        var cards=(WrapPanel)Field(studio,"psCards");
        var query=(TextBox)Field(studio,"psQuery");
        var pen=all[36];var other=all[0];
        Check(recent.Count==0&&previous.Visibility==Visibility.Collapsed,"trials and previews never count as actual selections");
        var tile=((IDictionary)Field(studio,"psVisible"))[pen];
        Set(studio,"psConnected",false);
        Call(studio,"SelectPs",pen);
        Check(recent.Count==0,"offline selection does not enter recent history");
        Click((Button)Field(tile,"Favorite"));
        Check(pins.Count==1&&pins[0]==pen&&(bool)Field(Field(tile,"Layout"),"pinned"),
            "an offline favorite is pinned on the original card");
        Call(studio,"PsTurn",-1);Layout();
        var otherTile=((IDictionary)Field(studio,"psVisible"))[other];
        Click((Button)Field(otherTile,"Favorite"));
        Click(fav);
        Check(((IList)Field(studio,"psResults")).Cast<object>().SequenceEqual(new[]{other,pen}),
            "favorites preserve order for same names on separate pages");
        query.Text="组 37";Call(studio,"PsPopulate",0);
        Check(((IList)Field(studio,"psResults")).Count==1&&((IList)Field(studio,"psResults"))[0]==pen,
            "search and measured filters compose with favorites");
        query.Clear();
        Set(studio,"psConnected",true);
        Call(studio,"PsSelected",pen);Call(studio,"PsSelected",other);Call(studio,"PsSelected",other);
        Click(history);
        Check(recent.Count==2&&recent[0]==other&&previous.IsEnabled&&previous.Visibility==Visibility.Visible&&
            ((string)previous.ToolTip).Contains("组 37"),"confirmed selections deduplicate and reveal the previous brush");
        Call(studio,"PsSelected",pen);Layout();
        var visible=(IDictionary)Field(studio,"psVisible");
        Check(recent[0]==pen&&recent[1]==other&&cards.Children[0]==Field(visible[pen],"Root")&&
            (bool)Field(Field(visible[pen],"Layout"),"selected"),"picking from the same two cards reorders the actual controls");
        Capture("ps-recent",1180,800);
        Capture("ps-small",760,520);
        Layout();
        var reloaded=New("PsShelf");Call(reloaded,"Bind",all);
        Check(((IList)Field(reloaded,"Favorites")).Count==2&&((IList)Field(reloaded,"Recent"))[0]==pen,
            "Photoshop shelf reloads offline");
        Click(fav);
        var pin=((IDictionary)Field(studio,"psVisible"))[pen];
        Click((Button)Field(pin,"Favorite"));
        Check(pins.Count==1&&pins[0]==other&&recent.Count==2,"unpin in favorites preserves recent selections");
        Call(studio,"ResetPsFilters");
        for(int i=0;i<30;i++)Call(shelf,"Record",all[i]);
        Check(recent.Count==24&&recent[0]==all[29]&&recent[23]==all[6],"only the latest 24 unique brushes are retained");
        string path=(string)App("PsShelf").GetField("FileName",Flags).GetValue(null);
        Check(File.Exists(path)&&Path.GetDirectoryName(path).EndsWith("photoshop"),"shelf is isolated to the Photoshop workspace");
        ShelfIdentity(path,all);
        // A pre-existing file with an unknown format must survive both read and write attempts.
        File.WriteAllText(path,"corrupt");
        var invalid=New("PsShelf");Call(invalid,"Bind",all);
        Check(!(bool)Call(invalid,"ToggleFavorite",pen)&&!(bool)Call(invalid,"Record",pen)&&File.ReadAllText(path)=="corrupt",
            "unreadable shelf remains intact");
    }

    static void Gallery()
    {
        studio=(Window)New("StudioWindow",New("ShortcutUsage"),(Func<bool>)(()=>false));
        var all=(IList)Field(studio,"psAll");
        for(int i=1;i<=90;i++)
        {
            var pen=New("PsPreset");
            Set(pen,"Index",i);Set(pen,"Key","test"+i);
            Set(pen,"Name",i%2==0?"ＩＮＫ":"Chalk");Set(pen,"Group","组 "+i);
            Set(pen,"SampleId",null);Set(pen,"Search",Call(studio.GetType(),"PsSearchText",pen));
            all.Add(pen);
        }
        var query=(TextBox)Field(studio,"psQuery");
        query.Text="组";query.Text="组 INK";
        Call(studio,"PsPopulate",0);
        var results=(IList)Field(studio,"psResults");
        Check(results.Count==45&&results[0]==all[1],"normalize full-width names and search multiple fields");
        Call(studio,"PsTurn",1);
        Check(Field(studio,"psResults")==results&&((IDictionary)Field(studio,"psVisible")).Count==9,
            "page through the filtered list without rebuilding the index");
        query.Clear();
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(880,352,96,96,PixelFormats.Bgr32,null,new int[880*352],880*4)));
        var stream=new MemoryStream();png.Save(stream);
        var bytes=stream.ToArray();
        foreach(var pen in all.Cast<object>().Take(72))
        {
            string path=(string)Call(App("PsBridge"),"PreviewPath",pen);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path,bytes);
        }
        var measured=Call(App("PsBridge"),"Measured",all,CancellationToken.None);
        Set(studio,"psMeasured",measured);
        Set(studio,"psActive",true);
        Set(studio,"psFilter",1);
        Call(studio,"PsPopulate",1);Layout();
        var tiles=(IDictionary)Field(studio,"psVisible");
        var requests=tiles.Values.Cast<object>().Count(t=>(int)Field(t,"Version")>0);
        Check(tiles.Count==36&&requests>0&&requests<36,"decode only cards near the viewport");
        Check(tiles.Values.Cast<object>().Count(t=>Field(t,"Layout")!=null)==requests,
            "offscreen Photoshop slots wait before building controls");
        var tile=tiles[all[36]];
        var version=(int)Field(tile,"Version");
        var scroller=(ScrollViewer)Field(studio,"psScroll");
        scroller.ScrollToEnd();Layout();Layout();
        Check(Field(tiles[all[71]],"Layout")!=null && (int)Field(tiles[all[71]],"Version")>0,
            "the final row builds controls and requests images on scroll");
        scroller.ScrollToTop();Layout();Layout();
        Check((int)Field(tile,"Version")==version,"returning to the top reuses a bound card");
        var thumb=Image(all[36],480);
        var full=Image(all[36],1024);
        Check(thumb.Result.IsFrozen&&full.Result.PixelWidth==880&&thumb.Result!=full.Result,
            "thumbnail and full image have independent cache entries");
        var small=new CroppedBitmap(thumb.Result,new Int32Rect(48,12,384,168));
        small.Freeze();
        var detail=(CroppedBitmap)Call(App("StudioWindow"),"DetailFrame",small,full.Result);
        Check(detail.IsFrozen&&detail.SourceRect==new Int32Rect(88,22,704,308),
            "large paper preserves the exact crop across resolutions");
        Check(Call(App("StudioWindow"),"DetailFrame",full.Result,thumb.Result)==null,
            "a smaller file cannot replace a sharp preview");
        var cards=(WrapPanel)Field(studio,"psCards");
        double originalWidth=cards.ItemWidth;
        Call(studio,"SetGalleryView","compact",0);Layout();Layout();
        Check(cards.ItemWidth<originalWidth,"Photoshop compact mode fits more brushes");
        Call(studio,"SetGalleryView","immersive",0);Layout();Layout();
        Check(cards.ItemWidth>originalWidth,"Photoshop immersive mode enlarges samples");
        Call(studio,"SetGalleryView","standard",0);Layout();Layout();
        Check(cards.ItemWidth==originalWidth&&(int)Field(tile,"Version")==version,"resizing reuses live Photoshop cards");
        Call(studio,"PsTurn",-1);Layout();
        Check(!(bool)Call(studio,"PsCurrent",tile,version),"departed page cannot publish a late thumbnail");
        Set(studio,"psConnected",true);
        Set(studio,"psLast",Field(all[36],"Key"));
        Call(studio,"PsTurn",1);Layout();
        Check(((IDictionary)Field(studio,"psVisible"))[all[36]]==tile&&
            ((Button)Field(tile,"Draw")).IsEnabled&&(bool)Field(Field(tile,"Layout"),"selected"),
            "returning cards reflect the current selection and connection");
        Check(thumb==Image(all[36],480),"return page uses the original thumbnail");
        Call(studio,"PsTurn",-1);Layout();
        Call(studio,"PsImageSaved",all[36]);
        Check(thumb.Result!=Image(all[36],480).Result&&full.Result!=Image(all[36],1024).Result,
            "re-measurement refreshes both image sizes");
        Call(studio,"PsTurn",1);Layout();
        var current=((IDictionary)Field(studio,"psVisible"))[all[36]];
        Check(current!=tile,"re-measurement retires the old card on the previous page");

        // A job for the same on-screen control can finish after its replacement.
        // Hold the old read until the new PNG is already attached to the card.
        Call(studio,"PsImageSaved",all[36]);
        var gate=new ManualResetEventSlim();
        var old=(Task<BitmapSource>)Call(Field(studio,"psThumbs"),"Get",all[36],
            (Func<BitmapSource>)(()=>{gate.Wait();return thumb.Result;}));
        int oldVersion;
        BitmapSource replacement;
        try
        {
            Call(studio,"ShowPsImage",current);
            oldVersion=(int)Field(current,"Version");
            Call(studio,"PsImageSaved",all[36]);
            replacement=Image(all[36],480).Result;
            Call(studio,"ShowPsImage",current);
        }
        finally{gate.Set();}
        old.Wait();Layout();
        Check(!(bool)Call(studio,"PsCurrent",current,oldVersion)&&
            ((Image)Field(current,"Sample")).Source==replacement,
            "a late decode on the same card cannot overwrite the replacement PNG");
        var layout=(Grid)Field(current,"Layout");
        var pad=layout.Children.OfType<FrameworkElement>().Single(p=>p.GetType().Name=="CardTrial");
        var pen37=all[36];
        Set(pen37,"Size",42d);
        Set(pen37,"SampleId",520.ToString("D36"));
        Set(studio,"psTips",Call(App("PsCatalog"),"LoadTips","tips.psp"));
        Call(pad,"Begin",new Point(11,16),1d);
        Call(pad,"Record",new Point(pad.ActualWidth-11,16),1d,false);
        for(int i=0;i<100&&Field(pad,"ink")==null;i++){Thread.Sleep(5);Layout();}
        var live=(BitmapSource)Call(Field(pad,"ink"),"Flush");
        var pixels=new int[live.PixelWidth*live.PixelHeight];
        live.CopyPixels(pixels,live.PixelWidth*4,0);
        Check(pixels.Any(p=>p!=pixels[0])&&Field(studio,"activeTrial")==pad&&
            ((Image)Field(current,"Sample")).Source==replacement&&
            Field(studio,"psOperation").ToString()=="None","sampled-tip trial preserves Photoshop cache and starts no host operation");
        Call(studio,"PsDisplay",1);
        Check(Field(studio,"activeTrial")==null&&Field(pad,"ink")==null&&
            ((Image)Field(current,"Sample")).Source==replacement,"Photoshop refresh discards trial ink");
        Set(pen37,"SampleId",null);Set(pen37,"Size",0d);
        Call(studio,"ShowPsZoom",all[36]);Layout();
        var picker=(Button)Field(studio,"psRoute");
        Check(picker!=null&&picker.IsEnabled&&((TextBlock)Field(studio,"psZoomInfo")).Text.Contains("标准描边"),
            "loaded brush offers a route picker and keeps the measured label");
        var op=Field(studio,"psOperation").GetType();
        var job=Call(studio,"PsStart",Enum.Parse(op,"Draw"));
        Check(!picker.IsEnabled,"cannot start a second trial while drawing");
        Call(studio,"PsFinish",job);
        Check(picker.IsEnabled,"route picker returns after drawing");
        Call(studio,"ClosePsZoom");
        Check(Field(studio,"psRoute")==null,"close releases the zoom picker");
        Shelf(all);
        Check(new WindowInteropHelper(studio).Handle==IntPtr.Zero,"no native windows created");
    }

    [STAThread] static int Main()
    {
        try
        {
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable",true);
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            File.WriteAllText("绘画软件.ini","photoshop\n");
            File.WriteAllText("窗口设置.ini","page=psbrushes\nmotion=reduced\n");
            product=Assembly.LoadFrom("SAITRI.exe");
            Tips();Cache();SampleRoutes();Gallery();
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
