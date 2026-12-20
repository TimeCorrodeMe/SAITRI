using System;
using System.Linq;

namespace AtriKeys
{
    // Study indices are global so existing samples and recorded strokes keep
    // their identity. A pack controls the display order and group boundary.
    internal sealed class BrushPack
    {
        internal static readonly BrushPack Default=new BrushPack("角色插画","从起稿到高光","晴汐",9,Enumerable.Range(13,12).ToArray());
        internal static readonly BrushPack Classic=new BrushPack("基础练习","从速写到淡彩","澄墨",5,Enumerable.Range(25,7).ToArray());
        internal static readonly BrushPack[] All={Default,Classic};
        // Keep historical IDs and grouping for personal tools. The old set is
        // deliberately absent from the gallery and the new import checklist.
        internal static readonly BrushPack Legacy=new BrushPack("基础练习","旧版","澄墨",9,
            new[]{0,9,1,3,4,2,10,5,6,7,8,11,12});

        internal readonly string Name,Description,LegacyName;
        internal readonly int[] Order;
        private readonly int commonCount;

        private BrushPack(string name,string description,string legacyName,int common,int[] order)
        {
            Name=name;
            Description=description;
            LegacyName=legacyName;
            commonCount=common;
            Order=order;
        }

        internal static BrushPack ForStudy(int index)
        {
            return Array.IndexOf(Legacy.Order,index)>=0?Legacy:All.First(pack=>Array.IndexOf(pack.Order,index)>=0);
        }

        internal bool IsSpecial(int index)
        {
            return Array.IndexOf(Order,index)>=commonCount;
        }

        internal string GroupName(bool special,bool legacy=false)
        {
            return (legacy?LegacyName:Name)+(special?"·特殊":"·常用");
        }
    }
}
