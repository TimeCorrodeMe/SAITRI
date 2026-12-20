using System;
using System.Reflection;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    // A reference is valid only for its original brush and unmodified preset path.
    internal sealed class SaiPathTrial
    {
        private static readonly SaiPathTrial[] trials={
            // Mode zero is a brush-specific gesture. It never replaces an editor preset.
            new SaiPathTrial(0,0,"sketch","草稿"),
            new SaiPathTrial(1,6,"lash","眼线"),
            new SaiPathTrial(2,0,"marker","叠涂"),
            new SaiPathTrial(3,0,"block","铺面"),
            new SaiPathTrial(4,0,"plane","切面",paintedPaper:true),
            new SaiPathTrial(5,0,"spray","柔光"),
            new SaiPathTrial(6,0,"blend","晕边",paintedPaper:true),
            new SaiPathTrial(7,5,"hair","发束"),
            new SaiPathTrial(8,0,"dry","枯锋"),
            new SaiPathTrial(9,0,"arc","接笔"),
            new SaiPathTrial(10,0,"water","揉边",paintedPaper:true),
            new SaiPathTrial(11,0,"glint","亮带",paintedPaper:true),
            new SaiPathTrial(12,0,"halftone","网点"),
            new SaiPathTrial(13,0,"qs-sketch","草稿",paintedPaper:true),
            new SaiPathTrial(14,0,"qs-arc","接笔",paintedPaper:true),
            new SaiPathTrial(15,0,"qs-lash","五官",paintedPaper:true),
            new SaiPathTrial(16,0,"qs-flat","铺色",paintedPaper:true),
            new SaiPathTrial(17,0,"qs-plane","阴影",paintedPaper:true),
            new SaiPathTrial(18,0,"qs-veil","叠涂",paintedPaper:true),
            new SaiPathTrial(19,0,"qs-water","混色",paintedPaper:true),
            new SaiPathTrial(20,0,"qs-air","喷涂",paintedPaper:true),
            new SaiPathTrial(21,0,"qs-soft","晕染",paintedPaper:true),
            new SaiPathTrial(22,0,"qs-hair","发丝",paintedPaper:true),
            new SaiPathTrial(23,0,"qs-light","高光",paintedPaper:true),
            new SaiPathTrial(24,0,"qs-ice","眼睛",paintedPaper:true)
        };

        private readonly int study;
        private readonly int pattern;
        internal readonly string Label, Input;
        internal readonly BitmapSource Sample;
        internal readonly Lazy<BitmapSource> Paper;
        internal readonly Lazy<InkPlan> Playback;

        private SaiPathTrial(int brush,int mode,string key,string label,string input="虚拟笔连续压感",bool paintedPaper=false)
        {
            study=brush;
            pattern=mode;
            Label=label;
            Input=input;
            string resource="AtriKeys.brushes.sai-"+key;
            Sample=Read(resource+".png");
            if(paintedPaper)Paper=new Lazy<BitmapSource>(()=>Read(resource+".paper.png"));
            Playback=new Lazy<InkPlan>(()=>InkPlan.Recorded(Sample,Paper==null?null:Paper.Value,resource+".ink"));
        }

        private static BitmapSource Read(string resource)
        {
            using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                var image=BitmapFrame.Create(data,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                image.Freeze();
                return image;
            }
        }

        internal static SaiPathTrial Find(int studyIndex)
        {
            foreach(var trial in trials)if(trial.study==studyIndex)return trial;
            return null;
        }

        internal static int Pattern(int studyIndex)
        {
            var trial=Find(studyIndex);
            return trial==null?0:trial.pattern;
        }
    }
}
