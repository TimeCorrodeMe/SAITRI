using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AtriKeys
{
    internal static class SaiKeyBatchWriter
    {
        private sealed class Part
        {
            internal string Name, Path, Temporary;
            internal byte[] Original, Replacement;
            internal FileStream Guard;
        }

        private static void VerifyClosed(Func<bool> running)
        {
            if (running()) throw new IOException("已暂停写入，等待 SAI2 退出。");
        }

        private static void RollBack(List<Part> written,string backup)
        {
            bool complete = true;
            for (int i=written.Count-1; i>=0; i--)
            {
                var part = written[i];
                try
                {
                    using (var guard = File.Open(part.Path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
                    {
                        if (!File.ReadAllBytes(part.Path).SequenceEqual(part.Replacement)) { complete=false; continue; }
                        File.WriteAllBytes(part.Temporary,part.Original);
                        File.Replace(part.Temporary,part.Path,null);
                    }
                }
                catch (IOException) { complete=false; }
                catch (UnauthorizedAccessException) { complete=false; }
            }
            if (!complete) throw new IOException("有文件被其他程序修改，未能完整恢复。原文件保存在 " + backup);
        }

        // Read and prepare every file first. Holding all original files open
        // prevents a partial swap when a later file is in use. Replacement is
        // atomic per file; a failure restores earlier replacements in reverse.
        internal static SaiProfile Apply(SaiKeyPlan plan,string folder,string backupRoot,Func<bool> running)
        {
            VerifyClosed(running);
            var profile = SaiProfile.Load(folder);
            if (!String.Equals(folder,profile.SettingsPath,StringComparison.OrdinalIgnoreCase))
                throw new IOException("SAI2 配置位置已变化。");
            bool complete = plan.MatchesResult(profile);
            string issue = plan.Problem(profile,complete);
            if (issue != null) throw new InvalidOperationException(issue);
            if (complete) return profile;
            var parts = new List<Part>();
            var written = new List<Part>();
            string backup = Path.Combine(backupRoot,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)
                + "-" + Guid.NewGuid().ToString("N").Substring(0,6));
            try
            {
                foreach (var move in plan.Moves)
                {
                    var name = move.Id<0 ? "_" + (-move.Id) + ".saitgrp" : move.Id + ".saitdat";
                    var part = new Part { Name=name, Path=Path.Combine(profile.ToolsPath,name),
                        Temporary=Path.Combine(profile.ToolsPath,Guid.NewGuid().ToString("N")+".tmp") };
                    parts.Add(part);
                    part.Guard = File.Open(part.Path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
                    part.Original = File.ReadAllBytes(part.Path);
                    part.Replacement = move.WithKey(part.Original);
                }
                Directory.CreateDirectory(backup);
                File.WriteAllLines(Path.Combine(backup,"原位置.txt"),parts.Select(p=>p.Path),new UTF8Encoding(false));
                foreach (var part in parts)
                {
                    File.WriteAllBytes(Path.Combine(backup,part.Name),part.Original);
                    File.WriteAllBytes(part.Temporary,part.Replacement);
                }
                if (profile.HasChanged()) throw new IOException("配置有变化，请刷新并核对后再写入。");
                foreach (var part in parts)
                {
                    VerifyClosed(running);
                    if (!File.ReadAllBytes(part.Path).SequenceEqual(part.Original))
                        throw new IOException("原工具刚被修改，已停止本次同步。");
                    File.Replace(part.Temporary,part.Path,null);
                    written.Add(part);
                }
                var latest = SaiProfile.Load(folder);
                if (!plan.MatchesResult(latest) || plan.Problem(latest,true) != null)
                    throw new IOException("未能核对整组键位，已停止本次同步。");
                return latest;
            }
            catch
            {
                RollBack(written,backup);
                throw;
            }
            finally
            {
                foreach (var part in parts) if (part.Guard != null) part.Guard.Dispose();
                foreach (var part in parts) if (File.Exists(part.Temporary)) File.Delete(part.Temporary);
            }
        }
    }
}
