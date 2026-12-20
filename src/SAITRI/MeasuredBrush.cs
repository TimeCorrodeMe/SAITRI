using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace AtriKeys
{
    internal static class MeasuredBrush
    {
        // A diameter alone is ambiguous: the two 9 px inking tools have
        // different pressure responses. Compare the actual controls and tips.
        internal sealed class Recipe
        {
            internal readonly string Kind, Tip, Texture;
            internal readonly int Diameter;
            private readonly Dictionary<string,string> controls=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);

            internal int Value(string key)
            {
                return Int32.Parse(controls[key],CultureInfo.InvariantCulture);
            }

            internal Recipe(string kind,int diameter,int minimum,int density,int floor,int hard,int sizeSense,int densitySense,
                int edge,bool pressure=true,string tip=null,string texture=null,string extra="")
            {
                Kind=kind; Diameter=diameter; Tip=tip; Texture=texture;
                string defaults="xidstr= tfmode=0 bzintf=1 fomgid=0 blotval=50 blotscl=100 blotinvf=0 blotivtf=1 blotsharpf=0 "+
                    "brslmin=0 brslsiz=50 brslrnd=0 brsldir=1 brslturnf=1 scatden=100 scatanc=1 scatang=0 scatanj=0 "+
                    "scatscl=100 scatszj=0 scatspc=25 scatsct=0 scathqsf=0 texgid=0 texval=95 texscl=100 texscr=0 "+
                    "texinvf=0 texivtf=1 densamp=0 v1dnprsf=0 flattenf=1 szprsf=1";
                if(kind!="blur")defaults+=" modstr=1836216174";
                if(kind=="water"||kind=="brush")
                    defaults+=" blend=0 dilution=0 persist=0 keepaf=0 blurthres=50 blprsf=0 dlprsf=0 blsens=100";
                foreach(string pair in (defaults+" "+extra).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries))
                {
                    int equal=pair.IndexOf('=');
                    controls[pair.Substring(0,equal)]=pair.Substring(equal+1);
                }
                controls["tidstr"]=kind;
                controls["fomcat"]=tip==null?"0":"2";
                controls["texcat"]=texture==null?"0":"2";
                controls["dnprsf"]=pressure?"1":"0";
                string[] keys={"cursize","minsize","curdens","mindens","hardness","szsens","dnsens","wavno"};
                int[] values={diameter,minimum,density,floor,hard,sizeSense,densitySense,edge};
                for(int i=0;i<keys.Length;i++)controls[keys[i]]=values[i].ToString(CultureInfo.InvariantCulture);
            }
            // The importer can recognise a resized preset. Reference swatches
            // must still match the exact size that was tested.
            internal bool Matches(SaiProfile profile,SaiTool tool,bool ignoreSize=false)
            {
                if(tool.Kind!=Kind||(!ignoreSize&&tool.Size!=Diameter/10.0))return false;
                int count=0;
                foreach(var field in tool.Parameters)
                {
                    if(IsMetadata(field.Key))continue;
                    if(ignoreSize&&field.Key=="cursize"){count++;continue;}
                    string value;
                    if(!controls.TryGetValue(field.Key,out value)||value!=field.Value)return false;
                    count++;
                }
                return count==controls.Count && Material(Tip,tool.Tip,profile.ResolveTip(tool))
                    && Material(Texture,tool.Texture,profile.ResolveTexture(tool));
            }

            // SAI2's raster tool format has a header and three dot-terminated
            // sections. Keep the native field order and omit other tools' fields.
            internal string NativeTool(string name,string tip,string texture)
            {
                const string order="modstr wavno curszscl cursize minsize curdens mindens fomgid fomcat fomnam "+
                    "blotval blotscl blotinvf blotivtf blotsharpf brslmin brslsiz brslrnd brsldir brslturnf "+
                    "scatden scatanc scatang scatanj scatscl scatszj scatspc scatsct scathqsf "+
                    "texgid texcat texnam texval texscl texscr texinvf texivtf "+
                    "blend dilution persist keepaf blurthres blurwd hardness densamp v1dnprsf flattenf "+
                    "szprsf dnprsf blprsf dlprsf szsens dnsens blsens";
                var text=new StringBuilder("tidstr=S:"+Kind+"\nxidstr=S:\nvkc=I:0\ntabflt=I:0\ntfmode=I:0\nbzintf=I:1\nname=U:"+name+"\naddt=U:\n.\n");
                foreach(var key in order.Split(' '))
                {
                    string value;
                    if(key=="curszscl")value=Kind=="airbrush"?"5":"1";
                    else if(key=="fomnam")value=tip;
                    else if(key=="texnam")value=texture;
                    else if(!controls.TryGetValue(key,out value))continue;
                    text.Append(key).Append(key=="fomnam"||key=="texnam"?"=U:":"=I:").Append(value).Append('\n');
                }
                text.Append("sbpos_patlist=I:0\npreviewbg=I:").Append(Kind=="brush"||Kind=="water"?1:0);
                return text.Append("\nshowf_fom=I:0\nshowf_tex=I:0\n.\n.\n.\n--EOF--\n").ToString();
            }

            private static bool Material(string builtIn,string name,string path)
            {
                if(builtIn==null)return String.IsNullOrEmpty(name);
                if(String.IsNullOrEmpty(path))return false;
                try
                {
                    using(var src=typeof(MeasuredBrush).Assembly.GetManifestResourceStream("AtriKeys.brushes."+builtIn))
                    using(var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                    {
                        if(src==null||src.Length!=file.Length)return false;
                        using(var a=new BinaryReader(src))
                        using(var b=new BinaryReader(file))
                            return a.ReadBytes((int)src.Length).SequenceEqual(b.ReadBytes((int)file.Length));
                    }
                }
                catch(IOException){return false;}
                catch(UnauthorizedAccessException){return false;}
            }
        }

        // Same order as BrushStudy.All. The first number is in tenths of a pixel.
        internal static readonly Recipe[] Recipes={
            new Recipe("pencil",160,12,77,16,57,99,103,3,texture:"paper.bmp",extra:"texval=36 texscl=66"),
            new Recipe("brush",90,5,100,62,54,100,120,3),
            new Recipe("pencil",350,55,32,0,63,100,100,4,false),
            new Recipe("pencil",720,36,100,0,83,104,100,4,false),
            new Recipe("brush",480,26,100,53,75,99,102,3,tip:"flat.bmp",extra:"brslmin=18 brslsiz=33 blend=12 dilution=1 persist=18"),
            new Recipe("airbrush",1450,68,16,0,23,102,106,0),
            new Recipe("blur",360,42,43,6,42,100,98,1,extra:"blurwd=21"),
            new Recipe("pencil",185,3,96,0,55,103,100,4,false,"hair.bmp",extra:"brslsiz=18"),
            new Recipe("pencil",660,29,89,24,65,107,116,4,true,"dry.bmp","fiber.bmp","brslmin=6 brslsiz=14 brslrnd=14 texval=66 texscl=82"),
            new Recipe("pencil",90,5,100,0,67,104,100,4,false),
            new Recipe("water",500,44,97,12,0,97,101,4,extra:"blend=48 dilution=28 persist=54 blurthres=72 densamp=45 v1dnprsf=1 blprsf=1"),
            new Recipe("pencil",620,9,96,37,74,101,104,4,tip:"glint.bmp",extra:"brslmin=12 brslsiz=26"),
            new Recipe("pencil",900,38,92,0,81,100,100,3,false,texture:"halftone.bmp",extra:"texval=100"),
            // Qingxi: construction, ink, flats, planes, glaze, colour and edges.
            new Recipe("pencil",180,9,72,9,52,103,107,3,texture:"qs-grain.bmp",extra:"texval=29 texscl=76"),
            new Recipe("pencil",120,7,100,0,71,99,100,4,false),
            new Recipe("brush",75,3,100,44,64,108,113,3),
            new Recipe("pencil",640,19,100,0,90,102,100,4,false),
            new Recipe("brush",540,16,100,63,78,103,105,3,tip:"qs-plane.bmp",extra:"brslmin=12 brslsiz=31 blend=9 dilution=2 persist=14"),
            new Recipe("pencil",420,39,26,0,46,102,100,3,false),
            new Recipe("water",460,31,91,8,14,100,106,3,extra:"blend=56 dilution=24 persist=46 blurthres=66 densamp=36 v1dnprsf=1 blprsf=1"),
            new Recipe("airbrush",1600,52,19,1,18,100,111,0),
            new Recipe("blur",320,34,52,8,38,102,100,1,extra:"blurwd=28"),
            // Accent tips are deliberately asymmetric.
            new Recipe("pencil",170,4,98,35,67,104,110,4,tip:"qs-hair.bmp",extra:"brslmin=5 brslsiz=22"),
            new Recipe("pencil",480,6,100,22,79,104,109,4,tip:"qs-light.bmp",extra:"brslmin=10 brslsiz=28"),
            new Recipe("pencil",340,25,100,28,81,101,107,4,texture:"qs-ice.bmp",extra:"texval=100"),
            // Practice uses its own IDs. The old recipes above still identify
            // unchanged personal copies and their matching native samples.
            new Recipe("pencil",120,14,86,12,64,98,110,3,texture:"paper.bmp",extra:"texval=42 texscl=58"),
            new Recipe("brush",140,4,100,86,76,104,102,4),
            new Recipe("pencil",580,5,100,0,94,103,100,4,false),
            new Recipe("pencil",530,10,34,0,58,100,100,3,false),
            new Recipe("water",380,18,83,16,23,105,104,3,extra:"blend=39 dilution=17 persist=33 blurthres=62 densamp=34 v1dnprsf=1 blprsf=1"),
            new Recipe("pencil",440,14,96,34,74,102,108,4,true,"dry.bmp","fiber.bmp","brslmin=8 brslsiz=16 brslrnd=12 texval=40 texscl=65"),
            new Recipe("pencil",245,4,98,35,80,106,108,4,tip:"glint.bmp",extra:"brslmin=8 brslsiz=22")
        };

        // Preset labels, key assignment, UI state and slider ranges do not paint.
        // Match the actual tip and texture even when a material is renamed.
        // Unknown controls must not silently reuse an unrelated trial.
        private static readonly HashSet<string> Metadata = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "name", "addt", "vkc", "tabflt", "sbpos_patlist", "previewbg",
            "curszscl", "scatszscl", "fomnam", "texnam"
        };

        internal static bool IsMetadata(string key)
        {
            return Metadata.Contains(key)||key.StartsWith("showf_",StringComparison.OrdinalIgnoreCase);
        }

        internal static bool Matches(SaiProfile profile,SaiTool tool,int index)
        {
            return profile!=null && tool!=null && tool.IsBrush && tool.Parameters!=null
                && Recipes[index].Matches(profile,tool);
        }

        internal static int Match(SaiProfile profile, SaiTool tool)
        {
            if (profile == null || tool == null || !tool.IsBrush || tool.Parameters == null) return -1;
            for(int i=0;i<Recipes.Length;i++)
                if(Recipes[i].Matches(profile,tool))return i;
            return -1;
        }

        private static bool WriteMaterial(SHA256 sha, BinaryWriter output, string category, string name, string file,
            bool personal)
        {
            // An empty material picker is valid in a personal scatter preset.
            // Its category is still included in the parameter digest.
            if (category == "0" || (personal && String.IsNullOrEmpty(name)))
            {
                if (!personal && !String.IsNullOrEmpty(name)) return false;
                output.Write((byte)0);
                return true;
            }
            if (String.IsNullOrEmpty(file)) return false;
            using (var input = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (input.Length < 54 || input.Length > 32 * 1024 * 1024) return false;
                output.Write((byte)32);
                output.Write(sha.ComputeHash(input));
            }
            return true;
        }

        // Personal captures also support presets that omit default fields.
        // Keep stored values in the digest and require any named material to resolve.
        internal static string PersonalSignature(SaiProfile profile, SaiTool tool)
        {
            string tipCategory, textureCategory;
            if (!tool.Parameters.TryGetValue("fomcat", out tipCategory))
                tipCategory = String.IsNullOrEmpty(tool.Tip) ? "0" : "";
            if (!tool.Parameters.TryGetValue("texcat", out textureCategory))
                textureCategory = String.IsNullOrEmpty(tool.Texture) ? "0" : "";
            return RecipeDigest(profile, tool, tipCategory, textureCategory, true);
        }

        private static string RecipeDigest(SaiProfile profile, SaiTool tool, string tipCategory, string textureCategory,
            bool personal)
        {
            try
            {
                var fields = tool.Parameters.Where(p => !Metadata.Contains(p.Key)
                    && !p.Key.StartsWith("showf_", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
                using (var sha = SHA256.Create())
                using (var data = new MemoryStream())
                using (var writer = new BinaryWriter(data, Encoding.UTF8))
                {
                    writer.Write("SAITRI.MeasuredBrush.v1");
                    writer.Write(fields.Length);
                    foreach (var field in fields)
                    {
                        if (field.Value == null) return null;
                        writer.Write(field.Key);
                        writer.Write(field.Value);
                    }
                    if (!WriteMaterial(sha, writer, tipCategory, tool.Tip, profile.ResolveTip(tool), personal)
                        || !WriteMaterial(sha, writer, textureCategory, tool.Texture, profile.ResolveTexture(tool), personal))
                        return null;
                    writer.Flush();
                    data.Position = 0;
                    return Convert.ToBase64String(sha.ComputeHash(data));
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (SecurityException) { return null; }
            catch (CryptographicException) { return null; }
        }
    }
}
