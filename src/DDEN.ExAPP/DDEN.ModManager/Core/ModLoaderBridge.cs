using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DDEN.ModManager.Core;

public sealed class ModLoaderBridge : IDisposable
{
    private const string EmbeddedLoaderName = "DDEN.ModLoader.dll";

    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private string _activeGameRoot = "";
    private string _pipeName = "";
    private TelemetrySnapshot? _latest;

    public event Action<TelemetrySnapshot>? TelemetryUpdated;

    public TelemetrySnapshot? Latest => _latest;

    public static string ComputePipeName(string gameRoot)
    {
        string normalized = (gameRoot ?? "").Trim().TrimEnd('\\', '/').ToLowerInvariant();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        var sb = new StringBuilder(32);
        sb.Append("DDEN.ModManager.Pipe.");
        for (int i = 0; i < 4; i++) sb.Append(hash[i].ToString("x2"));
        return sb.ToString();
    }

    public static bool HasEmbeddedModLoader()
        => Assembly.GetExecutingAssembly().GetManifestResourceInfo(EmbeddedLoaderName) != null;

    public static string GetEmbeddedModLoaderSha256()
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedLoaderName);
        if (stream == null) return "";
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static (bool Installed, bool UpToDate, string InstalledPath, string InstalledVersion) InspectModLoader(string gameRoot)
    {
        if (string.IsNullOrWhiteSpace(gameRoot)) return (false, false, "", "");
        string patcherPath = Path.Combine(GameLocator.GetPatchersDir(gameRoot), "DDEN.ModLoader.dll");
        if (!File.Exists(patcherPath)) return (false, false, patcherPath, "");

        var meta = ModScanner.InspectAssembly(patcherPath);
        string embeddedSha = GetEmbeddedModLoaderSha256();
        string installedSha = ModScanner.ComputeSha256(patcherPath);
        bool upToDate = !string.IsNullOrEmpty(embeddedSha)
            && string.Equals(embeddedSha, installedSha, StringComparison.OrdinalIgnoreCase);

        return (true, upToDate, patcherPath, meta.Version);
    }

    public static (bool Success, string Message) InstallOrUpdateEmbeddedModLoader(string gameRoot, bool preferHardlink = false)
    {
        if (string.IsNullOrWhiteSpace(gameRoot)) return (false, "未选择游戏目录。");
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedLoaderName);
        if (stream == null) return (false, "当前可执行文件内未嵌入 DDEN.ModLoader.dll。");

        string patchersDir = GameLocator.GetPatchersDir(gameRoot);
        Directory.CreateDirectory(patchersDir);
        string targetPath = Path.Combine(patchersDir, "DDEN.ModLoader.dll");

        string? disabledCopy = Path.Combine(GameLocator.GetDisabledRoot(gameRoot), "patchers", "DDEN.ModLoader.dll");
        if (File.Exists(disabledCopy))
        {
            try { File.Delete(disabledCopy); } catch { }
        }

        if (preferHardlink)
        {
            string libPath = Path.Combine(GameLocator.GetLibraryRoot(gameRoot), "DDEN.ModLoader", "BepInEx", "patchers", "DDEN.ModLoader.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(libPath)!);
            using (var fs = File.Create(libPath)) stream.CopyTo(fs);
            HardlinkUtil.DeployFile(libPath, targetPath, preferHardlink: true, out _);
        }
        else
        {
            using var fs = File.Create(targetPath);
            stream.CopyTo(fs);
        }

        return (true, "已将内置 DDEN.ModLoader.dll 部署到 BepInEx/patchers/。");
    }

    public static bool IsGameRunning()
    {
        try { return Process.GetProcessesByName("CasualtiesUnknown").Length > 0; }
        catch { return false; }
    }

    public static (bool Success, string Message) LaunchGame(string gameRoot, bool disableMultiplayer, bool suppressNativeSplash, out string pipeName)
    {
        pipeName = "";
        if (string.IsNullOrWhiteSpace(gameRoot)) return (false, "未配置游戏目录。");
        string exe = Path.Combine(gameRoot, GameLocator.ExeName);
        if (!File.Exists(exe)) return (false, "未在游戏目录找到 " + GameLocator.ExeName);

        pipeName = ComputePipeName(gameRoot);
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            WorkingDirectory = gameRoot,
            Arguments = disableMultiplayer ? "--mp-disable" : "",
            UseShellExecute = false
        };
        psi.Environment["DDEN_MODMANAGER_PIPE"] = pipeName;
        if (suppressNativeSplash) psi.Environment["DDEN_MANAGER_SUPPRESS_SPLASH"] = "1";

        Process.Start(psi);
        return (true, disableMultiplayer ? "已启动纯单人模式（--mp-disable）并连接 ModLoader 遥测。" : "已启动游戏并连接 ModLoader 遥测。");
    }

    public void StartWatching(string gameRoot)
    {
        lock (_gate)
        {
            if (string.Equals(_activeGameRoot, gameRoot, StringComparison.OrdinalIgnoreCase) && _cts != null)
                return;
            StopWatchingLocked();
            if (string.IsNullOrWhiteSpace(gameRoot)) return;

            _activeGameRoot = gameRoot;
            _pipeName = ComputePipeName(gameRoot);
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            _ = Task.Run(() => PipeListenLoopAsync(_pipeName, ct), ct);
            _ = Task.Run(() => FilePollLoopAsync(gameRoot, ct), ct);
        }
    }

    public TelemetrySnapshot? ReadCacheSnapshot(string gameRoot)
    {
        if (string.IsNullOrWhiteSpace(gameRoot)) return null;
        string path = Path.Combine(GameLocator.GetCacheDir(gameRoot), "dden-loader-telemetry.json");
        if (!File.Exists(path)) return null;
        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<TelemetrySnapshot>(json);
            if (parsed != null)
            {
                _latest = parsed;
                return parsed;
            }
        }
        catch { }
        return null;
    }

    private async Task PipeListenLoopAsync(string pipeName, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8);
                while (!ct.IsCancellationRequested && server.IsConnected)
                {
                    string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line == null) break;
                    TryPublishJson(line);
                }
            }
            catch (OperationCanceledException) { break; }
            catch
            {
                try { await Task.Delay(300, ct).ConfigureAwait(false); } catch { break; }
            }
        }
    }

    private async Task FilePollLoopAsync(string gameRoot, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                string path = Path.Combine(GameLocator.GetCacheDir(gameRoot), "dden-loader-telemetry.json");
                if (File.Exists(path))
                {
                    string json = await File.ReadAllTextAsync(path, Encoding.UTF8, ct).ConfigureAwait(false);
                    TryPublishJson(json);
                }
            }
            catch (OperationCanceledException) { break; }
            catch { }

            try { await Task.Delay(1200, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void TryPublishJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            var snap = JsonSerializer.Deserialize<TelemetrySnapshot>(json);
            if (snap == null) return;
            _latest = snap;
            TelemetryUpdated?.Invoke(snap);
        }
        catch { }
    }

    private void StopWatchingLocked()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _activeGameRoot = "";
        _pipeName = "";
    }

    public void Dispose()
    {
        lock (_gate) StopWatchingLocked();
    }
}
