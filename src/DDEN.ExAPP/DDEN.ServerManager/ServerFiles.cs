using System.Security.Cryptography;
using System.Text.Json;

namespace DdenDualProcess;

internal sealed class ServerFiles
{
    private readonly Session _session;
    private string Root => _session.Root;
    public string Server => _session.Folder("server");
    private string Manifest => Path.Combine(Root, "server-files.json");
    public ServerFiles(string source, string root, string patcher) => _session = new(source, root, 7790, patcher);
    public void Create(Action<string> report)
    {
        CheckAncestors(_session.Game); CheckAncestors(Root);
        _session.Prepare(report, serverOnly: true);
        var files = SourceFiles().Keys.ToDictionary(p => p, p => Hash(Safe(Server, p)), StringComparer.OrdinalIgnoreCase);
        File.WriteAllText(Manifest, JsonSerializer.Serialize(files));
        report(DDEN.ExAPP.ExText.Get("专服文件建立完成。配置与存档独立保存在 server 中。"));
    }
    internal static bool Managed(string path)
    {
        string p = path.Replace('\\', '/');
        return !(p.StartsWith("DDEN-Profile/", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("BepInEx/plugins/DDENServerManager/", StringComparison.OrdinalIgnoreCase)
            || p.Equals("BepInEx/plugins/DDEN/DDEN.SteamBridge.dll", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("BepInEx/config/", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("BepInEx/patchers/", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("BepInEx/cache/", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("BepInEx/dumps/", StringComparison.OrdinalIgnoreCase)
            || p.Equals("doorstop_config.ini", StringComparison.OrdinalIgnoreCase)
            || p.Equals("dden-instance.txt", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith(".log", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith(".ini", StringComparison.OrdinalIgnoreCase));
    }
    internal static void CheckAncestors(string path)
    {
        for (var d = new DirectoryInfo(Path.GetFullPath(path)); d != null; d = d.Parent)
            if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException(DDEN.ExAPP.ExText.Get("不处理链接目录：") + d.FullName);
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException(DDEN.ExAPP.ExText.Get("不处理链接文件：") + path);
    }
    internal static void CheckServerPath(string path)
    {
        string full = Path.GetFullPath(path);
        if (full.Any(c => c >= '\u2e80' && c <= '\ua4cf' || c >= '\uf900' && c <= '\ufaff' || char.IsSurrogate(c)))
            throw new IOException(DDEN.ExAPP.ExText.Get("专服完整路径含中文或不兼容字符，可能导致 BepInEx 无法启动：") + full
                + DDEN.ExAPP.ExText.Get("\n请选择纯英文／数字路径，例如 E:\\DDEN\\Server。不会自动移动已有文件，请保留存档与独立配置。"));
    }
    private static string Safe(string root, string relative)
    {
        string path = Path.GetFullPath(Path.Combine(root, relative));
        if (Path.IsPathRooted(relative) || !path.StartsWith(Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException(DDEN.ExAPP.ExText.Get("文件清单包含越界路径。"));
        CheckAncestors(path); return path;
    }
    private Dictionary<string, string> SourceFiles(string? source = null)
    {
        source ??= _session.Game;
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Visit(string folder)
        {
            CheckAncestors(folder);
            foreach (string file in Directory.EnumerateFiles(folder))
            {
                string relative = Path.GetRelativePath(source, file);
                if (Managed(relative)) { CheckAncestors(file); result.Add(relative, Hash(file)); }
            }
            foreach (string dir in Directory.EnumerateDirectories(folder))
                if (Managed(Path.GetRelativePath(source, dir) + "/")) Visit(dir);
        }
        Visit(source); return result;
    }
    private static string Hash(string path) { using var f = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(f)); }
    public void Sync(Action<string> report)
    {
        CheckAncestors(Root); CheckAncestors(Server); CheckAncestors(_session.Game);
        foreach (string required in new[] { "CasualtiesUnknown.exe", "UnityPlayer.dll", "winhttp.dll", "BepInEx/core/BepInEx.Preloader.dll", "BepInEx/plugins/Together/CasualtiesMP.dll" })
            if (!File.Exists(Safe(_session.Game, required))) throw new IOException(DDEN.ExAPP.ExText.Get("客户端文件不完整，请等待更新完成：") + required);
        if (!File.Exists(Path.Combine(Root, "prepared.txt")) || !File.ReadAllText(Path.Combine(Root, "dden-dualprocess.txt")).Equals(_session.Game, StringComparison.OrdinalIgnoreCase))
            throw new IOException(DDEN.ExAPP.ExText.Get("请选择由本工具建立、且来源路径一致的专服目录。"));
        if (File.Exists(Path.Combine(Root, "sync-pending.txt"))) throw new IOException(DDEN.ExAPP.ExText.Get("上次同步未完成，请保留目录和备份，先处理恢复记录。"));
        CheckAncestors(Manifest);
        using var operation = new FileStream(Safe(Root, "manager.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using var lease = new FileStream(Safe(Server, "DDEN-Profile/instance.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        _session.UpdateIsolation("server");
        // A running isolated server holds this same lease. Never stop the user's process.
        report(DDEN.ExAPP.ExText.Get("正在比较游戏与模组文件…"));
        var current = SourceFiles();
        if (!File.Exists(Manifest))
        {
            // Legacy copies have no authoritative deletion history. Adopt only names still present in the source.
            var baseline = current.Keys.Where(p => File.Exists(Safe(Server, p))).ToDictionary(p => p, p => Hash(Safe(Server, p)), StringComparer.OrdinalIgnoreCase);
            File.WriteAllText(Manifest, JsonSerializer.Serialize(baseline));
            report(DDEN.ExAPP.ExText.Get("已接管旧专服目录，将严格核对受管理的游戏与模组文件。"));
        }
        var old = new Dictionary<string, string>(JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Manifest)) ?? throw new IOException(DDEN.ExAPP.ExText.Get("同步清单无效。")), StringComparer.OrdinalIgnoreCase);
        foreach (var p in old.Keys) { Safe(Server, p); if (!Managed(p)) throw new IOException(DDEN.ExAPP.ExText.Get("清单包含受保护配置。")); }
        var changed = current.Keys.Where(p => !File.Exists(Safe(Server, p)) || Hash(Safe(Server, p)) != current[p]).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
        var serverFiles = SourceFiles(Server);
        var removed = serverFiles.Keys.Where(p => !current.ContainsKey(p)).ToArray();
        if (changed.Length == 0 && removed.Length == 0)
        {
            string nextManifest = Safe(Root, "server-files.next.json");
            File.WriteAllText(nextManifest, JsonSerializer.Serialize(current)); File.Move(nextManifest, Manifest, true);
            report(DDEN.ExAPP.ExText.Get("游戏与模组文件已一致；配置保持独立。")); return;
        }
        string transaction = Safe(Root, "sync-history/" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(transaction);
        report(DDEN.ExAPP.ExText.Format("准备同步：新增或更新 {0}，移出已删除文件 {1}。配置与存档保持原样。",changed.Length,removed.Length));
        foreach (string p in changed)
        {
            string staged = Safe(transaction, "new/" + p); Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
            File.Copy(Safe(_session.Game, p), staged);
            if (Hash(staged) != current[p]) throw new IOException(DDEN.ExAPP.ExText.Get("客户端文件仍在更新，请更新完成后重试：") + p);
        }
        File.Copy(Manifest, Path.Combine(transaction, "previous-manifest.json"));
        string next = Path.Combine(transaction, "next-manifest.json"); File.WriteAllText(next, JsonSerializer.Serialize(current));
        var completed = new List<(string Path, bool HadOld)>();
        File.WriteAllText(Safe(Root, "sync-pending.txt"), transaction);
        try
        {
            foreach (string p in changed.Concat(removed))
            {
                string destination = Safe(Server, p); bool exists = File.Exists(destination);
                if (exists)
                {
                    string backup = Safe(transaction, "old/" + p); Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Move(destination, backup);
                }
                completed.Add((p, exists));
                if (current.ContainsKey(p))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Move(Safe(transaction, "new/" + p), destination);
                }
            }
            var verified = SourceFiles(Server);
            var sourceNow = SourceFiles();
            if (verified.Count != current.Count || sourceNow.Count != current.Count
                || current.Any(p => !verified.TryGetValue(p.Key, out var hash) || hash != p.Value
                    || !sourceNow.TryGetValue(p.Key, out var sourceHash) || sourceHash != p.Value))
                throw new IOException(DDEN.ExAPP.ExText.Get("同步期间文件发生变化，已回滚；请停止客户端更新后重试。"));
            File.Move(next, Manifest, true);
        }
        catch
        {
            foreach (var entry in completed.AsEnumerable().Reverse())
            {
                string destination = Safe(Server, entry.Path);
                if (File.Exists(destination)) File.Delete(destination);
                if (entry.HadOld) File.Move(Safe(transaction, "old/" + entry.Path), destination);
            }
            File.Delete(Safe(Root, "sync-pending.txt"));
            throw;
        }
        File.Delete(Safe(Root, "sync-pending.txt"));
        report(DDEN.ExAPP.ExText.Get("同步完成。被替换或移出的文件保留在 sync-history，服务器配置与存档未覆盖。"));
    }
}
