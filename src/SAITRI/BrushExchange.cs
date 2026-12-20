using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AtriKeys
{
    internal sealed class BrushAsset
    {
        internal string Name;
        internal BitmapSource Image;
        internal bool PreviewOnly;
        internal string Description;
    }

    internal static partial class BrushExchange
    {
        private const string Raster = "*.png;*.bmp;*.jpg;*.jpeg;*.tif;*.tiff";
        private const string Native = "*.abr;*.psp";
        private const string Patterns = Native + ";" + Raster;
        private static readonly HashSet<string> Extensions = new HashSet<string>(
            Patterns.Split(';').Select(pattern => pattern.Substring(1)),StringComparer.OrdinalIgnoreCase);
        internal static string Filter
        {
            get { return "画笔与图像|" + Patterns + "|Photoshop 采样笔尖|" + Native + "|图像与纹理|" + Raster; }
        }

        private const int FileLimit = 192 * 1024 * 1024;
        private const int EntryLimit = 48 * 1024 * 1024;
        private const int AssetLimit = 512;
        private const int PixelLimit = 32 * 1024 * 1024;

        private static InvalidDataException Invalid()
        {
            return new InvalidDataException("画笔文件不完整或格式不受支持。");
        }

        private static int Pixels(int width, int height)
        {
            if (width < 1 || height < 1 || width > 8192 || height > 8192 || width * height > 25000000)
                throw Invalid();
            return width * height;
        }

        private sealed class Batch
        {
            internal readonly List<BrushAsset> Items = new List<BrushAsset>();
            internal int Remaining = PixelLimit;
            internal bool Full { get { return Items.Count >= AssetLimit || Remaining == 0; } }
            internal void Reserve(int w, int h)
            {
                int n = Pixels(w,h);
                if (n > Remaining || Full) throw new InvalidDataException("画笔包过大，请拆分后导入。");
                Remaining -= n;
            }
            internal void Add(string name, BitmapSource image, string description, bool preview)
            {
                if (!image.IsFrozen) image.Freeze();
                Items.Add(new BrushAsset { Name = SafeName(name), Image = image, PreviewOnly = preview,
                    Description = description + " · " + image.PixelWidth + " × " + image.PixelHeight });
            }
        }

        private static string SafeName(string text)
        {
            var clean = new string((text ?? "").Where(c => !Char.IsControl(c)).Take(128).ToArray()).Trim();
            return clean.Length == 0 ? "笔尖" : clean;
        }

        internal static List<BrushAsset> Read(string file)
        {
            var batch = new Batch();
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (!Extensions.Contains(ext))
                throw new InvalidDataException("请拖入 Photoshop 的 ABR、Brushes.psp 或 PNG、BMP、JPEG、TIFF 图片。");
            var name = Path.GetFileNameWithoutExtension(file);
            using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (input.Length < 4) throw Invalid();
                if (input.Length > FileLimit) throw new InvalidDataException("单个画笔包不能超过 192 MB。");
                var data = ReadBytes(input, (int)input.Length);
                if (ext == ".abr" || ext == ".psp") Photoshop(batch, data, name);
                else Image(batch, data, name);
            }
            if (batch.Items.Count == 0)
                throw new InvalidDataException("未找到采样笔尖。可在 Photoshop 中导出笔尖图片后再导入。");
            return batch.Items;
        }

        private static byte[] ReadBytes(Stream input, int length)
        {
            var bytes = new byte[length];
            for (int n = 0; n < length;)
            {
                int read = input.Read(bytes, n, length - n);
                if (read == 0) throw Invalid();
                n += read;
            }
            return bytes;
        }

        private static BitmapSource Bitmap(int w, int h, byte[] bgra)
        {
            var result = BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,bgra,w * 4);
            result.Freeze();
            return result;
        }

        private static byte[] ColorBytes(BitmapSource source)
        {
            int w = source.PixelWidth, h = source.PixelHeight;
            var bytes = new byte[Pixels(w,h) * 4];
            if (source.Format != PixelFormats.Bgra32)
                source = new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
            source.CopyPixels(bytes, w * 4, 0);
            return bytes;
        }

        // Transparent stamps carry coverage in alpha, including white-on-transparent
        // tips. For opaque textures use darkness.
        private static void MakeMask(byte[] pixels)
        {
            bool alpha = false;
            for (int i = 3; i < pixels.Length; i += 4)
                if (pixels[i] < 255) { alpha = true; break; }
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (!alpha)
                {
                    int gray = (29 * pixels[i] + 150 * pixels[i+1] + 77 * pixels[i+2] + 128) >> 8;
                    pixels[i+3] = (byte)(255 - gray);
                }
                pixels[i] = pixels[i+1] = pixels[i+2] = 0;
            }
        }

        private static void Image(Batch batch, byte[] bytes, string name)
        {
            if (bytes.Length < 8) throw Invalid();
            if (bytes[0] == 137 && Match(bytes,1,"PNG\r\n\u001a\n"))
                Pixels(Int32BE(bytes,16),Int32BE(bytes,20));
            using (var memory = new MemoryStream(bytes,false))
            {
                var decoder = BitmapDecoder.Create(memory, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand);
                var frame = decoder.Frames[0];
                int w = frame.PixelWidth, h = frame.PixelHeight;
                batch.Reserve(w,h);
                var pixels = ColorBytes(frame);
                MakeMask(pixels);
                batch.Add(name,Bitmap(w,h,pixels),"位图笔尖",false);
            }
        }

        internal static void SavePng(string path, BitmapSource image)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            Save(path,encoder.Save);
        }

        private static void Save(string path, Action<Stream> write)
        {
            string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew,FileAccess.Write,FileShare.None))
                { write(file); file.Flush(true); }
                if (File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static List<string> FolderFiles(string directory)
        {
            var files = new List<string>();
            if (String.IsNullOrWhiteSpace(directory)) return files;
            const int maxFolders = 128;
            var pending = new Queue<string>();
            pending.Enqueue(directory);
            int folders = 1;
            for (int depth = 0; depth <= 2 && pending.Count != 0; depth++)
            {
                int level = pending.Count;
                while (level-- > 0 && files.Count < AssetLimit)
                {
                    string path = pending.Dequeue();
                    try
                    {
                        var folder = new DirectoryInfo(path);
                        if (!folder.Exists || (folder.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        foreach (var entry in folder.EnumerateFileSystemInfos())
                        {
                            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            if ((entry.Attributes & FileAttributes.Directory) != 0)
                            {
                                if (depth < 2 && folders < maxFolders) { pending.Enqueue(entry.FullName); folders++; }
                            }
                            else if (Extensions.Contains(entry.Extension))
                            {
                                files.Add(entry.FullName);
                                if (files.Count >= AssetLimit) break;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        if (!SkipFolder(ex) && !(ex is ArgumentException) && !(ex is NotSupportedException)) throw;
                    }
                }
            }
            return files.OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase).ToList();
        }

        internal static List<string> Discover(string appId)
        {
            var files = new List<string>();
            if (appId != "photoshop") return files;
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var roots = new List<string>();
            foreach (var dir in new[] { roaming, programs })
                foreach (var product in Children(Path.Combine(dir,"Adobe"),"Adobe Photoshop *"))
                {
                    roots.Add(Path.Combine(product,"Presets","Brushes"));
                    string psp = Path.Combine(product,Path.GetFileName(product) + " Settings","Brushes.psp");
                    if (File.Exists(psp)) files.Add(psp);
                }
            for (int i = 0; i < Math.Min(roots.Count,256) && files.Count < AssetLimit; i++)
            {
                try
                {
                    if (!Directory.Exists(roots[i]) || (File.GetAttributes(roots[i]) & FileAttributes.ReparsePoint) != 0) continue;
                    foreach (var path in Directory.EnumerateFiles(roots[i]).Take(4096))
                        if (Path.GetExtension(path).Equals(".abr",StringComparison.OrdinalIgnoreCase))
                        { files.Add(path); if (files.Count >= AssetLimit) break; }
                    if (roots.Count < 256) roots.AddRange(Children(roots[i],"*"));
                }
                catch (Exception ex) { if (!SkipFolder(ex)) throw; }
            }
            return files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static bool SkipFolder(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException;
        }

        private static IEnumerable<string> Children(string dir, string pattern)
        {
            try { return Directory.EnumerateDirectories(dir,pattern).Take(128).ToArray(); }
            catch (Exception ex) { if (!SkipFolder(ex)) throw; return new string[0]; }
        }
    }
}
