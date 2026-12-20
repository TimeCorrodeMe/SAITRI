using System;
using System.Windows;
using System.Windows.Media;
using System.Xml;

namespace SaitriSetup
{
    // The Illustrator export only contains solid fills and two-stop linear gradients.
    // Keep Windows icons and the animated vector artwork on the same color model.
    internal static class ActionArt
    {
        static Color Rgb(string text){return (Color)ColorConverter.ConvertFromString(text);}

        internal static Brush Fill(XmlDocument sheet,XmlElement path)
        {
            string fill=path.GetAttribute("fill");
            if(!fill.StartsWith("url(#",StringComparison.Ordinal))return new SolidColorBrush(Rgb(fill));
            var gradient=(XmlElement)sheet.SelectSingleNode("//*[@id='"+fill.Substring(5,fill.Length-6)+"']");
            var stops=gradient.GetElementsByTagName("stop");
            Func<string,double> value=name=>Double.Parse(gradient.GetAttribute(name),System.Globalization.CultureInfo.InvariantCulture);
            return new LinearGradientBrush(Rgb(((XmlElement)stops[0]).GetAttribute("stop-color")),
                Rgb(((XmlElement)stops[1]).GetAttribute("stop-color")),
                new Point(value("x1"),value("y1")),new Point(value("x2"),value("y2")));
        }
    }
}
