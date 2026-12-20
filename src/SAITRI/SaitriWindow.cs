using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AtriKeys
{
    // Both windows use one live palette, typography and control set, including popup tooltips.
    internal abstract partial class SaitriWindow : Window
    {
        private static readonly List<Action<bool>> themeUpdates = new List<Action<bool>>();
        private static bool darkTheme;
        internal static bool MotionEnabled
        {
            get
            {
                var preference=StudioPreferences.Current.Motion;
                return preference=="full"||(preference=="system"&&SystemParameters.ClientAreaAnimation);
            }
        }
        internal static bool IsDark { get { return darkTheme; } }
        protected internal static readonly Brush Ink = ThemeBrush("#1D303B", "#E8EFEF");
        protected internal static readonly Brush Muted = ThemeBrush("#4A626D", "#AEBFD4");
        protected internal static readonly Brush Paper = ThemeBrush("#FAFBFB", "#182236");
        protected internal static readonly Brush Surface = ThemeBrush("#FFFFFF", "#1B273B");
        protected internal static readonly Brush Frame = ThemeBrush("#DDE7E8", "#32435B");
        protected internal static readonly Brush OutlineBrush = ThemeBrush("#BDCED2", "#50637C");
        protected internal static readonly Brush Subtle = ThemeBrush("#F0F5F6", "#202C42");
        protected internal static readonly Brush Hover = ThemeBrush("#E4F0F0", "#2A3D53");
        protected internal static readonly Brush Primary = ThemeBrush("#205D61", "#B9E8E4");
        protected internal static readonly Brush PrimaryHover = ThemeBrush("#164B52", "#D5F4F0");
        protected internal static readonly Brush OnPrimary = ThemeBrush("#FFFFFF", "#0C2732");
        protected internal static readonly Brush FocusRing = ThemeBrush("#317E80", "#8DDBD3");
        protected internal static readonly Brush Selection = ThemeBrush("#8AD2CA", "#37706F");
        protected internal static readonly Brush Danger = ThemeBrush("#B43742", "#FFA5AC");
        protected internal static readonly Brush DangerHover = ThemeBrush("#972434", "#FF8997");
        protected internal static readonly Brush Accent = ThemeBrush("#266668", "#C3ECEB");
        protected internal static readonly Brush AccentSoft = ThemeBrush("#E1F2F0", "#294053");
        protected internal static readonly Brush Side = ThemeBrush("#EDF3F4", "#131D30");
        protected internal static readonly Brush SideSelected = ThemeBrush("#D4EAE7", "#294354");
        protected internal static readonly Brush Quiet = ThemeBrush("#5A7177", "#9DAFC3");
        protected internal static readonly Brush Porcelain = ThemeBrush("#F6FAFA", "#1A293D");
        protected internal static readonly Brush Halo = ThemeBrush("#9DCBCB", "#527798");
        protected internal static readonly Brush Bloom = ThemeBrush("#447E80", "#B1DBE0");
        protected internal static readonly Brush OnAccent = ThemeBrush("#FFFFFF", "#0C2732");
        protected internal static readonly Brush AppRed = ThemeBrush("#B53947", "#A63444");
        protected static readonly Brush[] ActivityShades = {
            ThemeBrush("#E7EFF0", "#273449"), ThemeBrush("#C6E1E2", "#305064"),
            ThemeBrush("#90C6C4", "#437A87"), ThemeBrush("#549A99", "#72B1B5"), ThemeBrush("#225F64", "#B9E8E4")
        };
        protected static readonly Brush Transparent = Brushes.Transparent;
        protected static void AddAt(Grid grid, UIElement element, int row)
        {
            Grid.SetRow(element, row);
            grid.Children.Add(element);
        }

        protected static TextBlock Label(string value, double size, Brush color, FontWeight weight)
        {
            var text = new TextBlock { Text = value ?? "", FontSize = size, Foreground = color, FontWeight = weight };
            if (size >= 22 && !String.IsNullOrEmpty(value) && Char.IsLetter(value[0]))
            {
                text.FontFamily = GuideTypography.Title;
                text.FontWeight = FontWeights.Medium;
            }
            return text;
        }

        protected internal static Button MakeButton(string accessibleName, UIElement content, Brush background,
            Brush hover, Brush border, double width, double height)
        {
            var button = new Button {
                Content = content, Background = background, BorderBrush = border, BorderThickness = new Thickness(1),
                FontFamily = GuideTypography.Display,
                Width = width, Height = height, Padding = new Thickness(0), Cursor = Cursors.Hand,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
            };
            // The hit area never shrinks when the face moves under a pen or mouse.
            var hit = new FrameworkElementFactory(typeof(Grid));
            hit.SetValue(Panel.BackgroundProperty, Transparent);
            var chrome = new FrameworkElementFactory(typeof(ControlFace), "Chrome");
            chrome.SetValue(ControlFace.HotBrushProperty, hover);
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            chrome.SetBinding(Border.BackgroundProperty, ParentBinding("Background"));
            chrome.SetBinding(Border.BorderBrushProperty, ParentBinding("BorderBrush"));
            chrome.SetBinding(Border.BorderThicknessProperty, ParentBinding("BorderThickness"));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetBinding(FrameworkElement.HorizontalAlignmentProperty, ParentBinding("HorizontalContentAlignment"));
            chrome.SetBinding(Border.PaddingProperty, ParentBinding("Padding"));
            presenter.SetBinding(FrameworkElement.VerticalAlignmentProperty, ParentBinding("VerticalContentAlignment"));
            chrome.AppendChild(presenter);
            hit.AppendChild(chrome);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = hit };
            SetButtonStates(template);
            button.Template = template;
            button.Click += delegate {
                // Enter invokes Click without entering the pressed state.
                var face = button.Template.FindName("Chrome", button) as ControlFace;
                if (face != null) face.Confirm();
                var guide = Window.GetWindow(button) as SaitriWindow;
                if (guide != null) guide.PlayPress(button);
            };
            AutomationProperties.SetName(button, accessibleName);
            return button;
        }

        protected static void SetButtonStates(ControlTemplate template)
        {
            var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            over.Setters.Add(new Setter(ControlFace.HotProperty, true, "Chrome"));
            template.Triggers.Add(over);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(ControlFace.FocusedProperty, true, "Chrome"));
            template.Triggers.Add(focus);
            var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(ControlFace.DownProperty, true, "Chrome"));
            template.Triggers.Add(pressed);
        }

        protected virtual void PlayPress(Button button) { }

        // Menus live in a separate WPF popup and cannot inherit the owner's palette.
        protected static ContextMenu ThemedMenu()
        {
            var menu = new ContextMenu { Background = Surface, Foreground = Ink, BorderBrush = Frame,
                FontFamily = GuideTypography.Display, FontSize = 13, HasDropShadow = false };
            var edge = new FrameworkElementFactory(typeof(Border), "MenuPanel");
            edge.SetValue(Border.BackgroundProperty, Surface);
            edge.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            edge.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            edge.SetValue(Border.BorderBrushProperty, OutlineBrush);
            edge.SetValue(Border.PaddingProperty, new Thickness(5));
            edge.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            menu.Template = new ControlTemplate(typeof(ContextMenu)) { VisualTree = edge };

            var row = new FrameworkElementFactory(typeof(ControlFace), "Row");
            row.SetValue(ControlFace.HotBrushProperty, AccentSoft);
            row.SetValue(Border.BackgroundProperty, Transparent);
            row.SetValue(Border.PaddingProperty, new Thickness(12, 8, 17, 8));
            row.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            var line = new FrameworkElementFactory(typeof(StackPanel));
            line.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            foreach (string part in new[] { "Icon", "Header" })
            {
                var element = new FrameworkElementFactory(typeof(ContentPresenter));
                element.SetBinding(ContentPresenter.ContentProperty, ParentBinding(part));
                element.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
                if (part == "Icon") element.SetValue(MarginProperty, new Thickness(0,0,11,0));
                line.AppendChild(element);
            }
            row.AppendChild(line);
            var itemTemplate = new ControlTemplate(typeof(MenuItem)) { VisualTree = row };
            var highlight = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            highlight.Setters.Add(new Setter(ControlFace.HotProperty, true, "Row"));
            itemTemplate.Triggers.Add(highlight);
            var press = new Trigger { Property = MenuItem.IsPressedProperty, Value = true };
            press.Setters.Add(new Setter(ControlFace.DownProperty, true, "Row"));
            itemTemplate.Triggers.Add(press);
            var style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(TemplateProperty, itemTemplate));
            style.Setters.Add(new Setter(ForegroundProperty, Ink));
            menu.ItemContainerStyle = style;
            menu.Opened += delegate {
                foreach (var obj in menu.Items)
                {
                    var item = obj as MenuItem;
                    if (item == null || item.Icon != null) continue;
                    string text = Convert.ToString(item.Header);
                    string icon = text.Contains("删除") || text.Contains("移除") ? "delete" :
                        text.Contains("导出") ? "export" : text.Contains("详情") ? "details" :
                        text.Contains("加入") ? "folder-plus" : text.Contains("编辑") ? "edit" :
                        text.Contains("面板") ? "panel-sample" : text.Contains("试画") ? "canvas-trial" :
                        text.Contains("纹理") ? "layers" : text.Contains("恢复") ? "undo" : "pick-brush";
                    item.Icon = GuideIcons.Get(icon, icon == "delete" ? Danger : Accent, 16);
                }
                OpenMenuFace(menu.Template.FindName("MenuPanel", menu) as FrameworkElement, menu.PlacementTarget);
            };
            return menu;
        }

        private static Binding ParentBinding(string property)
        {
            return new Binding(property) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) };
        }

        private sealed class GuideScrollTrack : Track
        {
            public GuideScrollTrack()
            {
                Orientation = Orientation.Vertical;
                IsDirectionReversed = true;
                DecreaseRepeatButton = new RepeatButton { Command = ScrollBar.PageUpCommand, Opacity = 0, Focusable = false };
                IncreaseRepeatButton = new RepeatButton { Command = ScrollBar.PageDownCommand, Opacity = 0, Focusable = false };
                // Keep the full drag area while drawing a fine scrollbar.
                var hitArea = new FrameworkElementFactory(typeof(Grid));
                hitArea.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
                var pill = new FrameworkElementFactory(typeof(Border), "Pill");
                pill.SetValue(Border.BackgroundProperty, Muted);
                pill.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
                pill.SetValue(FrameworkElement.WidthProperty, 5.0);
                pill.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                pill.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 2));
                hitArea.AppendChild(pill);
                Thumb = new Thumb { Template = new ControlTemplate(typeof(Thumb)) { VisualTree = hitArea }, Opacity = .46 };
                MouseEnter += delegate { RefreshThumb(); };
                MouseLeave += delegate { RefreshThumb(); };
                Thumb.DragStarted += delegate { RefreshThumb(); };
                Thumb.DragCompleted += delegate { RefreshThumb(); };
            }

            private void RefreshThumb()
            {
                bool drag = Thumb.IsDragging;
                FadeTo(Thumb, drag ? 1 : IsMouseOver ? .85 : .46, drag ? 80 : 140);
                var pill = Thumb.Template.FindName("Pill",Thumb) as Border;
                if (pill == null) return;
                Tint(pill, Border.BackgroundProperty, drag ? Accent : Muted);
                var scale = pill.RenderTransform as ScaleTransform;
                if (scale == null)
                {
                    pill.RenderTransformOrigin = new Point(.5,.5);
                    pill.RenderTransform = scale = new ScaleTransform();
                }
                double from = scale.ScaleX;
                scale.ScaleX = drag ? 1.48 : IsMouseOver ? 1.2 : 1;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, MotionEnabled
                    ? Tween(from,scale.ScaleX,135,false) : null);
            }
        }

        protected void InstallScrollBarStyle()
        {
            var track = new FrameworkElementFactory(typeof(GuideScrollTrack), "PART_Track");
            var style = new Style(typeof(ScrollBar));
            var vertical = new Trigger { Property = ScrollBar.OrientationProperty, Value = Orientation.Vertical };
            vertical.Setters.Add(new Setter(WidthProperty, 12.0));
            vertical.Setters.Add(new Setter(TemplateProperty, new ControlTemplate(typeof(ScrollBar)) { VisualTree = track }));
            style.Triggers.Add(vertical);
            Resources.Add(typeof(ScrollBar), style);
        }

        protected static Brush ThemeBrush(string lightHex, string darkHex)
        {
            var light = (Color)ColorConverter.ConvertFromString(lightHex);
            var dark = (Color)ColorConverter.ConvertFromString(darkHex);
            var source = new SolidColorBrush(darkTheme ? dark : light);
            var brush = new SolidColorBrush(darkTheme ? dark : light);
            // Bound colors remain live when WPF seals a style or a drawing containing this brush.
            BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty,
                new Binding("Color") { Source = source, Mode = BindingMode.OneWay });
            themeUpdates.Add(useDark => source.Color = useDark ? dark : light);
            return brush;
        }

        internal static string ThemePreference { get; private set; }
        internal static void SetPreference(string value)
        {
            ThemePreference = value;
            RefreshTheme();
        }

        internal static void RefreshTheme()
        {
            if (ThemePreference == null) ThemePreference = StudioPreferences.Current.Theme;
            if (ThemePreference == "light" || ThemePreference == "dark")
            {
                SetPalette(ThemePreference == "dark");
                return;
            }
            try
            {
                const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                object value = Microsoft.Win32.Registry.GetValue(key, "AppsUseLightTheme", 1);
                SetPalette(value is int && (int)value == 0);
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.IO.IOException) { }
        }

        protected static void SetPalette(bool useDark)
        {
            if (darkTheme == useDark) return;
            darkTheme = useDark;
            foreach (var update in themeUpdates) update(useDark);
        }

        // Draw once per surface. Shapes share live brushes with controls and stay off the input path.
        protected static UIElement BloomArt()
        {
            var sky = new Canvas { Width = 200, Height = 164, ClipToBounds = true,
                IsHitTestVisible = false, Focusable = false, SnapsToDevicePixels = false };
            Action<string, Brush, double, double> path = (data, brush, alpha, width) => {
                var g = Geometry.Parse(data);
                g.Freeze();
                sky.Children.Add(new System.Windows.Shapes.Path {
                    Data = g, Opacity = alpha, Fill = width > 0 ? null : brush,
                    Stroke = width > 0 ? brush : null, StrokeThickness = width
                });
            };
            var mist = new System.Windows.Shapes.Ellipse {
                Width = 170, Height = 130, Opacity = .40, Fill = Halo,
                OpacityMask = new RadialGradientBrush(Brushes.Black.Color, Brushes.Transparent.Color) };
            Canvas.SetLeft(mist, 20);
            Canvas.SetTop(mist, 14);
            sky.Children.Add(mist);
            path("M-14 37 C48 153 189 91 225 -6 M-10 40 C56 161 202 93 218 -5 " +
                "M-18 152 Q71 26 210 47", Bloom, .43, .8);
            path("M0 114 A82 82 0 0 1 157 168 M16 161 A75 75 0 0 1 143 57", Halo, .65, .9);
            path("M-4 67 Q24 148 103 166 H-4 Z M116 166 Q191 139 207 85 V166 Z", Halo, .28, 0);
            path("M-1 82 Q23 106 29 142 Q17 120 5 111 Q37 148 51 165 H-1 Z " +
                "M50 164 Q16 120 25 92 Q29 117 45 137 Q39 110 56 91 Q44 120 59 164 Z " +
                "M186 165 Q156 133 173 105 Q170 131 185 142 Q181 118 209 95 L203 166 Z", Bloom,.28,0);
            path("M0 129 Q24 143 38 176 M-4 92 Q35 147 91 171 M6 80 Q25 132 84 168 " +
                "M58 168 Q54 136 77 116 Q64 138 70 167 M110 167 Q162 145 199 105 " +
                "M127 173 Q165 152 198 117 M191 171 Q172 136 145 132 Q169 143 175 166", Bloom, .62, .82);
            path("M123 76 Q121 61 111 60 Q121 59 123 44 Q124 59 136 60 Q124 61 123 76 Z " +
                "M48 53 Q47 45 42 44 Q47 43 48 35 Q49 43 54 44 Q49 45 48 53 Z " +
                "M163 108 L165 102 L167 108 L165 114 Z", Accent, .88, 0);
            path("M96 111 Q97 99 106 97 Q104 108 96 111 Z M149 23 Q144 32 137 33 Q141 23 149 23 Z " +
                "M64 77 l2 -2 l2 2 l-2 2 Z M181 32 l1.5 -1.5 l1.5 1.5 l-1.5 1.5 Z " +
                "M141 84 l1 -1 l1 1 l-1 1 Z M86 25 l1 -1 l1 1 l-1 1 Z", Bloom,.78,0);
            return sky;
        }
    }
}
