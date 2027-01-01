using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;

namespace DdenDualProcess;

internal sealed class Session
{
    public string Game { get; }
    public string Root { get; }
    public int Port { get; }
    public Process? Server { get; private set; }
    public Process? Client { get; private set; }
    private readonly string _patcher;
    public Session(string game, string root, int port, string patcher)
    {
        Game = Path.GetFullPath(game).TrimEnd(Path.DirectorySeparatorChar);
        Root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        ServerFiles.CheckServerPath(Path.Combine(Root, "server"));
        if (Within(Game, Root) || Within(Root, Game)) throw new IOException(DDEN.ExAPP.ExText.Get("测试目录必须与原游戏目录分开，不能互相包含。"));
        if (port < 1024 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        Port = port; _patcher = Path.GetFullPath(patcher);
    }
    private static bool Within(string parent, string child) => child.Equals(parent, StringComparison.OrdinalIgnoreCase)
        || child.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    public string Folder(string role) => Path.Combine(Root, role);
    public bool Running => Alive(Server) || Alive(Client);
    public static bool Alive(Process? process) { try { return process != null && !process.HasExited; } catch { return false; } }
    public void Prepare(Action<string> report, bool serverOnly = false)
    {
        if (Running) throw new IOException(DDEN.ExAPP.ExText.Get("请先退出这次测试的两个游戏窗口。"));
        foreach (string required in new[] { "CasualtiesUnknown.exe", "UnityPlayer.dll", "winhttp.dll", "BepInEx/core/BepInEx.Preloader.dll", "BepInEx/plugins/Together/CasualtiesMP.dll" })
            if (!File.Exists(Path.Combine(Game, required))) throw new FileNotFoundException(DDEN.ExAPP.ExText.Get("游戏或 MP 文件不完整：") + required);
        if (!File.Exists(_patcher)) throw new FileNotFoundException(DDEN.ExAPP.ExText.Get("启动器旁缺少 DDEN.DualProcess.Isolation.dll"));
        if (Directory.Exists(Root)) throw new IOException(DDEN.ExAPP.ExText.Get("测试目录已存在。请选一个新的空目录；本工具不会覆盖已有副本或存档。"));
        RejectLink(new DirectoryInfo(Game));
        // Enumerate first, so a reparse point cannot silently escape into another installation.
        var files = Enumerate(new DirectoryInfo(Game)).ToArray();
        var drive = new DriveInfo(Path.GetPathRoot(Root)!);
        if (drive.AvailableFreeSpace < files.Sum(f => f.Length) * (serverOnly ? 1 : 2) + 256L * 1024 * 1024)
            throw new IOException(DDEN.ExAPP.ExText.Get("目标磁盘空间不足，需要两份游戏加额外 256 MB。"));
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "dden-dualprocess.txt"), Game);
        foreach (string role in serverOnly ? new[] { "server" } : new[] { "server", "client" })
        {
            string target = Folder(role); Directory.CreateDirectory(target);
            int count = 0;
            foreach (var file in files)
            {
                string relative = Path.GetRelativePath(Game, file.FullName);
                string destination = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                file.CopyTo(destination, false);
                if (++count % 100 == 0) report(DDEN.ExAPP.ExText.Format("复制 {0}：{1}/{2}",role,count,files.Length));
            }
            string patchers = Path.Combine(target, "BepInEx", "patchers"); Directory.CreateDirectory(patchers);
            File.Copy(_patcher, Path.Combine(patchers, "DDEN.DualProcess.Isolation.dll"), false);
            File.WriteAllText(Path.Combine(target, "dden-instance.txt"), role);
            string profile = Path.Combine(target, "DDEN-Profile"); Directory.CreateDirectory(profile);
            string local = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "..", "LocalLow", "Orsoniks", "CasualtiesUnknown"));
            foreach (string name in new[] { "mp_settings.json", "mp_rule_presets.json" })
            {
                string source = Path.Combine(local, name);
                if (File.Exists(source)) { RejectLink(new FileInfo(source)); File.Copy(source, Path.Combine(profile, name)); }
            }
            // Explicitly enable the copied Doorstop; no changes to the original installation.
            string ini = Path.Combine(target, "doorstop_config.ini");
            if (!File.Exists(ini)) throw new FileNotFoundException(DDEN.ExAPP.ExText.Get("缺少 doorstop_config.ini"));
            string config = File.ReadAllText(ini);
            config = System.Text.RegularExpressions.Regex.Replace(config, @"(?m)^\s*enabled\s*=.*$", "enabled = true");
            config = System.Text.RegularExpressions.Regex.Replace(config, @"(?m)^\s*target_assembly\s*=.*$", @"target_assembly=BepInEx\core\BepInEx.Preloader.dll");
            if (!config.Contains("enabled = true") || !config.Contains(@"target_assembly=BepInEx\core\BepInEx.Preloader.dll"))
                throw new IOException(DDEN.ExAPP.ExText.Get("无法确认副本的 Doorstop 加载设置。"));
            File.WriteAllText(ini, config);
            report(role + DDEN.ExAPP.ExText.Get(" 副本就绪（独立设置与新存档）"));
        }
        File.WriteAllText(Path.Combine(Root, "prepared.txt"), "1");
    }
    private IEnumerable<FileInfo> Enumerate(DirectoryInfo directory)
    {
        RejectLink(directory);
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            string relative = Path.GetRelativePath(Game, entry.FullName).Replace('\\', '/');
            if (relative.Equals("BepInEx/patchers", StringComparison.OrdinalIgnoreCase)
                || relative.Equals("BepInEx/cache", StringComparison.OrdinalIgnoreCase)
                || relative.Equals("DDEN-Profile", StringComparison.OrdinalIgnoreCase)
                || relative.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) continue;
            RejectLink(entry);
            if (entry is DirectoryInfo child) { foreach (var file in Enumerate(child)) yield return file; }
            else if (entry is FileInfo file) yield return file;
        }
    }
    private static void RejectLink(FileSystemInfo entry)
    { if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException(DDEN.ExAPP.ExText.Get("不复制链接或联接目录：") + entry.FullName); }
    public ProcessStartInfo StartInfo(string role)
    {
        if (role != "server" && role != "client") throw new ArgumentException("Invalid role");
        string folder = Folder(role);
        var info = new ProcessStartInfo(Path.Combine(folder, "CasualtiesUnknown.exe")) { WorkingDirectory = folder, UseShellExecute = false };
        info.Environment["DDEN_DUAL_PROCESS"] = "1";
        info.Environment.Remove("DOORSTOP_DISABLE");
        string[] args = { "-screen-fullscreen", "0", "-screen-width", role == "server" ? "640" : "1280", "-screen-height", role == "server" ? "360" : "720",
            "-logFile", Path.Combine(folder, "Player.log"), "--mp-nosteam", "--mp-ip-port", "127.0.0.1:" + Port,
            "--mp-setname", role == "server" ? "LocalDedicated" : "LocalPlayer" };
        foreach (string arg in args) info.ArgumentList.Add(arg);
        info.ArgumentList.Add(role == "server" ? "--mp-startserver" : "--mp-startclient");
        if (role == "server")
        {
            foreach (string arg in new[] { "--mp-setrule", "AutoMinPlrsToStart", "1", "--mp-setrule", "AllowJoinWhileInGame", "1" }) info.ArgumentList.Add(arg);
        }
        return info;
    }
    public void StartServer()
    {
        ValidatePrepared();
        if (Alive(Server)) throw new IOException(DDEN.ExAPP.ExText.Get("专服已启动。"));
        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == Port)) throw new IOException(DDEN.ExAPP.ExText.Get("UDP端口已被占用，请更换端口。"));
        ValidateRole("server");
        Server = Process.Start(StartInfo("server")) ?? throw new IOException(DDEN.ExAPP.ExText.Get("专服未启动。"));
    }
    public void StartClient()
    {
        ValidatePrepared();
        if (!Alive(Server)) throw new IOException(DDEN.ExAPP.ExText.Get("请先启动专服。"));
        if (Alive(Client)) throw new IOException(DDEN.ExAPP.ExText.Get("客户端已启动。"));
        if (!File.Exists(Path.Combine(Folder("server"), "DDEN-Profile", "isolation-ready.txt"))) throw new IOException(DDEN.ExAPP.ExText.Get("专服数据隔离尚未确认，请等待加载。"));
        if (!IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == Port && (IPAddress.IsLoopback(e.Address) || e.Address.Equals(IPAddress.Any))))
            throw new IOException(DDEN.ExAPP.ExText.Get("专服尚未监听本机端口，请等主菜单完成加载再试。"));
        ValidateRole("client");
        Client = Process.Start(StartInfo("client")) ?? throw new IOException(DDEN.ExAPP.ExText.Get("客户端未启动。"));
    }
    private void ValidatePrepared()
    {
        if (!File.Exists(Path.Combine(Root, "prepared.txt"))) throw new IOException(DDEN.ExAPP.ExText.Get("请先准备两份副本。"));
        if (File.ReadAllText(Path.Combine(Root, "dden-dualprocess.txt")) != Game) throw new IOException(DDEN.ExAPP.ExText.Get("副本来源与当前路径不符。"));
    }
    internal void ValidateRole(string role)
    {
        if (role != "server" && role != "client") throw new ArgumentException("Invalid role");
        string folder = Folder(role);
        ServerFiles.CheckAncestors(Path.Combine(folder, "dden-instance.txt"));
        if (File.ReadAllText(Path.Combine(folder, "dden-instance.txt")).Trim() != role) throw new IOException(DDEN.ExAPP.ExText.Get("副本标记不符。"));
        ServerFiles.CheckAncestors(Path.Combine(folder, "DDEN-Profile", "instance.lock"));
        using var lease = new FileStream(Path.Combine(folder, "DDEN-Profile", "instance.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        UpdateIsolation(role);
    }
    // Caller holds the profile lease for the entire replacement, including sync operations.
    internal void UpdateIsolation(string role)
    {
        if (role != "server" && role != "client") throw new ArgumentException("Invalid role");
        string folder = Folder(role);
        BridgeSetup.EnsureStopped(folder);
        string marker = Path.Combine(folder, "dden-instance.txt");
        ServerFiles.CheckAncestors(marker);
        if (File.ReadAllText(marker).Trim() != role) throw new IOException(DDEN.ExAPP.ExText.Get("副本标记不符。"));
        ServerFiles.CheckAncestors(_patcher);
        byte[] expected = File.ReadAllBytes(_patcher);
        string actual = Path.Combine(folder, "BepInEx/patchers/DDEN.DualProcess.Isolation.dll");
        ServerFiles.CheckAncestors(actual);
        string ready = Path.Combine(folder, "DDEN-Profile", "isolation-ready.txt");
        ServerFiles.CheckAncestors(ready);
        if (!File.Exists(actual) || !File.ReadAllBytes(actual).SequenceEqual(expected))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(actual)!);
            string temporary = actual + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, expected);
                if (File.Exists(actual)) File.Replace(temporary, actual, null);
                else File.Move(temporary, actual);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        if (File.Exists(ready)) File.Delete(ready);
    }
}
