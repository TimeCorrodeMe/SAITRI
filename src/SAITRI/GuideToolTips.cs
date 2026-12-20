using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace AtriKeys
{
    internal abstract partial class SaitriWindow
    {
        protected void InstallToolTipStyle()
        {
            // WPF creates a separate popup for string-valued ToolTips.
            var resources = Application.Current == null ? Resources : Application.Current.Resources;
            if (resources.Contains(typeof(ToolTip))) return;

            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding());
            text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            text.SetValue(TextBlock.LineHeightProperty, 18.0);
            var textTemplate = new DataTemplate(typeof(string)) { VisualTree = text };

            var shell = new FrameworkElementFactory(typeof(Border), "TipPanel");
            shell.SetValue(Border.BackgroundProperty, Surface);
            shell.SetValue(Border.BorderBrushProperty, OutlineBrush);
            shell.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            shell.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            shell.SetValue(Border.PaddingProperty, new Thickness(10, 5, 10, 5));
            shell.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

            var style = new Style(typeof(ToolTip));
            style.Resources.Add(textTemplate.DataTemplateKey, textTemplate);
            style.Setters.Add(new Setter(Control.FontFamilyProperty, GuideTypography.Display));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
            style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, 306.0));
            style.Setters.Add(new Setter(FrameworkElement.UseLayoutRoundingProperty, true));
            style.Setters.Add(new Setter(ToolTipService.PlacementProperty, PlacementMode.Bottom));
            style.Setters.Add(new Setter(ToolTipService.VerticalOffsetProperty, 5.0));
            style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(ToolTip)) { VisualTree = shell }));
            style.Setters.Add(new EventSetter(System.Windows.Controls.ToolTip.OpenedEvent, new RoutedEventHandler(TipOpened)));
            resources.Add(typeof(ToolTip), style);
        }

        private static void TipOpened(object sender, RoutedEventArgs args)
        {
            var tip = (ToolTip)sender;
            tip.ApplyTemplate();
            OpenMenuFace(tip.Template.FindName("TipPanel",tip) as FrameworkElement,tip.PlacementTarget);
        }
    }
}
