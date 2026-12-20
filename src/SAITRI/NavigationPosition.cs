using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace AtriKeys
{
    internal sealed class NavigationPosition
    {
        private static string FilePath { get { return Path.Combine(DrawingApps.DirectoryPath,"浏览位置.ini"); } }
        internal string Query = "";
        internal int Page;
        internal int UnfilteredPage;

        internal static NavigationPosition Read()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                    int page, unfiltered;
                    if (lines.Length >= 3 && Int32.TryParse(lines[0], out page) && Int32.TryParse(lines[1], out unfiltered))
                        return new NavigationPosition { Page = Math.Max(0, page), UnfilteredPage = Math.Max(0, unfiltered),
                            Query = Encoding.UTF8.GetString(Convert.FromBase64String(lines[2])) };
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (FormatException) { }
            return new NavigationPosition();
        }

        internal void Write()
        {
            string text = Page.ToString(CultureInfo.InvariantCulture) + "\n" +
                UnfilteredPage.ToString(CultureInfo.InvariantCulture) + "\n" +
                Convert.ToBase64String(Encoding.UTF8.GetBytes(Query)) + "\n";
            try { GuideData.WriteTextAtomically(FilePath, text); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
        }
    }
}
