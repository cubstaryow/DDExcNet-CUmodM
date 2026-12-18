#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
namespace DDEN.ExAPP
{
    internal static class ExText
    {
        internal static Func<bool> English = () => !CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        private static readonly Dictionary<string,string> Words = new Dictionary<string,string>();
        static ExText()
        {
            foreach (string line in Text.Split('\n')) { int split=line.IndexOf('|'); if(split>0) Words[line.Substring(0,split).Trim().Replace("\\n","\n")]=line.Substring(split+1).Trim().Replace("\\n","\n"); }
        }
        internal static string Get(string value)
        {
            if(value==null) return value;
            value=Original(value);
            if(!English()) return value;
            if(Words.TryGetValue(value,out string exact)) return exact;
            if(Words.TryGetValue(value.Trim(),out string translated)) return (value.StartsWith(" ")?" ":"")+translated+(value.EndsWith(" ")?" ":"");
            return value;
        }
        internal static string Original(string value)
        { foreach(var pair in Words) if(pair.Value==value) return pair.Key; return value; }
        internal static string Format(string template, params object[] args) => string.Format(CultureInfo.CurrentCulture,Get(template),args);
        private const string Text = @"
无效存档位名称。|Invalid save-slot name.
无效角色存档路径。|Invalid character save path.
存档路径不能为链接。|Save path must not be a link.
存档目录不能为链接。|Save directory must not be a link.
QoL 未生成完整多人存档，本次槽位未替换。|QoL did not produce a complete multiplayer save; slot unchanged.
QoL 存档与多人目录不匹配，本次槽位未替换。|QoL save and multiplayer bundle do not match; slot unchanged.
上次存档提交未完成，请先检查 dden-slot-history 中的恢复记录。|Previous save commit was interrupted; inspect recovery records in dden-slot-history first.
已跳过 QoL 读档后传送到主机：专服无可游玩主机角色，保留 MP 玩家出生位置。|Skipped QoL host regroup: dedicated servers have no playable host; MP spawn positions retained.
专服存档正在保存，请稍后重试。|A server save is in progress; retry shortly.
专服 QoL 槽位保存完成，旧槽位已保留在 dden-slot-history。|Dedicated QoL slot saved; previous slot retained in dden-slot-history.
保存已完成，QoL 槽位列表刷新失败：|Save completed, but QoL slot-list refresh failed:
客机背包快照不能作为专服世界存档加载。|Client inventory snapshots cannot be loaded as dedicated world saves.
多人存档缺少同名 .mp 目录或必要文件，请完整导入该槽位。|Multiplayer slot is missing its .mp bundle or required files; import the complete slot.
无法识别此存档类型，未修改专服存档。|Unknown save type; dedicated saves were not modified.
请先由游玩端连接 Steam 转接，或在专服修复配置中指定 OwnerSteamId，再导入单机档。|Connect the Steam relay or specify OwnerSteamId in server compatibility settings before importing a single-player save.
请等待专服世界加载完成后再保存。|Wait for the server world to finish loading before saving.
练习／调试世界保持原保存限制，不写入普通槽位。|Practice/debug worlds retain original save restrictions and cannot write normal slots.
当前没有可采集的玩家角色；未用旧检查点冒充本次存档。|No player characters can be captured; old checkpoints were not used as a new save.
无效角色存档身份。|Invalid character save identity.
玩家检查点未完成，槽位保持原样：|Player checkpoint did not complete; slot unchanged:
多人规则未完成写入，槽位保持原样。|Multiplayer rules were not written successfully; slot unchanged.
专服检查点槽位已采集：|Dedicated slot captured:
个角色；等待槽位提交。|characters; awaiting slot commit.
已阻止专服占位角色清理作用于远端玩家；清除遗留相机关联。|Prevented dedicated dummy cleanup from affecting a remote player; stale camera association cleared.
等待专服启动并导出房间信息。|Waiting for the dedicated server to publish lobby metadata.
专服状态文件过大。|Server status file is too large.
专服状态过期或端口不匹配。|Server status expired or port mismatch.
请先建立专服文件，或选择对应的旧专服目录。|Create server files first, or select the matching existing server workspace.
工具目录缺少|Missing file in the tool folder:
无法检查游戏进程路径。|Cannot inspect the game process path.
请先退出需要配置的游戏进程：|Close the game process before configuring:
请先选择专服工作目录。|Select a server workspace first.
目录不是已标记的专服副本，拒绝结束进程。|Folder is not a marked server copy; process termination refused.
专服尚未结束，请稍后核对进程状态。|Server has not exited yet; check its process status shortly.
测试目录必须与原游戏目录分开，不能互相包含。|The workspace and source game folder must be separate and must not contain each other.
请先退出这次测试的两个游戏窗口。|Close both game instances first.
游戏或 MP 文件不完整：|Game or MP files are incomplete:
启动器旁缺少 DDEN.DualProcess.Isolation.dll|DDEN.DualProcess.Isolation.dll is missing beside the launcher.
测试目录已存在。请选一个新的空目录；本工具不会覆盖已有副本或存档。|Workspace already exists. Choose a new folder; existing copies and saves will not be overwritten.
目标磁盘空间不足，需要两份游戏加额外 256 MB。|Insufficient disk space: two game copies plus 256 MB are required.
复制 {0}：{1}/{2}|Copying {0}: {1}/{2}
缺少 doorstop_config.ini|Missing doorstop_config.ini
无法确认副本的 Doorstop 加载设置。|Cannot verify the copy's Doorstop loader settings.
副本就绪（独立设置与新存档）|copy ready (separate settings and new saves)
不复制链接或联接目录：|Refusing to copy linked files or junctions:
专服已启动。|Server is already running.
UDP端口已被占用，请更换端口。|UDP port is in use; choose another port.
专服未启动。|Server could not be started.
请先启动专服。|Start the server first.
客户端已启动。|Client is already running.
专服数据隔离尚未确认，请等待加载。|Server data isolation is not confirmed yet; wait for loading.
专服尚未监听本机端口，请等主菜单完成加载再试。|Server is not listening locally yet; wait for its main menu to finish loading.
客户端未启动。|Client could not be started.
请先准备两份副本。|Prepare the game copies first.
副本来源与当前路径不符。|Copy source does not match the selected path.
副本标记不符。|Instance marker mismatch.
专服文件建立完成。配置与存档独立保存在 server 中。|Server files created. Settings and saves are stored separately in server.
不处理链接目录：|Refusing linked directory:
不处理链接文件：|Refusing linked file:
专服完整路径含中文或不兼容字符，可能导致 BepInEx 无法启动：|Server path contains Chinese or unsupported characters which may prevent BepInEx from starting:
\n请选择纯英文／数字路径，例如 E:\DDEN\Server。不会自动移动已有文件，请保留存档与独立配置。|\nChoose an English/alphanumeric path, such as E:\DDEN\Server. Existing files will not be moved automatically; preserve saves and settings.
文件清单包含越界路径。|File manifest contains a path outside the workspace.
客户端文件不完整，请等待更新完成：|Client files are incomplete; wait for the update to finish:
请选择由本工具建立、且来源路径一致的专服目录。|Select a server workspace created by this tool from the same source path.
上次同步未完成，请保留目录和备份，先处理恢复记录。|Previous sync was interrupted. Preserve the folder and backups and resolve the recovery record first.
正在比较游戏与模组文件…|Comparing game and mod files…
已接管旧专服目录，将严格核对受管理的游戏与模组文件。|Adopted the existing workspace; managed game and mod files will be checked strictly.
同步清单无效。|Invalid synchronization manifest.
清单包含受保护配置。|Manifest includes protected configuration files.
游戏与模组文件已一致；配置保持独立。|Game and mod files already match; settings remain separate.
准备同步：新增或更新 {0}，移出已删除文件 {1}。配置与存档保持原样。|Sync plan: add/update {0}, archive {1} extra files. Settings and saves remain unchanged.
客户端文件仍在更新，请更新完成后重试：|Client files are still changing; retry after the update finishes:
同步期间文件发生变化，已回滚；请停止客户端更新后重试。|Files changed during sync; changes rolled back. Stop client updates and retry.
同步完成。被替换或移出的文件保留在 sync-history，服务器配置与存档未覆盖。|Sync complete. Replaced and removed files are retained in sync-history; server settings and saves were preserved.
朋友 → 本机游玩端的 Steam 房间 → 此专服\n配对设置由服务器管理器维护；规则与存档保留在专服。|Friends → Your Steam relay → Dedicated server\nPairing is managed by Server Manager. Rules and saves stay on the server.
朋友继续使用原有 MP，通过 Steam 邀请加入。\n本机和朋友均按 SteamID 保存角色，优先显示 MP 自定义名称，其次 Steam 名称；旧 NAME_ 存档不自动迁移。\n开始、过层和规则配置仍在专服窗口操作。|Friends join with standard MP via Steam invites.\nCharacters use SteamID save keys. MP-selected names take priority over Steam names. Legacy NAME_ saves are not migrated.\nStart, advance layers and configure rules in the server window.
专服自动开启；转发端建议使用功能页按钮。启动后修改配置需重启游戏。|Auto-start for servers; use the page buttons on the relay client. Restart to apply startup settings.
Server 为专服端；Gateway 为本机游玩及 Steam 转发端。|Server: dedicated process. Gateway: local gameplay and Steam relay.
由服务器管理器为两端设置相同的本机配对目录，不发给朋友。|Server Manager sets the same local pairing folder for both processes. Do not share it with friends.
本机专服 UDP 端口。|Local dedicated server UDP port.
FriendsOnly=仅限好友；InviteOnly=仅限邀请；Public=公开。运行中切换对后续加入生效，已连接玩家保留。|FriendsOnly / InviteOnly / Public. Changes affect new joins; connected players remain.
Together 版本不可用。|Unsupported Together build.
未知角色，请使用 Server 或 Gateway。|Unknown role. Use Server or Gateway.
请先退出当前联机，在主菜单连接本机专服。|Leave the current session and connect to the local server from the main menu.
Steam 未就绪；转发端不能使用 --mp-nosteam 启动。|Steam is not ready. Do not launch the gateway with --mp-nosteam.
专服桥接运行中 · 模拟在此进程|Server bridge active · Simulation runs here
转接已关闭|Relay stopped
Steam 房间可见性设置失败，请稍后重试。|Could not change lobby visibility. Try again later.
Steam 房间已开启 · 转发连接|Steam lobby open · Relayed connections
· 收/发|· Received/sent
正在连接本机专服 / 建立 Steam 房间|Connecting locally / Creating Steam lobby
本机客户端已断开或连接超时，Steam 转发已关闭。|Local client disconnected or timed out; Steam relay stopped.
Steam 房间创建超时。|Steam lobby creation timed out.
Steam 游戏端口已占用，请退出其他 Steam 联机。|Steam game port is busy. Leave other Steam sessions first.
Steam 创建房间失败：|Steam lobby creation failed:
Steam 房主身份改变，转发已停止。|Steam lobby owner changed; relay stopped.
Steam 房间信息写入失败。|Failed to publish Steam lobby metadata.
        SERVER FILES    ·    1.0.3-beta    ·    本机独立专服|SERVER FILES    ·    1.0.3-beta    ·    Local dedicated server
强制结束不会保存当前进度，所有玩家会断开。\n目标：|Unsaved progress will be lost and all players disconnected.\nTarget:
\n确定强制结束？|\nForce terminate this server?
Steam 转接|Steam relay
未开启|Off
需要处理|Needs attention
Steam 房间已开启|Steam lobby open
专服桥接已开启|Server bridge active
连接中|Connecting
尚未开启|Not started
此进程：专用服务器|This process: dedicated server
此进程：游玩与 Steam 转发|This process: gameplay and Steam relay
\n本机连接：127.0.0.1:|\nLocal endpoint: 127.0.0.1:
连接状态 · |Connection status ·
Steam 转接 · |Steam relay ·
连接与邀请|Connection and invitations
分工与使用|How it works
房间权限：|Lobby access:
 · 切换影响后续加入，已连接玩家保留| · Changes affect new joins only
仅限邀请|Invite only
仅限好友|Friends only
公开|Public
专服桥接由文件管理器配置后自动开启。模拟、开始游戏和过层均在此进程进行。|Configured by Server Manager. Simulation, starting and advancing layers run here.
先启动专服，再连接本机专服并开启转发。房间就绪后，可通过 Steam 邀请朋友。|Start the server, connect locally and enable the relay. Invite friends once the lobby is ready.
停止桥接前，请先退出专服联机。|End the dedicated server session before stopping the bridge.
关闭转发会让你退出专服，并断开转接的朋友；专服进程继续运行。|Stopping disconnects you and relayed friends. The server process keeps running.
开启专服桥接|Enable server bridge
转发已开启|Relay active
正在连接…|Connecting…
连接专服并开启转发|Connect and start relay
邀请 Steam 好友|Invite Steam friends
关闭转接|Stop relay
IP 直连|Direct IP
Steam 转接专服|Steam relay server
服务器类型 · 仅本机显示|Server type · local display only
请先退出专服联机，再关闭专服桥接。|End the server session before stopping the bridge.
DDEN · 专服文件管理|DDEN · Server Manager
DDEN   /   专服文件管理|DDEN   /   Server Manager
等待操作|Ready
01   文件位置|01   File locations
从游玩客户端读取游戏与模组，服务器使用独立目录。|Copy game and mods from the client into a separate server folder.
客户端目录|Client folder
专服工作目录|Server workspace
02   专服文件与启动|02   Server files and process
严格对齐游戏／模组文件，多余与旧版文件移入历史；保留配置和存档。|Match game/mod files. Archive extras and old files; preserve settings and saves.
建立专服文件|Create server files
同步客户端更新|Sync client files
打开服务器目录|Open server folder
启动服务器|Start server
强制结束专服|Kill server
未找到该目录的专服进程。|No server process found in this folder.
已强制结束专服进程：|Server processes terminated:
未找到运行中的专服|No running server found
专服已强制结束|Server terminated
服务器进程已启动 · 正在加载|Server started · Loading
请先选择客户端与专服工作目录。|Select the client folder and server workspace first.
请先建立专服文件。|Create the server files first.
Steam 转接   ·   实验功能|Steam relay · Experimental
关闭两端游戏后配置。你的游戏管理器内提供连接本机专服并开启转发按钮。|Close both games before setup. Connect and start the relay from the in-game manager.
配置专服与本机转发端|Configure server and relay
操作记录|Activity log
更新前请退出专服，等待客户端更新完成。原客户端仅被读取。|Close the server and finish client updates first. Source client files are read-only.
选择|Browse
正在处理文件，请等待完成后关闭。|Wait for the file operation to finish before closing.
正在同步客户端更新…|Synchronizing client files…
正在建立专服文件…|Creating server files…
完成 · 服务器配置与存档保持独立|Done · Server settings and saves remain separate
操作未完成 · 请查看记录|Operation incomplete · See log
配对配置完成。点击启动服务器；正常启动你的客户端，在 DDEN 管理器中开启 Steam 转接。|Pairing configured. Start the server, launch your client normally, then enable Steam relay in DDEN Manager.
专服进程已启动，等待加载完成后，在游戏内连接本机专服并开启 Steam 转发。|Server started. Wait for loading, then connect locally and enable Steam relay in game.
服务器进程已启动，请等待加载；退出请使用专服窗口。|The server is already running. Wait for loading or exit through its window.
选择包含 CasualtiesUnknown.exe 的客户端目录|Select the client folder containing CasualtiesUnknown.exe
选择已有专服工作目录；首次建立请选择父目录，将自动新建 DDEN-Server。|Select an existing workspace, or a parent folder to create DDEN-Server.
专服桥接已启用，等待专服运行|Bridge enabled; waiting for the dedicated server
正在连接本机专服，连接成功后创建 Steam 房间|Connecting locally; a Steam lobby will be created once connected
";
    }
}
