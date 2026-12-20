using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;

namespace AtriKeys
{
    // Cache once per immutable gallery snapshot. A SAI link shares its source
    // tool and must not by itself make a second copy of a recipe.
    internal static class BrushDuplicates
    {
        private static readonly HashSet<string> Metadata=new HashSet<string>(new[]{
            "name","vkc","addt","tabflt","curszscl","sbpos_patlist","previewbg","showf_fom","showf_tex"
        },StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string,string> Labels=new Dictionary<string,string>{
            {"tidstr","工具类型"},{"cursize","笔径"},{"minsize","最小直径"},{"curdens","浓度"},{"mindens","最低浓度"},
            {"hardness","硬度"},{"fomnam","笔尖"},{"texnam","纹理"},{"texval","纹理强度"},{"texscl","纹理倍率"},
            {"szsens","笔径灵敏度"},{"dnsens","浓度灵敏度"},{"szprsf","笔径压感"},{"dnprsf","浓度压感"},
            {"blend","混色"},{"dilution","水分"},{"persist","延伸"},{"blurwd","晕染宽度"},{"brslsiz","笔毛尺寸"},
            {"brslmin","最小笔毛"},{"brslrnd","笔毛随机"},{"wavno","边缘形状"},{"fomcat","笔尖类型"},
            {"texcat","纹理类型"},{"opacity","不透明度"},{"scatspc","散布间距"},{"scatden","散布密度"}
        };

        private static string Key(SaiTool tool)
        {
            var text=new StringBuilder();
            foreach(var pair in tool.Parameters.OrderBy(f=>f.Key,StringComparer.OrdinalIgnoreCase))
            {
                if(Metadata.Contains(pair.Key)||String.Equals(pair.Key,"cursize",StringComparison.OrdinalIgnoreCase))continue;
                text.Append(pair.Key.ToLowerInvariant()).Append('=').Append(pair.Value.Length).Append(':').Append(pair.Value);
            }
            return text.ToString();
        }

        private sealed class Index
        {
            internal readonly HashSet<int> Ids=new HashSet<int>();
            internal readonly Dictionary<int,string> Keys;
            internal readonly SaiTool[] Unique;
            internal Index(SaiProfile profile)
            {
                Unique=profile.Brushes.GroupBy(b=>b.TargetId).Select(g=>g.First()).ToArray();
                Keys=Unique.ToDictionary(t=>t.TargetId,Key);
                foreach(var g in Unique.GroupBy(t=>Keys[t.TargetId]))
                    if(g.Skip(1).Any())foreach(var t in g)Ids.Add(t.Id);
            }
        }
        private static readonly ConditionalWeakTable<SaiProfile,Index> Cache=new ConditionalWeakTable<SaiProfile,Index>();
        private static Index Lookup(SaiProfile profile){return Cache.GetValue(profile,p=>new Index(p));}
        internal static HashSet<int> Find(SaiProfile profile){return Lookup(profile).Ids;}

        internal static SaiTool[] Related(SaiProfile profile,SaiTool tool)
        {
            var index=Lookup(profile);
            string key=index.Keys[tool.TargetId];
            return index.Unique.Where(t=>t.TargetId!=tool.TargetId&&
                    (index.Keys[t.TargetId]==key||String.Equals(t.Name,tool.Name,StringComparison.OrdinalIgnoreCase)))
                .OrderBy(t=>index.Keys[t.TargetId]!=key).ThenBy(t=>Math.Abs(t.Size-tool.Size)).ToArray();
        }

        private static string Value(SaiTool tool,string name)
        {
            if(name=="cursize")return tool.Size.ToString("0.#")+" px";
            string value;
            if(!tool.Parameters.TryGetValue(name,out value)||String.IsNullOrEmpty(value))return "—";
            if(name=="szprsf"||name=="dnprsf")return value=="1"?"开":"关";
            if(name=="minsize"||name=="curdens"||name=="mindens"||name=="texval")return value+"%";
            return value;
        }

        internal static IEnumerable<string> Differences(IList<SaiTool> tools)
        {
            var keys=tools.SelectMany(t=>t.Parameters.Keys).Select(k=>k.ToLowerInvariant())
                .Where(k=>!Metadata.Contains(k)).Distinct().OrderBy(k=>k=="cursize"?0:Labels.ContainsKey(k)?1:2);
            foreach(var key in keys)
            {
                var values=tools.Select(t=>Value(t,key)).ToArray();
                if(values.Distinct().Count()<2)continue;
                string label;
                yield return (Labels.TryGetValue(key,out label)?label:key)+"　"+String.Join("  ·  ",values);
            }
        }
    }
}
