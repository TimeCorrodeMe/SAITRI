using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace AtriKeys
{
    internal static class SaiTrialCapture
    {
        private const int Width = 720, Height = 340;
        private static readonly string Root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "试笔画布");
        private static readonly string AppPath = Path.Combine(Root, "SAI2程序.txt");
        private static readonly object Sync = new object();

        private static bool FileError(Exception error)
        {
            return UserSwatch.ImageError(error) || error is Win32Exception || error is COMException;
        }

        private static bool IsSai(string path)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) ||
                    path.StartsWith(@"\\", StringComparison.Ordinal) || !File.Exists(path)) return false;
                var info = FileVersionInfo.GetVersionInfo(path);
                return String.Equals(info.OriginalFilename, "sai2.exe", StringComparison.OrdinalIgnoreCase)
                    && (info.ProductName ?? "").IndexOf("PaintTool SAI", StringComparison.OrdinalIgnoreCase) >= 0
                    && (info.CompanyName ?? "").IndexOf("SYSTEMAX", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception ex) { if (!FileError(ex)) throw; return false; }
        }

        private static string FindShortcut()
        {
            object shell = null;
            try
            {
                Type type = Type.GetTypeFromProgID("WScript.Shell");
                if (type == null) return null;
                shell = Activator.CreateInstance(type);
                foreach (var folder in new[] { Environment.SpecialFolder.DesktopDirectory,
                                                Environment.SpecialFolder.CommonDesktopDirectory,
                                                Environment.SpecialFolder.Programs,
                                                Environment.SpecialFolder.CommonPrograms })
                {
                    string root = Environment.GetFolderPath(folder);
                    if (!Directory.Exists(root)) continue;
                    foreach (string file in Directory.GetFiles(root, "*SAI*.lnk"))
                    {
                        object shortcut = null;
                        try
                        {
                            shortcut = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { file });
                            var dest = (string)shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                            if (IsSai(dest)) return dest;
                        }
                        catch (TargetInvocationException) { }
                        finally { if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.ReleaseComObject(shortcut); }
                    }
                }
            }
            catch (Exception ex) { if (!FileError(ex) && !(ex is TargetInvocationException)) throw; }
            finally { if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell); }
            return null;
        }

        internal static string FindSaiExecutable()
        {
            try
            {
                if (File.Exists(AppPath))
                {
                    string saved = File.ReadAllText(AppPath).Trim();
                    if (IsSai(saved)) return saved;
                }
            }
            catch (Exception ex) { if (!FileError(ex)) throw; }
            foreach (var process in Process.GetProcessesByName("sai2"))
                using (process)
                {
                    try
                    {
                        string path = process.MainModule.FileName;
                        if (IsSai(path)) return path;
                    }
                    catch (Exception ex) { if (!FileError(ex)) throw; }
                }
            const string suffix = @"\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\sai2.exe";
            foreach (string hive in new[] { "HKEY_CURRENT_USER", "HKEY_LOCAL_MACHINE" })
            {
                try
                {
                    var path = Registry.GetValue(hive + suffix, "", null) as string;
                    if (IsSai(path)) return path;
                }
                catch (Exception ex) { if (!FileError(ex)) throw; }
            }
            return FindShortcut();
        }

        internal static string Open(SaiProfile profile, SaiTool tool, string executable)
        {
            if (!IsSai(executable)) throw new InvalidDataException("请选择本机 PaintTool SAI 2 的程序文件。");
            string file = Prepare(profile, tool);
            using (Process.Start(new ProcessStartInfo {
                FileName = executable, Arguments = "\"" + file + "\"", UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(executable)
            })) { }
            // Remembering the executable is optional once the canvas has opened.
            try { WriteAtomic(AppPath, executable); }
            catch (Exception ex) { if (!FileError(ex)) throw; }
            return file;
        }

        private static string Hash(string value)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value)), 0, 12).Replace("-", "");
        }

        private static string Folder(SaiProfile profile)
        {
            return Path.Combine(Root, Hash(profile.SettingsPath.ToUpperInvariant()));
        }

        private static string RecipeFolderName(SaiProfile profile, SaiTool tool)
        {
            string recipe = MeasuredBrush.PersonalSignature(profile, tool);
            // When a referenced texture is missing, use the entire saved profile
            // revision. Never carry an unidentified recipe across revisions.
            return tool.TargetId.ToString(CultureInfo.InvariantCulture) + "-" +
                Hash(recipe ?? ("unverified:" + profile.Fingerprint));
        }

        private static byte[] Paper(string kind)
        {
            bool color = kind == "water" || kind == "blur" || kind == "smudge";
            var pixels = new byte[Width * Height * 4];
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int pos = (y * Width + x) * 4;
                int rgb = color ? (x < Width / 2 + (Height / 2 - y) / 4 ? 0x9DB1D0 : 0xE6BEA6) : 0xF8F7F5;
                pixels[pos] = (byte)rgb;
                pixels[pos + 1] = (byte)(rgb >> 8);
                pixels[pos + 2] = (byte)(rgb >> 16);
                pixels[pos + 3] = 255;
            }
            return pixels;
        }

        internal static string Prepare(SaiProfile profile, SaiTool tool)
        {
            if (profile == null || tool == null || !tool.IsBrush) throw new ArgumentException("请选择一支画笔。");
            lock (Sync)
            {
                string dir = Path.Combine(Folder(profile), RecipeFolderName(profile, tool));
                Directory.CreateDirectory(dir);
                string existing = Directory.GetFiles(dir, "试笔-*.png").FirstOrDefault();
                if (existing != null) return existing;
                string name = new string((tool.Name ?? "").Take(28).Select(c =>
                    Char.IsSurrogate(c) || Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c).ToArray());
                string path = Path.Combine(dir, "试笔-" + name + ".png");
                string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    var image = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, Paper(tool.Kind), Width * 4);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using (var stream = File.Open(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) encoder.Save(stream);
                    File.Move(tmp, path);
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
                return path;
            }
        }

        private static void WriteAtomic(string path, string content)
        {
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, content);
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        // Hold a read-only lease and read the final PNG marker before decoding.
        // SAI can replace the file or have an encoding dialog open during a poll.
        private static BitmapSource ReadDrawing(string file, string kind, out string digest)
        {
            digest = null;
            using (var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length < 32 || stream.Length > 8 * 1024 * 1024) return null;
                byte[] end = { 0, 0, 0, 0, 73, 69, 78, 68, 174, 66, 96, 130 };
                stream.Seek(-end.Length, SeekOrigin.End);
                foreach (byte b in end) if (stream.ReadByte() != b) return null;
                stream.Position = 0;
                var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand);
                var frame = decoder.Frames[0];
                if (frame.PixelWidth != Width || frame.PixelHeight != Height) return null;
                var image = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                var pixels = new byte[Width * Height * 4];
                image.CopyPixels(pixels, Width * 4, 0);
                var baseline = Paper(kind);
                // An unchanged piece of paper can be re-encoded by SAI2 with a
                // different color profile. Both a plain and a two-tone template
                // remain flat within their original color regions in that case.
                bool painted = false;
                int last = pixels.Length - 4;
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    int sample = baseline[i] == baseline[0] ? 0 : last;
                    if (pixels[i] != pixels[sample] || pixels[i + 1] != pixels[sample + 1]
                        || pixels[i + 2] != pixels[sample + 2] || pixels[i + 3] != pixels[sample + 3])
                    { painted = true; break; }
                }
                if (!painted) { digest = "blank"; return null; }
                using (var sha = SHA256.Create()) digest = Convert.ToBase64String(sha.ComputeHash(pixels));
                var result = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, pixels, Width * 4);
                result.Freeze();
                return result;
            }
        }

        internal static int Collect(SaiProfile profile)
        {
            if (profile == null) return 0;
            lock (Sync)
            {
                string root = Folder(profile);
                if (!Directory.Exists(root)) return 0;
                var tools = profile.Brushes.GroupBy(t => t.TargetId).ToDictionary(g => g.Key, g => g.First());
                int count = 0;
                string[] dirs;
                try { dirs = Directory.GetDirectories(root); }
                catch (Exception ex) { if (!FileError(ex)) throw; return 0; }
                foreach (string dir in dirs)
                {
                    string name = Path.GetFileName(dir);
                    int split = name.IndexOf('-'), id;
                    SaiTool tool;
                    if (split <= 0 || !Int32.TryParse(name.Substring(0, split), out id) || !tools.TryGetValue(id, out tool)) continue;
                    try
                    {
                        string path = Directory.GetFiles(dir, "试笔-*.png").FirstOrDefault();
                        if (path == null) continue;
                        var info = new FileInfo(path);
                        string stamp = info.Length + " " + info.LastWriteTimeUtc.Ticks;
                        string marker = Path.Combine(dir, "上次采集.txt");
                        var prior = File.Exists(marker) ? File.ReadAllLines(marker) : new string[0];
                        if (prior.Length == 2 && prior[0] == stamp) continue;
                        if (name != RecipeFolderName(profile, tool)) continue;
                        string digest;
                        var image = ReadDrawing(path, tool.Kind, out digest);
                        if (digest == null) continue;
                        if (image != null && (prior.Length != 2 || prior[1] != digest))
                        {
                            UserSwatch.ImportBitmap(profile, tool, image);
                            count++;
                        }
                        // Confirm the exact revision before recording it. A busy or
                        // partially written PNG will be retried when saving finishes.
                        info.Refresh();
                        if (info.Exists && stamp == info.Length + " " + info.LastWriteTimeUtc.Ticks)
                            WriteAtomic(marker, stamp + Environment.NewLine + digest);
                    }
                    catch (Exception ex) { if (!FileError(ex)) throw; }
                }
                return count;
            }
        }
    }
}
