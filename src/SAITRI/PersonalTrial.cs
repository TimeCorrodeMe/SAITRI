using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    // The decoded bitmap owns its timing data. Old cards can finish their
    // replay while a replacement PNG gets an independent binding.
    internal sealed class PersonalTrial
    {
        private static readonly ConditionalWeakTable<BitmapSource,PersonalTrial> trials=
            new ConditionalWeakTable<BitmapSource,PersonalTrial>();
        internal readonly InkPlan Plan;
        internal readonly Brush Ground;
        internal long Bytes { get { return 4L*(Plan.Ink.Length*3+Plan.Changed.Length); } }

        private PersonalTrial(InkPlan plan)
        {
            Plan=plan;
            int rgb=plan.Paper[0];
            Ground=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
            Ground.Freeze();
        }

        internal static PersonalTrial For(BitmapSource photo)
        {
            PersonalTrial trial;
            return photo!=null&&trials.TryGetValue(photo,out trial)?trial:null;
        }

        // Read with the PNG on the thumbnail/detail worker. A recorded time
        // map is in original pixel coordinates, never a cropped preview.
        internal static void Attach(string file,BitmapSource photo)
        {
            if(photo.PixelWidth!=BrushPath.Width||photo.PixelHeight!=BrushPath.Height)return;
            string timing=Path.ChangeExtension(file,".ink");
            if(!File.Exists(timing))return;
            try
            {
                string start=Path.ChangeExtension(file,".paper.png");
                var paper=File.Exists(start)?UserSwatch.Decode(start,2048,false):null;
                if(paper!=null&&(paper.PixelWidth!=photo.PixelWidth||paper.PixelHeight!=photo.PixelHeight))return;
                InkPlan plan;
                using(var stream=File.OpenRead(timing))plan=InkPlan.FromStream(photo,paper,stream);
                if(!(plan.Feather>0&&plan.Feather<=1)||plan.Changed.Length==0)return;
                // Reject an unrelated map even if its dimensions match.
                for(int i=0;i<plan.Ink.Length;i++)
                    if((plan.Ink[i]!=plan.Paper[i])!=(plan.Visits[i]!=0))return;
                trials.Add(photo,new PersonalTrial(plan));
            }
            catch(Exception ex)
            {
                // Keep the current personal still usable without a replay.
                if(!UserSwatch.ImageError(ex))throw;
            }
        }

        internal static void Invalidate(string file)
        {
            File.Delete(Path.ChangeExtension(file,".ink"));
            File.Delete(Path.ChangeExtension(file,".paper.png"));
        }
    }
}
