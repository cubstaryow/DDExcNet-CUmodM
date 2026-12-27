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

    private static readonly Lazy<string> CachedEmbeddedSha256 = new(() =>
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedLoaderName);
        if (stream == null) return "";
        return Convert.ToHexString(SHA256.HashData(stream));
    });

    private static readonly object InspectCacheGate = new();
    private static string _cachedInspectPath = "";
    private static DateTime _cachedInspectWriteUtc;
    private static long _cachedInspectLength = -1;
    private static string _cachedEmbeddedShaSnapshot = "";
    private static (bool Installed, bool UpToDate, string InstalledPath, string InstalledVersion) _cachedInspectResult;

    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private string _activeGameRoot = "";
    private string _pipeName = "";
    private TelemetrySnapshot? _latest;
    private string _lastRawJson = "";
    private DateTime _lastPipeUtc = DateTime.MinValue;
    private DateTime _lastFileWriteUtc = DateTime.MinValue;
    private long _lastFileLength = -1;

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

    public static string GetEmbeddedModLoaderSha256() => CachedEmbeddedSha256.Value;

    public static (bool Installed, bool UpToDate, string InstalledPath, string InstalledVersion) InspectModLoader(string gameRoot)
    {
        if (string.IsNullOrWhiteSpace(gameRoot)) return (false, false, "", "");
        string patcherPath = Path.Combine(GameLocator.GetPatchersDir(gameRoot), "DDEN.ModLoader.dll");
        var fi = new FileInfo(patcherPath);
        if (!fi.Exists) return (false, false, patcherPath, "");

        string embeddedSha = GetEmbeddedModLoaderSha256();
        lock (InspectCacheGate)
        {
            if (string.Equals(_cachedInspectPath, patcherPath, StringComparison.OrdinalIgnoreCase)
                && _cachedInspectWriteUtc == fi.LastWriteTimeUtc
                && _cachedInspectLength == fi.Length
                && string.Equals(_cachedEmbeddedShaSnapshot, embeddedSha, StringComparison.Ordinal))
            {
                return _cachedInspectResult;
            }
        }

        var meta = ModScanner.InspectAssembly(patcherPath);
        string installedSha = ModScanner.ComputeSha256(patcherPath);
        bool upToDate = !string.IsNullOrEmpty(embeddedSha)
            && string.Equals(embeddedSha, installedSha, StringComparison.OrdinalIgnoreCase);

        var result = (true, upToDate, patcherPath, meta.Version);
        lock (InspectCacheGate)
        {
            _cachedInspectPath = patcherPath;
            _cachedInspectWriteUtc = fi.LastWriteTimeUtc;
            _cachedInspectLength = fi.Length;
            _cachedEmbeddedShaSnapshot = embeddedSha;
            _cachedInspectResult = result;
        }
        return result;
    }

    public static (bool Success, string Message) InstallOrUpdateEmbeddedModLoader(string gameRoot, bool preferHardlink = false)
        => InstallOrUpdateEmbeddedModLoader(gameRoot, preferHardlink, () => CheckGameRunning() != false);

    internal static (bool Success, string Message) InstallOrUpdateEmbeddedModLoader(string gameRoot, bool preferHardlink, Func<bool> gameRunning)
    {
        const string running = "未确认游戏已退出，请退出游戏后再同步 ModLoader。";
        if (!GameLocator.IsValidGameRoot(gameRoot)) return (false, "未选择有效游戏目录。");
        if (gameRunning()) return (false, running);
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedLoaderName);
        if (stream == null) return (false, "当前可执行文件内未嵌入 DDEN.ModLoader.dll。");

        string patchersDir = GameLocator.GetPatchersDir(gameRoot);
        string target = Path.Combine(patchersDir, EmbeddedLoaderName);
        string mirror = HardlinkLibraryService.GetMirrorFilePath(gameRoot, ModKind.Patcher, EmbeddedLoaderName);
        string suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
        string staged = target + suffix;
        string stagedMirror = mirror + suffix;
        bool installed = false;
        try
        {
            // Never truncate an existing hardlink. Stage both names on their own volumes.
            Directory.CreateDirectory(patchersDir);
            using (var fs = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                stream.CopyTo(fs);
            if (ModScanner.ComputeSha256(staged) != GetEmbeddedModLoaderSha256())
                return (false, "内置 ModLoader 写入校验失败。");

            if (preferHardlink)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(mirror)!);
                if (!HardlinkUtil.TryCreateHardlink(staged, stagedMirror)) File.Copy(staged, stagedMirror);
            }
            if (gameRunning()) return (false, running);
            File.Move(staged, target, overwrite: true);
            installed = true;
            lock (InspectCacheGate) { _cachedInspectPath = ""; }
            if (preferHardlink) File.Move(stagedMirror, mirror, overwrite: true);
            string disabled = Path.Combine(GameLocator.GetDisabledRoot(gameRoot), "patchers", EmbeddedLoaderName);
            if (File.Exists(disabled)) File.Delete(disabled);
            return (true, "已将内置 DDEN.ModLoader.dll 部署到 BepInEx/patchers/。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return installed
                ? (true, "ModLoader 已安装，但未完成镜像同步或停用副本清理。" + ex.Message)
                : (false, "同步 ModLoader 失败，原文件已保留。" + ex.Message);
        }
        finally
        {
            if (!installed) RemoveStaged(staged);
            if (preferHardlink) RemoveStaged(stagedMirror);
        }

        static void RemoveStaged(string path)
        {
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public static bool IsGameRunning() => CheckGameRunning() == true;

    private static bool? CheckGameRunning()
    {
        try
        {
            var procs = Process.GetProcessesByName("CasualtiesUnknown");
            bool running = procs.Length > 0;
            foreach (var p in procs) p.Dispose();
            return running;
        }
        catch { return null; }
    }

    public static (bool Success, string Message) LaunchGame(string gameRoot, bool disableMultiplayer, bool suppressNativeSplash, out string pipeName)
        => LaunchGame(gameRoot, disableMultiplayer, suppressNativeSplash, EventMonitorMode.All, true, out pipeName);

    public static (bool Success, string Message) LaunchGame(
        string gameRoot,
        bool disableMultiplayer,
        bool suppressNativeSplash,
        EventMonitorMode eventMonitorMode,
        bool monitorOverlaps,
        out string pipeName)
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
        psi.Environment["DDEN_MONITOR_EVENTS"] = eventMonitorMode switch
        {
            EventMonitorMode.Off => "off",
            EventMonitorMode.ErrorsOnly => "error",
            _ => "all"
        };
        psi.Environment["DDEN_MONITOR_OVERLAPS"] = monitorOverlaps ? "1" : "0";

        Process.Start(psi);
        return (true, disableMultiplayer ? "已启动纯单人模式（--mp-disable）并连接 ModLoader 遥测。" : "已启动游戏并连接 ModLoader 遥测。");
    }

    public void StopWatching()
    {
        lock (_gate) StopWatchingLocked();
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
            _lastRawJson = "";
            _lastFileWriteUtc = DateTime.MinValue;
            _lastFileLength = -1;
            _lastPipeUtc = DateTime.MinValue;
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
                lock (_gate)
                {
                    _latest = parsed;
                    _lastRawJson = json;
                }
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
                    lock (_gate) { _lastPipeUtc = DateTime.UtcNow; }
                    TryPublishJson(line);
                }
            }
            catch (OperationCanceledException) { break; }
            catch
            {
                try { await Task.Delay(350, ct).ConfigureAwait(false); } catch { break; }
            }
        }
    }

    private async Task FilePollLoopAsync(string gameRoot, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                bool skipDueToPipe;
                lock (_gate)
                {
                    skipDueToPipe = (DateTime.UtcNow - _lastPipeUtc).TotalSeconds < 4.0;
                }

                if (!skipDueToPipe)
                {
                    string path = Path.Combine(GameLocator.GetCacheDir(gameRoot), "dden-loader-telemetry.json");
                    var fi = new FileInfo(path);
                    if (fi.Exists && (fi.LastWriteTimeUtc != _lastFileWriteUtc || fi.Length != _lastFileLength))
                    {
                        string json = await File.ReadAllTextAsync(path, Encoding.UTF8, ct).ConfigureAwait(false);
                        _lastFileWriteUtc = fi.LastWriteTimeUtc;
                        _lastFileLength = fi.Length;
                        TryPublishJson(json);
                    }
                }
            }
            catch (OperationCanceledException) { break; }
            catch { }

            try { await Task.Delay(1500, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void TryPublishJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        lock (_gate)
        {
            if (string.Equals(json, _lastRawJson, StringComparison.Ordinal)) return;
        }
        try
        {
            var snap = JsonSerializer.Deserialize<TelemetrySnapshot>(json);
            if (snap == null) return;
            lock (_gate)
            {
                _lastRawJson = json;
                _latest = snap;
            }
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
