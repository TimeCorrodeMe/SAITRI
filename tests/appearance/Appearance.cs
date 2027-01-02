using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// run.ps1 stages both executables in an empty directory. Exercise the content trees
// directly, without the application entry point, an HWND, input hooks or a canvas.
internal static class Appearance
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Assembly assembly;
    static Type TypeOf(string name) { return assembly.GetType("AtriKeys." + name, true); }

    static object New(string name, params object[] args)
    {
        return Activator.CreateInstance(TypeOf(name), Instance, null, args, null);
    }

    static object Call(object obj, string name, params object[] args)
    {
        var type = obj as Type;
        return (type ?? obj.GetType()).GetMethod(name, type == null ? Instance : Static)
            .Invoke(type == null ? obj : null, args);
    }

    static T Field<T>(object obj, string name)
    {
        var type = obj as Type;
        return (T)(type ?? obj.GetType()).GetField(name, type == null ? Instance : Static)
            .GetValue(type == null ? obj : null);
    }

    static bool Flag(string name)
    {
        return (bool)TypeOf("SaitriWindow").GetProperty(name, Static).GetValue(null, null);
    }

    static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }

    static void Click(Button button)
    {
        if (!button.IsEnabled) throw new InvalidOperationException("Disabled: " + AutomationProperties.GetName(button));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(delegate { }));
    }

    static void Layout(UIElement root, double width, double height)
    {
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
    }

    static int[] Raster(FrameworkElement view)
    {
        int w = (int)view.Width, h = (int)view.Height;
        Layout(view, w, h);
        var pixels = new int[w*h];
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(view);
        bmp.CopyPixels(pixels, w*4, 0);
        return pixels;
    }

    static FrameworkElement Icon(string id, Brush ink, int size)
    {
        return (FrameworkElement)Call(TypeOf("GuideIcons"), "Get", id, ink, (double)size);
    }

    static void Vectors()
    {
        var ink = new SolidColorBrush(Colors.Red);
        var ids = Field<IDictionary>(TypeOf("MotionIcon"),"Library").Keys.Cast<string>().ToArray();
        var progress = Field<DependencyProperty>(TypeOf("MotionIcon"),"ProgressProperty");
        foreach (int size in new[] { 16, 24 })
        {
            foreach (string id in ids)
            {
                var icon = Icon(id,ink,size);
                var rest = Raster(icon);
                foreach (double t in new[]{ .5, 1.0 })
                {
                    icon.SetValue(progress,t);
                    var frame = Raster(icon);
                    if (!frame.Any(p => p != 0) || rest.SequenceEqual(frame))
                        throw new InvalidOperationException("Blank or static frame: " + size + "/" + id + " t=" + t);
                }
                icon.SetValue(progress,0d);
                if (!rest.Any(p => p != 0) || !rest.SequenceEqual(Raster(icon)))
                    throw new InvalidOperationException("Bad rest frame: " + size + "/" + id);
            }
            Check(ids.Length==96, size + "px animated icons: " + ids.Length + " at rest, halfway, active and reversed");
            int center = (size * 7 / 12) * size + size / 2;
            var heart = Icon("favorite-full", ink, size);
            Check(Raster(Icon("favorite", ink, size))[center] == 0 && Raster(heart)[center] == -65536,
                "even-odd cutout and solid favorite at " + size + "px");
            ink.Color = Colors.Blue;
            Check(!ink.IsFrozen && Raster(heart)[center] == -16776961, "existing image follows brush at " + size + "px");
            ink.Color = Colors.Red;
        }
        var pressure = Raster(Icon("pressure", ink, 24));
        // The tiny diamond hole crosses the four central pixels diagonally.
        Check((uint)pressure[8*24+3] >> 24 > 160 && (uint)pressure[12*24+11] >> 24 > 160 &&
            (uint)pressure[12*24+14] >> 24 < 80,
            "pressure icon keeps the stroked axis, filled marker and center cutout");
        var letters = (FrameworkElement)Call(TypeOf("GuideIcons"), "Wordmark", ink, 288d);
        Check(letters.Height == 56 && ColumnGroups(letters) == 6, "six letters, native wordmark proportions");
        foreach (bool dark in new[] { false, true })
        {
            var logo = (FrameworkElement)Call(TypeOf("GuideIcons"), "Lockup", dark, 420d);
            Check(logo.Height == 100 && ColumnGroups(logo) == 7, "mark and translated wordmark, dark=" + dark);
        }
    }

    // Count separated silhouettes without comparing raster files or depending on installed fonts.
    static int ColumnGroups(FrameworkElement image)
    {
        var pixels = Raster(image);
        int w = (int)image.Width, groups = 0;
        bool inside = false;
        for (int x = 0; x < w; x++)
        {
            bool visible = Enumerable.Range(0, (int)image.Height).Any(y => pixels[y*w+x] != 0);
            if (!inside && visible) groups++;
            inside = visible;
        }
        return groups;
    }

    static void BrandMotion()
    {
        var icons = TypeOf("GuideIcons");
        var petals = (Geometry[])Call(icons,"BrandParts",false);
        var letters = (Geometry[])Call(icons,"BrandParts",true);
        Check(petals.Length == 6 && letters.Length == 6 && petals.Concat(letters).All(g => g.GetArea() > 0),
            "six visible petal contours and six letter paths");
        foreach (bool closing in new[] { false, true })
        {
            var scene = (FrameworkElement)New("BloomSequence",closing,false);
            scene.Width = 350;
            scene.Height = 300;
            Call(scene,"Pose",0d);
            var start = Raster(scene);
            Call(scene,"Pose",.44d);
            var middle = Raster(scene);
            Call(scene,"Pose",1d);
            var end = Raster(scene);
            Check(!middle.SequenceEqual(start) && !middle.SequenceEqual(end) && !scene.IsHitTestVisible,
                closing ? "exit gathers the petals without taking input" : "launch draws moving petals without taking input");
            var clear = closing ? start : end;
            Check(clear.All(pixel => pixel == 0), closing ? "no cover on first exit frame" : "launch reveals workspace");
        }

        // Resize without advancing the clock. Retained visuals must redraw the
        // current pose inside the smaller tray host, including its transparent edges.
        var tray = (FrameworkElement)New("BloomSequence",true,true);
        Call(tray,"Pose",.30d);
        Layout(tray,920,660);
        tray.Width = 300;
        tray.Height = 194;
        var frame = Raster(tray);
        Check(frame.Count(p => ((uint)p >> 24) > 230) > 100 && frame[0] == 0 && frame.Last() == 0,
            "tray-sized exit keeps the emblem visible on transparent corners");
        Call(tray,"Pose",1d);
        Check(Raster(tray).All(p => p == 0), "tray exit clears the last visible logo");
    }

    static void RapidSwitches(Window studio)
    {
        var body = Field<Grid>(studio,"body");
        var sections = Field<IDictionary>(studio,"sections");
        var catalog = Field<FrameworkElement>(sections["catalog"],"View");
        var settings = Field<FrameworkElement>(sections["settings"],"View");
        var theme = Field<Button>(studio,"themeButton");
        var palette = Field<Dictionary<string,Button>>(studio,"appearanceOptions");
        var dark = palette["dark"];
        var light = palette["light"];
        // Dispatch each reversal before the next layout pass.
        foreach (var button in new[] { dark, theme, theme, light })
        {
            bool wasDark = Flag("IsDark");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
            Check(Flag("IsDark") != wasDark &&
                (AutomationProperties.GetItemStatus(dark) != "") == Flag("IsDark") &&
                (AutomationProperties.GetItemStatus(light) != "") != Flag("IsDark"),
                "theme and selected option agree after " + AutomationProperties.GetName(button));
        }
        foreach (string id in new[] { "catalog", "settings", "catalog", "catalog", "settings" })
        {
            var tab = Field<Button>(sections[id],"Navigation");
            tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,tab));
            bool onCatalog = id == "catalog";
            Check(body.Children.Count == 1 && body.IsAncestorOf(catalog) == onCatalog &&
                body.IsAncestorOf(settings) != onCatalog && AutomationProperties.GetItemStatus(tab) != "",
                "one active page reuses its original view after selecting " + id);
        }
        Check(ReferenceEquals(theme, Field<Button>(studio,"themeButton")) &&
            ReferenceEquals(dark, Field<Dictionary<string,Button>>(studio,"appearanceOptions")["dark"]) &&
            Field<TextBox>(studio,"catalogSearch").Text == "晕染", "repeated navigation preserves controls and query");
    }

    // Force the same template states as a pen tap without touching the desktop or an input hook.
    static void TemplateStates(Button button)
    {
        button.ApplyTemplate();
        var face = (Border)button.Template.FindName("Chrome",button);
        var type = face.GetType();
        var hot = Field<DependencyProperty>(type,"HotProperty");
        var down = Field<DependencyProperty>(type,"DownProperty");
        var focus = Field<DependencyProperty>(type,"FocusedProperty");
        var wash = Field<DependencyProperty>(type,"WashProperty");
        var ring = Field<DependencyProperty>(type,"FocusAmountProperty");
        var size = button.RenderSize;
        face.SetValue(hot,true);
        face.SetValue(focus,true);
        Check((double)face.GetValue(wash)==1 && (double)face.GetValue(ring)==1, "reduced hover and keyboard focus coexist");
        face.SetValue(down,true);
        Check(face.Opacity==.76 && face.RenderTransform.Value.IsIdentity && button.RenderSize==size,
            "reduced press keeps hit area");
        face.SetValue(hot,false);
        face.SetValue(down,false);
        Check(face.Opacity==1 && (double)face.GetValue(wash)==0 && (double)face.GetValue(ring)==1,
            "pointer leave and release retain keyboard focus");
        face.SetValue(focus,false);
        button.IsEnabled=false;
        Check(face.Opacity==.32 && (double)face.GetValue(ring)==0, "disabled appearance and focus cleanup");
        button.IsEnabled=true;
        Check(face.Opacity==1, "reactivated button returns to full opacity");
    }

    static void Interactions(Window quick)
    {
        foreach(string input in new[]{"Ctrl + D","Ctrl++","Ctrl + NumPad+","Shift 3","Ctrl + Alt + Shift + PageDown","绘画 自定义"})
        {
            var panel=(StackPanel)Call(TypeOf("GuideWindow"),"QuickChord",input);
            panel.Measure(new Size(Double.PositiveInfinity,36));
            var caps=panel.Children.OfType<Border>().Select(b=>((TextBlock)b.Child).Text).ToArray();
            Check(AutomationProperties.GetName(panel)==input&&panel.DesiredSize.Width<=141&&
                (caps.Length==(input.Contains("PageDown")||input.Contains("绘画")?1:2))&&
                (input!="Ctrl++"||caps.Last()=="+")&&(input!="Ctrl + NumPad+"||caps.Last()=="NumPad+"),
                "read-only split keycaps, width and accessible label for "+input);
        }
        TemplateStates(Field<Button>(quick,"previous"));
        var picker = (Window)New("BrushPicker", new object[] { null });
        foreach (string direction in new[] { "Previous","Next" })
        {
            var arrow = Field<Button>(Field<Canvas>(picker,"wheel"),direction);
            Check(!arrow.Focusable && !arrow.IsTabStop && arrow.ClickMode==ClickMode.Press,
                "brush picker turns on press without stealing focus " + direction);
            TemplateStates(arrow);
        }
        Check(new WindowInteropHelper(picker).Handle==IntPtr.Zero, "no picker input window");
        foreach (var size in new[] { 16,24 })
        {
            var bin = Icon("delete",Brushes.Blue,size);
            var progress = Field<DependencyProperty>(TypeOf("MotionIcon"),"ProgressProperty");
            var before = Raster(bin);
            bin.SetValue(progress,1d);
            var lifted = Raster(bin);
            bin.SetValue(progress,0d);
            Check(!before.SequenceEqual(lifted) && before.SequenceEqual(Raster(bin)) &&
                lifted.Skip(size*2/3*size).SequenceEqual(before.Skip(size*2/3*size)),
                "delete gesture moves just the lid and returns precisely at "+size+"px");
        }
        var shell = new Border { Background = Brushes.Transparent };
        var accent = Field<Brush>(TypeOf("SaitriWindow"),"Accent");
        Call(TypeOf("SaitriWindow"),"Tint",shell,Border.BackgroundProperty,accent,120);
        Check(shell.Background==accent, "instant tint preserves live theme brush");
    }

    static void SampleInspection()
    {
        // A single almost white pixel still belongs to the brush, even when
        // much fainter than the rest of the stroke.
        var pixels=Enumerable.Repeat(-1,400*160).ToArray();
        for(int y=58;y<102;y++)
            for(int x=117;x<283;x++)pixels[y*400+x]=unchecked((int)0xff538f91);
        pixels[80*400+66]=unchecked((int)0xfffeffff);
        var original=BitmapSource.Create(400,160,96,96,PixelFormats.Bgra32,null,pixels,1600);
        original.Freeze();
        var trim=(BitmapSource)Call(TypeOf("StudioWindow"),"FrameStroke",original);
        var small=new int[trim.PixelWidth*trim.PixelHeight];
        trim.CopyPixels(small,trim.PixelWidth*4,0);
        Check(trim.IsFrozen && trim.PixelWidth<400 && trim.PixelHeight<160 &&
            small.Where(p=>p!=-1).SequenceEqual(pixels.Where(p=>p!=-1)),
            "framing removes only white margins, including around faint pixels");
        var full=new int[pixels.Length];original.CopyPixels(full,1600,0);
        Check(full.SequenceEqual(pixels),"inspection retains the full unmodified source");
        var frame=new Border{Child=new Image{Source=original,Stretch=Stretch.Uniform}};
        var lens=(FrameworkElement)New("StudioWindow+SampleLens",frame);
        Layout(lens,400,160);
        var controls=Field<StackPanel>(lens,"Tools");
        var buttons=controls.Children.OfType<Button>().ToArray();
        Click(buttons[2]);
        Check(frame.RenderTransform.Value.M11==2 && frame.RenderTransform.Value.M22==2,
            "sample zoom doubles both axes");
        Call(lens,"Move",2000.0,-2000.0,false);
        var shifted=frame.RenderTransform.Value;
        Check(shifted.OffsetX==200 && shifted.OffsetY==-80,"panning stops at the image bounds");
        Click(buttons[2]);Click(buttons[2]);
        Check(frame.RenderTransform.Value.M11==8 && !buttons[2].IsEnabled,"sample zoom has an eightfold limit");
        Click(buttons[1]);
        Check(frame.RenderTransform.Value.IsIdentity && !buttons[0].IsEnabled,"reset restores paper position and scale");
    }

    static void WaitForLibrary(Window studio)
    {
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (Field<bool>(studio, "readingMaterials") && DateTime.UtcNow < deadline)
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(delegate { }));
            System.Threading.Thread.Sleep(8);
        }
        if (Field<bool>(studio, "readingMaterials")) throw new TimeoutException("Library did not finish loading");
    }

    static void EmptyStates(Window studio)
    {
        var sheets = Field<Dictionary<string,DrawingImage>>(TypeOf("SaitriWindow+Stationery"), "Plates");
        var plates = new[]{"folder","brush","search","keys"}.Select(id =>
            new Image { Width=168, Height=98, Source=sheets[id] }).ToArray();
        var light = plates.Select(Raster).ToArray();
        var theme = Field<Button>(studio,"themeButton");
        Click(theme);
        Check(plates.Select((p,i) => light[i].Count(v => v!=0)>2000 && !light[i].SequenceEqual(Raster(p))).All(v=>v),
            "four nonempty Illustrator drawings respond to the live palette");
        Click(theme);

        var box = Field<TextBox>(studio,"catalogSearch");
        box.Text="MissingFixture";
        var empty = Field<Border>(studio,"catalogEmpty");
        Click(((StackPanel)((Viewbox)empty.Child).Child).Children.OfType<Button>().Single());
        Check(box.Text=="" && Field<StackPanel>(studio,"catalogRows").Children.Count==24,
            "clearing an empty catalog search restores the entries");

        // Save only in this test executable's generated workspace.
        System.Threading.SynchronizationContext.SetSynchronizationContext(
            new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        Call(studio,"Navigate","lab");
        Field<TextBox>(studio,"labName").Text="SamplePen";
        Call(studio,"SaveLocalPen");
        Call(studio,"Navigate","materials");
        WaitForLibrary(studio);
        Check(Field<int>(studio,"materialTab")==2 && Field<WrapPanel>(studio,"materialCards").Children.Count==1,
            "the library opens on the saved local pen");
        var search = Field<TextBox>(studio,"librarySearch");
        search.Text="MissingFixture";
        Call(studio,"ReadMaterials",2,null);
        WaitForLibrary(studio);
        var message = Field<Border>(studio,"libraryEmpty");
        Check(search.Text=="MissingFixture" && message.Visibility==Visibility.Visible,
            "refreshing the same library tab retains its search");
        Click(((StackPanel)((Viewbox)message.Child).Child).Children.OfType<Button>().Single());
        Check(search.Text=="" && message.Visibility==Visibility.Collapsed &&
            Field<WrapPanel>(studio,"materialCards").Children.Count==1, "library search reset restores saved pens");
    }

    static void Views()
    {
        var quick = (Window)New("GuideWindow");
        var studio = (Window)New("StudioWindow", New("ShortcutUsage"), new Func<bool>(() => false));
        Check(quick.Title == "SATRI" && studio.Title == "SATRI", "short taskbar title in both modes");
        var shell = (FrameworkElement)studio.Content;
        Call(quick, "PrepareForShow");
        Layout((FrameworkElement)quick.Content, quick.Width, quick.Height);
        Layout(shell, 1180, 800);
        var search = Field<TextBox>(quick, "search");
        var next = Field<Button>(quick, "next");
        Click(next);
        Click(next);
        search.Text = "线稿";
        Click(next);
        Check(Field<IList>(quick, "results").Count == 14 && Field<int>(quick, "page") == 1 &&
            Field<int>(quick, "unfilteredPage") == 2, "filtered and unfiltered page positions are independent");

        Field<TextBox>(studio, "catalogSearch").Text = "晕染";
        Call(studio, "Navigate", "settings");
        Check(studio.Title == "SATRI" && Field<TextBlock>(studio, "crumb").Text == "设置",
            "navigation changes the breadcrumb and preserves the taskbar title");
        var reduced = Field<Dictionary<string, Button>>(studio, "motionOptions")["reduced"];
        Check(Flag("MotionEnabled") && !Flag("IsDark"), "fixture starts with light palette and full motion");
        RapidSwitches(studio);
        Click(reduced);
        Check(!Flag("MotionEnabled") && AutomationProperties.GetItemStatus(reduced) != "", "reduced motion selected");
        Interactions(quick);
        var accent = Field<SolidColorBrush>(TypeOf("SaitriWindow"), "Accent");
        var mark = Icon("mark", accent, 24);
        var light = Raster(mark);
        var rail = Field<ColumnDefinition>(studio, "rail");
        var collapse = Field<Button>(studio, "collapseButton");
        Click(collapse);
        Layout(shell, 920, 660);
        Check(rail.ActualWidth < 100 && rail.ActualWidth > 0, "compact rail at minimum window size");
        var theme = Field<Button>(studio, "themeButton");
        Click(theme);
        Check(Flag("IsDark") && !accent.IsFrozen && !light.SequenceEqual(Raster(mark)) &&
            ((SolidColorBrush)studio.Background).Color == Color.FromRgb(24,34,54), "live dark theme and recolored mark");
        Check(search.Text == "线稿" && Field<int>(quick, "page") == 1 &&
            Field<string>(studio, "currentPage") == "settings", "theme toggle preserves both views");
        var saved = Call(TypeOf("StudioPreferences"), "Read");
        Check(Field<string>(saved, "Theme") == "dark" && Field<string>(saved, "Motion") == "reduced" &&
            Field<bool>(saved, "Collapsed") && Field<string>(saved, "LastPage") == "catalog",
            "theme, motion, rail and last content page read back from disk");
        var restored = (Window)New("GuideWindow");
        Call(restored, "PrepareForShow");
        var query = Field<TextBox>(restored, "search");
        Check(query.Text == "线稿" && Field<int>(restored, "page") == 1, "new guide restores the filtered page");
        query.Clear();
        Check(Field<int>(restored, "page") == 2, "clearing search returns to the original page");

        Click(theme);
        Click(collapse);
        Call(studio, "Navigate", "catalog");
        Call(studio, "Navigate", "settings");
        Call(studio, "Navigate", "catalog");
        Check(Field<Grid>(studio,"body").Children.Count == 1 &&
            !((Panel)shell).Children.OfType<Image>().Any(i => i.Source != null && i.Visibility == Visibility.Visible),
            "reduced navigation leaves no overlays or departing pages");
        Layout(shell, 1180, 800);
        Check(!Flag("IsDark") && light.SequenceEqual(Raster(mark)) && rail.ActualWidth > 150 &&
            Field<TextBox>(studio, "catalogSearch").Text == "晕染", "light theme, expanded rail and catalog search restored");
        EmptyStates(studio);
        SampleInspection();
        Check(new[] { quick, studio, restored }.All(w => new WindowInteropHelper(w).Handle == IntPtr.Zero),
            "no native windows created");
    }

    [STAThread] static int Main()
    {
        try
        {
            // Keep offscreen vector captures available after a remote desktop disconnect.
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable",true);
            Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
            File.WriteAllText("绘画软件.ini", "photoshop\n");
            File.WriteAllText("窗口设置.ini", "theme=light\nmotion=full\npage=catalog\n");
            var profile = Directory.CreateDirectory(Path.Combine("绘画软件", "photoshop"));
            File.WriteAllLines(Path.Combine(profile.FullName, "快捷键.tsv"), Enumerable.Range(0,24)
                .Select(i => "Fixture\tCtrl+" + (char)('A'+i) + "\t" + (i < 14 ? "线稿" : "晕染") + i + "\tSample"));
            assembly = Assembly.LoadFrom("SAITRI.exe");
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Vectors();
            BrandMotion();
            Views();
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex.GetBaseException()); return 1; }
    }
}
