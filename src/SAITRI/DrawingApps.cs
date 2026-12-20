using System;
using System.IO;
using System.Linq;

namespace AtriKeys
{
    internal sealed class DrawingApp
    {
        internal readonly string Id, Name, Mark, Process, Support;
        internal DrawingApp(string id,string name,string mark,string process,string support)
        { Id=id; Name=name; Mark=mark; Process=process; Support=support; }
    }

    internal static class DrawingApps
    {
        private static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
        private static readonly string FileName=Path.Combine(Root,"绘画软件.ini");
        internal static readonly DrawingApp[] All={
            new DrawingApp("sai2","PaintTool SAI 2","SAI2","sai2","读取画笔库、选笔、实测图与独立试笔"),
            new DrawingApp("photoshop","Photoshop","Ps","Photoshop","读取预设、实测笔迹、选笔与快捷键统计")
        };
        // Retain earlier registration lines as opaque data for older versions.
        private static readonly string legacyEntries="";
        internal static DrawingApp Current { get; private set; }
        internal static string Id { get {return Current.Id;} }
        internal static string Name { get {return Current.Name;} }
        internal static bool IsSai { get {return Id=="sai2";} }
        internal static bool IsPhotoshop { get {return Id=="photoshop";} }
        internal static string DirectoryPath { get {return IsSai?Root:Path.Combine(Root,"绘画软件",Id);} }
        internal static event Action Changed;
        internal static bool MatchesProcess(string name)
        {return String.Equals(Current.Process,name,StringComparison.OrdinalIgnoreCase);}

        static DrawingApps()
        {
            Current=All[0];
            try
            {
                if(!File.Exists(FileName))return;
                using(var reader=File.OpenText(FileName))
                {
                    string saved=reader.ReadLine();
                    Current=All.FirstOrDefault(a=>a.Id==saved)??All[0];
                    legacyEntries=reader.ReadToEnd();
                }
            }
            catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        internal static bool Select(DrawingApp app,out string error)
        {
            error=null;
            if(app==Current)return true;
            if(!All.Contains(app)){error="软件配置已失效。";return false;}
            if(!GuideData.TryLeaveApp(out error))return false;
            var before=Current;
            try
            {
                Current=app;
                GuideData.LoadApp();
                GuideData.WriteTextAtomically(FileName,Id+"\n"+legacyEntries);
            }
            catch(Exception ex)
            {
                Current=before;
                GuideData.LoadApp();
                error="切换失败。"+ex.GetBaseException().Message;
                return false;
            }
            var changed=Changed;
            if(changed!=null)changed();
            return true;
        }
    }
}
