using System.Diagnostics;
using System.Text;

namespace DdenDualProcess;

internal static class BridgeSetup
{
    internal const string Guid = "com.dden.steambridge";
    internal static void Install(string game, string root, string binaries, bool includeGateway)
    {
        game = Path.GetFullPath(game); root = Path.GetFullPath(root);
        ServerFiles.CheckAncestors(game); ServerFiles.CheckAncestors(root);
        string server = Path.Combine(root, "server");
        ServerFiles.CheckServerPath(server);
        if (!File.Exists(Path.Combine(root, "prepared.txt")) || !File.ReadAllText(Path.Combine(root, "dden-dualprocess.txt")).Equals(game, StringComparison.OrdinalIgnoreCase))
            throw new IOException(DDEN.ExAPP.ExText.Get("请先建立专服文件，或选择对应的旧专服目录。"));
        foreach (string dll in new[] { "DDEN.SteamBridge.dll", "DDEN.Shared.dll", "DDEN.ServerManager.Support.dll" })
            if (!File.Exists(Path.Combine(binaries, dll))) throw new IOException(DDEN.ExAPP.ExText.Get("工具目录缺少 ") + dll);
        EnsureStopped(server); if (includeGateway) EnsureStopped(game);
        ServerFiles.CheckAncestors(Path.Combine(server, "DDEN-Profile"));
        using var lease = new FileStream(Path.Combine(server, "DDEN-Profile/instance.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        string shared = Path.Combine(root, "steam-bridge"); ServerFiles.CheckAncestors(shared);
        Directory.CreateDirectory(shared);
        Setup(server, "Server", shared, binaries);
        string support = Path.Combine(server, "BepInEx/plugins/DDENServerManager/DDEN.ServerManager.Support.dll");
        ServerFiles.CheckAncestors(support); Directory.CreateDirectory(Path.GetDirectoryName(support)!);
        File.Copy(Path.Combine(binaries, "DDEN.ServerManager.Support.dll"), support, true);
        if (includeGateway) Setup(game, "Gateway", shared, binaries);
        string script = Path.Combine(root, "StartDedicatedServer.cmd"); ServerFiles.CheckAncestors(script);
        File.WriteAllText(script, "@echo off\r\npushd \"%~dp0server\"\r\nset DDEN_DUAL_PROCESS=1\r\nstart \"\" \"CasualtiesUnknown.exe\" --mp-nosteam --mp-startserver --mp-ip-port 127.0.0.1:7790 --mp-setrule AutoMinPlrsToStart 1 --mp-setrule AllowJoinWhileInGame 1 -screen-fullscreen 0 -screen-width 640 -screen-height 360 -logFile \"Player.log\"\r\npopd\r\n", Encoding.ASCII);
    }
    internal static void RefreshSupport(string server, string binaries)
    {
        server = Path.GetFullPath(server);
        binaries = Path.GetFullPath(binaries);
        string source = Path.Combine(binaries, "DDEN.ServerManager.Support.dll");
        string dest = Path.Combine(server, "BepInEx", "plugins", "DDENServerManager", "DDEN.ServerManager.Support.dll");
        if (!File.Exists(source) || !File.Exists(dest)) return;
        ServerFiles.CheckAncestors(source);
        ServerFiles.CheckAncestors(dest);
        byte[] expected = File.ReadAllBytes(source);
        if (File.ReadAllBytes(dest).SequenceEqual(expected)) return;
        EnsureStopped(server);
        string temporary = dest + "." + System.Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, expected);
            File.Replace(temporary, dest, null);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
    private static void Setup(string game, string role, string shared, string binaries)
    {
        string plugins = Path.Combine(game, "BepInEx/plugins/DDEN"); ServerFiles.CheckAncestors(plugins); Directory.CreateDirectory(plugins);
        foreach (string dll in new[] { "DDEN.SteamBridge.dll", "DDEN.Shared.dll" })
        {
            string destination = Path.Combine(plugins, dll); ServerFiles.CheckAncestors(destination);
            // Existing Shared belongs to the installed DDEN set; don't downgrade or replace it.
            if (dll == "DDEN.Shared.dll" && File.Exists(destination)) continue;
            File.Copy(Path.Combine(binaries, dll), destination, true);
        }
        string config = Path.Combine(game, "BepInEx/config", Guid + ".cfg"); ServerFiles.CheckAncestors(config);
        Directory.CreateDirectory(Path.GetDirectoryName(config)!);
        string text = File.Exists(config) ? File.ReadAllText(config) : "[Bridge]\n";
        // Only our four owned keys change; unrelated mod configurations stay untouched.
        var output = text.Replace("\r\n", "\n").Split('\n').ToList();
        int section = output.FindIndex(line => line.Trim() == "[Bridge]");
        if (section < 0) { section = output.Count; output.Add("[Bridge]"); }
        int end = output.FindIndex(section + 1, line => line.TrimStart().StartsWith("[")); if (end < 0) end = output.Count;
        foreach (var pair in new Dictionary<string,string> { ["Enabled"] = role == "Server" ? "true" : "false", ["Role"] = role, ["Directory"] = shared.Replace('\\', '/'), ["Port"] = "7790" })
        {
            int existing = output.FindIndex(section + 1, end - section - 1, line => line.Split('=')[0].Trim() == pair.Key);
            if (existing >= 0) output[existing] = pair.Key + " = " + pair.Value;
            else { output.Insert(end, pair.Key + " = " + pair.Value); end++; }
        }
        File.WriteAllText(config, string.Join(Environment.NewLine, output));
    }
    internal static void EnsureStopped(string folder)
    {
        string exe = Path.Combine(folder, "CasualtiesUnknown.exe");
        foreach (var process in Process.GetProcessesByName("CasualtiesUnknown"))
        {
            using (process)
            {
                string path;
                try { if (process.HasExited) continue; path = process.MainModule?.FileName ?? throw new IOException(DDEN.ExAPP.ExText.Get("无法检查游戏进程路径。")); }
                catch (InvalidOperationException) { continue; }
                if (path.Equals(exe, StringComparison.OrdinalIgnoreCase)) throw new IOException(DDEN.ExAPP.ExText.Get("请先退出需要配置的游戏进程：") + folder);
            }
        }
    }
    internal static int KillServer(string root)
    {
        if (string.IsNullOrWhiteSpace(root)) throw new IOException(DDEN.ExAPP.ExText.Get("请先选择专服工作目录。"));
        string server = Path.GetFullPath(Path.Combine(root, "server"));
        ServerFiles.CheckAncestors(server);
        string marker = Path.Combine(server, "dden-instance.txt");
        if (!File.Exists(marker) || File.ReadAllText(marker).Trim() != "server")
            throw new IOException(DDEN.ExAPP.ExText.Get("目录不是已标记的专服副本，拒绝结束进程。"));
        string exe = Path.Combine(server, "CasualtiesUnknown.exe"); int count = 0;
        foreach (var process in Process.GetProcessesByName("CasualtiesUnknown"))
        {
            using (process)
            {
                try
                {
                    if (process.HasExited) continue;
                    if (!string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) continue;
                    process.Kill();
                    if (!process.WaitForExit(5000)) throw new IOException(DDEN.ExAPP.ExText.Get("专服尚未结束，请稍后核对进程状态。"));
                    count++;
                }
                catch (InvalidOperationException) { }
            }
        }
        return count;
    }
}
