using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DDEN.ServerManager.Support
{
    // Stages QoL's original outputs. No game data is re-serialized here.
    internal sealed class SlotTransaction
    {
        internal readonly string Root, Stage, History, FileName;
        private readonly string[] _entries;
        internal static string SlotName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0
                || !name.EndsWith(".sv", StringComparison.OrdinalIgnoreCase) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new IOException(DDEN.ExAPP.ExText.Get("无效存档位名称。"));
            return name;
        }
        internal static void CheckPath(string path)
        {
            string full = Path.GetFullPath(path);
            if (File.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) throw new IOException(DDEN.ExAPP.ExText.Get("存档路径不能为链接。"));
            for (var dir = new DirectoryInfo(full); dir != null; dir = dir.Parent)
                if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException(DDEN.ExAPP.ExText.Get("存档目录不能为链接。"));
        }
        internal static void CheckTree(string folder)
        {
            CheckPath(folder);
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
            { CheckPath(entry); if (Directory.Exists(entry)) CheckTree(entry); }
        }
        internal SlotTransaction(string root, string fileName)
        {
            Root = Path.GetFullPath(root); FileName = SlotName(fileName); CheckPath(Root);
            History = Path.Combine(Root, "dden-slot-history", Guid.NewGuid().ToString("N")); CheckPath(History);
            Stage = Path.Combine(History, "new"); Directory.CreateDirectory(Stage);
            _entries = new[] { Path.GetFileNameWithoutExtension(FileName) + ".mp", FileName, FileName + ".meta" };
        }
        internal static bool HasBundleHeader(string bundle) =>
            File.Exists(Path.Combine(bundle, "mp_rules.json")) || File.Exists(Path.Combine(bundle, "mp.json"));

        internal void Commit()
        {
            foreach (string entry in _entries) CheckPath(Path.Combine(Root, entry));
            string bundle = Path.Combine(Stage, _entries[0]);
            if (!File.Exists(Path.Combine(Stage, FileName)) || !File.Exists(Path.Combine(Stage, FileName + ".meta"))
                || !File.Exists(Path.Combine(bundle, "save.sv")) || !HasBundleHeader(bundle))
                throw new IOException(DDEN.ExAPP.ExText.Get("QoL 未生成完整多人存档，本次槽位未替换。"));
            CheckTree(Stage);
            var meta = JObject.Parse(File.ReadAllText(Path.Combine(Stage, FileName + ".meta")));
            if ((string)meta["SaveKind"] != "MultiplayerHostBundle" || (string)meta["MultiplayerBundleName"] != _entries[0]
                || !File.ReadAllBytes(Path.Combine(Stage, FileName)).SequenceEqual(File.ReadAllBytes(Path.Combine(bundle, "save.sv"))))
                throw new IOException(DDEN.ExAPP.ExText.Get("QoL 存档与多人目录不匹配，本次槽位未替换。"));
            Directory.CreateDirectory(Path.Combine(History, "old"));
            File.WriteAllText(Path.Combine(History, "pending.txt"), FileName);
            var applied = new List<(string Name, bool HadOld, bool Installed)>();
            try
            {
                foreach (string entry in _entries)
                {
                    string target = Path.Combine(Root, entry), previous = Path.Combine(History, "old", entry);
                    bool hadOld = Exists(target);
                    if (hadOld) Move(target, previous);
                    applied.Add((entry, hadOld, false));
                    Move(Path.Combine(Stage, entry), target);
                    applied[applied.Count - 1] = (entry, hadOld, true);
                }
                File.WriteAllText(Path.Combine(History, "complete.txt"), FileName);
            }
            catch
            {
                foreach (var entry in applied.AsEnumerable().Reverse())
                {
                    if (entry.Installed) Move(Path.Combine(Root, entry.Name), Path.Combine(Stage, entry.Name));
                    if (entry.HadOld) Move(Path.Combine(History, "old", entry.Name), Path.Combine(Root, entry.Name));
                }
                File.Delete(Path.Combine(History, "pending.txt"));
                throw;
            }
            File.Delete(Path.Combine(History, "pending.txt"));
        }
        private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);
        private static void Move(string source, string target)
        {
            CheckPath(source); CheckPath(target);
            if (Directory.Exists(source)) Directory.Move(source, target); else File.Move(source, target);
        }
        internal static void GuardRecovery(string root)
        {
            CheckPath(root);
            string history = Path.Combine(root, "dden-slot-history"); CheckPath(history);
            if (!Directory.Exists(history)) return;
            foreach (string folder in Directory.EnumerateDirectories(history))
            {
                CheckPath(folder);
                if (File.Exists(Path.Combine(folder, "pending.txt"))) throw new IOException(DDEN.ExAPP.ExText.Get("上次存档提交未完成，请先检查 dden-slot-history 中的恢复记录。"));
            }
        }
    }
}
