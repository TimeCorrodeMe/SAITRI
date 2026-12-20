using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AtriKeys
{
    internal static partial class BrushExchange
    {
        private static int End(int at, int size, int limit)
        {
            if (size < 0 || at < 0 || at > limit - size) throw Invalid();
            return at + size;
        }

        private static int Int32BE(byte[] b, int pos)
        {
            End(pos,4,b.Length);
            return (b[pos] << 24) | (b[pos+1] << 16) | (b[pos+2] << 8) | b[pos+3];
        }

        private static int Word(byte[] b, int pos)
        {
            End(pos,2,b.Length);
            return (b[pos] << 8) | b[pos+1];
        }

        private static bool Match(byte[] b, int pos, string value)
        {
            if (pos < 0 || pos > b.Length - value.Length) return false;
            for (int i = 0; i < value.Length; i++) if (b[pos+i] != value[i]) return false;
            return true;
        }

        private static string UnicodeText(byte[] b, ref int at, int limit)
        {
            int n = Int32BE(b,at);
            if (n < 0 || n > 2048) throw Invalid();
            int next = End(at+4,2*n,limit);
            string value = Encoding.BigEndianUnicode.GetString(b,at+4,2*n).TrimEnd('\0').Trim();
            at = next;
            return value;
        }

        // Read only the name and sample UUID inside each sampledBrush descriptor.
        // An unrecognized descriptor cannot invalidate the independent pixel data.
        private static void SampleNames(Dictionary<string,string> names, byte[] data, int start, int end)
        {
            int stop = Math.Min(end,start+16*1024*1024);
            int sample = -10000;
            string label = null;
            for (int i = start; i < stop && names.Count < AssetLimit; i++)
            {
                if (data[i] == 's' && Match(data,i,"sampledBrush"))
                {
                    sample = i; label = null;
                }
                if (i - sample > 8192) continue;
                bool name = data[i] == 'N' && Match(data,i,"Nm  TEXT");
                bool key = data[i] == 's' && Match(data,i,"sampledDataTEXT");
                if (!name && !key) continue;
                int at = i + (name ? 8 : 15);
                try
                {
                    string value = UnicodeText(data,ref at,end);
                    if (name) label = value;
                    else if (!String.IsNullOrWhiteSpace(label) && value.Length == 36) names[value] = label;
                    i = at-1;
                }
                catch (InvalidDataException) { label = null; }
            }
        }

        // Photoshop ABR and the Brushes.psp containers with the same header.
        // Computed presets and pattern data are never presented as sampled tips.
        private static void Photoshop(Batch batch, byte[] bytes, string fallback)
        {
            int version = Word(bytes,0), sub = Word(bytes,2);
            if (version == 1 || version == 2)
            {
                int start = 4;
                for (int i = 0; i < sub && !batch.Full; i++)
                {
                    int kind = Word(bytes,start);
                    int end = End(start+6,Int32BE(bytes,start+2),bytes.Length);
                    if (kind == 2)
                    {
                        int at = start+12;
                        string title = version == 2 ? UnicodeText(bytes,ref at,end) : null;
                        PhotoshopSample(batch,bytes,at+9,end,String.IsNullOrEmpty(title) ? fallback+" · "+(i+1) : title);
                    }
                    start = end;
                }
                return;
            }
            if (version < 6 || version > 10 || (sub != 1 && sub != 2))
                throw new InvalidDataException("不支持此版本的 Photoshop 画笔。");
            var names = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            int samples = -1, limit = 0;
            for (int section = 4; section <= bytes.Length-12 && Match(bytes,section,"8BIM");)
            {
                int start = section+12;
                int end = End(start,Int32BE(bytes,section+8),bytes.Length);
                if (Match(bytes,section+4,"samp")) { samples = start; limit = end; }
                if (Match(bytes,section+4,"desc")) SampleNames(names,bytes,start,end);
                section = end;
                while ((section & 3) != 0 && section < bytes.Length && bytes[section] == 0) section++;
            }
            if (samples < 0) return;
            int index = 0;
            for (int at = samples; at <= limit-4 && !batch.Full && index < 4096; index++)
            {
                int size = Int32BE(bytes,at);
                int begin = at + 4, end = End(begin,size,limit);
                int header = sub == 1 ? 47 : 301;
                if (size >= header+19)
                {
                    string label = null;
                    if (bytes[begin] == 36) names.TryGetValue(Encoding.ASCII.GetString(bytes,begin+1,36),out label);
                    try { PhotoshopSample(batch,bytes,begin+header,end,label ?? (fallback+" · "+(index+1))); }
                    catch (InvalidDataException) { /* An unsupported sample is confined to its own record. */ }
                }
                at = end + ((4-size%4)%4);
            }
        }

        private static void PhotoshopSample(Batch batch, byte[] data, int at, int end, string label)
        {
            End(at,19,end);
            long width = (long)Int32BE(data,at+12) - Int32BE(data,at+4);
            long height = (long)Int32BE(data,at+8) - Int32BE(data,at);
            if (width < 1 || width > 8192 || height < 1 || height > 8192) throw Invalid();
            int w = (int)width, h = (int)height;
            int depth = Word(data,at+16), encoding = data[at+18];
            if ((depth != 8 && depth != 16) || encoding > 1) throw Invalid();
            int stride = w * (depth/8);
            int table = at+19;
            int input = End(table,encoding == 0 ? 0 : 2*h,end);
            if (encoding == 0) End(input,stride*h,end);
            batch.Reserve(w,h);
            var pixels = new byte[w*h*4];
            var row = new byte[stride];
            for (int y = 0; y < h; y++)
            {
                if (encoding == 0)
                {
                    Buffer.BlockCopy(data,input,row,0,stride);
                    input += stride;
                }
                else
                {
                    int stop = End(input,Word(data,table+2*y),end);
                    PackBits(data,input,stop,row);
                    input = stop;
                }
                for (int x = 0; x < w; x++) pixels[4*(w*y+x)+3] = row[x*(depth/8)];
            }
            batch.Add(label,Bitmap(w,h,pixels),"Photoshop 采样笔尖",false);
        }

        private static void PackBits(byte[] data, int input, int stop, byte[] output)
        {
            int at = 0;
            while (input < stop)
            {
                int control = data[input++];
                if (control == 128) continue;
                int count = control < 128 ? control+1 : 257-control;
                int next = End(at,count,output.Length);
                if (control < 128)
                {
                    End(input,count,stop);
                    Buffer.BlockCopy(data,input,output,at,count);
                    input += count;
                }
                else
                {
                    if (input >= stop) throw Invalid();
                    byte value = data[input++];
                    for (int i = at; i < next; i++) output[i] = value;
                }
                at = next;
            }
            if (at != output.Length) throw Invalid();
        }
    }
}
