using System;
using System.Globalization;
using System.IO;
using System.Security;

namespace AtriKeys
{
    // Only presentation state lives here. The user's catalog and totals retain their original format.
    internal sealed class StudioPreferences
    {
        private static readonly string FilePath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "窗口设置.ini");
        internal static readonly StudioPreferences Current = Read();
        internal string Theme = "system";
        internal string Motion = "full";
        internal string LastPage = "brushes";
        internal int WorkflowStep;
        internal int PracticeStep;
        internal bool WorkflowPractice;
        internal string BrushLibrary;
        internal bool Collapsed;
        internal bool PickOnClick;
        internal string CardView = "standard";
        internal int CardColumns; // 0 adapts to the selected view and the current window.
        internal double Width = 1180, Height = 800;
        internal bool Maximized;
        internal bool SaveError;

        private static StudioPreferences Read()
        {
            var settings = new StudioPreferences();
            try
            {
                if (!File.Exists(FilePath)) return settings;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 1) continue;
                    var value = line.Substring(eq + 1).Trim();
                    int number;
                    switch (line.Substring(0, eq))
                    {
                        case "theme":
                            if (value == "dark" || value == "light" || value == "system") settings.Theme = value;
                            break;
                        case "motion":
                            if(value=="full"||value=="system"||value=="reduced")settings.Motion=value;
                            break;
                        case "page":
                            if (value == "stats" || value == "catalog" || value == "brushes" || value=="psbrushes" || value=="lab" || value=="materials" || value=="workflow" || value=="orbit") settings.LastPage = value;
                            break;
                        case "workflowStep":
                            if(Int32.TryParse(value,out number)&&number>=0&&number<12)settings.WorkflowStep=number;
                            break;
                        case "practiceStep":
                            if(Int32.TryParse(value,out number)&&number>=0&&number<7)settings.PracticeStep=number;
                            break;
                        case "workflowPack": settings.WorkflowPractice=value=="practice"; break;
                        case "compact": settings.Collapsed = value == "1"; break;
                        case "pickOnClick": settings.PickOnClick = value=="1"; break;
                        case "smallCards": settings.CardView = value=="1"?"compact":"standard"; break;
                        case "cardView":
                            if(value=="standard"||value=="compact"||value=="immersive")settings.CardView=value;
                            break;
                        case "cardColumns":
                            if(Int32.TryParse(value,out number)&&number>=0&&number<=6)settings.CardColumns=number;
                            break;
                        case "brushLibrary": settings.BrushLibrary = value; break;
                        case "maximized": settings.Maximized = value == "1"; break;
                        case "width":
                            if (Int32.TryParse(value, out number) && number >= 880 && number <= 16384) settings.Width = number;
                            break;
                        case "height":
                            if (Int32.TryParse(value, out number) && number >= 560 && number <= 16384) settings.Height = number;
                            break;
                    }
                }
            }
            catch (IOException) { }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            return settings;
        }

        internal void Save()
        {
            string text = String.Format(CultureInfo.InvariantCulture,
                "theme={0}\npage={1}\ncompact={2}\nwidth={3:0}\nheight={4:0}\nmaximized={5}\n",
                Theme, LastPage, Collapsed ? 1 : 0, Width, Height, Maximized ? 1 : 0);
            text += "motion=" + Motion + "\n";
            text += "workflowStep=" + WorkflowStep + "\n";
            text += "practiceStep=" + PracticeStep + "\nworkflowPack=" + (WorkflowPractice?"practice":"portrait") + "\n";
            text += "pickOnClick="+(PickOnClick?"1":"0")+"\ncardView="+CardView+"\ncardColumns="+CardColumns+"\n";
            if (!String.IsNullOrEmpty(BrushLibrary)) text += "brushLibrary=" + BrushLibrary + "\n";
            try { GuideData.WriteTextAtomically(FilePath, text); SaveError = false; }
            catch (IOException) { SaveError = true; }
            catch (SecurityException) { SaveError = true; }
            catch (UnauthorizedAccessException) { SaveError = true; }
        }
    }
}
