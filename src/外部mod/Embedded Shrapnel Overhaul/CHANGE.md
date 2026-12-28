# Embedded Shrapnel Overhaul 变更记录（重写版）

### 2026-12-27 · v1.0.2：修复拔出的碎片立刻消失、松手后拔片音效不停

**实机现象（梦角反馈）**：最新 1.0.1 里，碎片拔出来后直接消失；松手后拔碎片的音效仍一直播放。服务端日志同时显示同一肢体短时间内反复 `WoundSpecialAction` / `session layout ready`（例如 wanted=2 连续 6 次），像是小游戏被立刻关掉后重开。

**根因**：
- 1.0.0 的布局同步修复里，`ExtractionTickHook` 在线分支每帧调用 `HideMissingPieces`，把所有 `0xFF`（含被拔出的片）以及布局外的对象都压到 `y=9000`。被拔出的片在主机布局里本来就是 `NoPiece`，于是客机/主机本地一帧内就把它从屏幕上藏掉，而原版行为是拔出后仍留在拔片线以上可见。
- Together 的 `ClientReceiver_MinigameSchrapnelLocations` 每 0.065 秒把主机 `shrapnel_locations` 写回 `anchoredPosition`（当前手持的除外），写入后又被本模组推回 9000，下一包又变回来。Together 的 `ShrapnelMinigame_Update_MultiplayerPatch` 一旦发现位置包里有变化就把 `last_packet_was_a_change` 置真，其 Postfix 在未手持时把音效音量推向 1 —— 所以松手后拔片音效不会停。
- 迟到/后来打开同一肢体的客机，其本地回退可见下标（尾部 `wanted` 格）可能与主机当前存活下标不同；`HideMissingPieces` 只藏不显，活片在回退范围外时会全被藏掉，本地 `Update` 数到 0 直接 `EndMinigame`，反复打开就反复瞬间关闭（日志里 wanted=2 连续 6 次 layout ready）。
- 附注：客机 `limb.shrapnel` 仍会被原版 `ShrapnelMinigame.Update` 按本机可见数写回；本模组在线分支不改写它，修正可见性后本地计数与主机一致。

**修复**：
- `HideMissingPieces` 改为 `HideOutsideLayout(pool, layout)`：**只**隐藏 `i >= layout.Length` 的多余克隆对象（主机会话根本没有这些下标，Together 的位置包不会碰它们）。布局内的 `0xFF`（已拔出/初始隐藏）不再每帧写 `y=9000`，交给 Together 自己的位置同步：初始隐藏片本来就由 `ShrapnelMinigameSession.Init` 抬到 +2500，拔出的片保留玩家松手时的 y>35 位置，与原版一致。
- `ExtractionStartHook` / `ExtractionTickHook` 两处调用同步改名；其余布局套贴图、存活视图统计、结束清理与单机逻辑不变。
- **布局字节扩展（仍是同一个 TagLayout，不新增 tag）**：`0..3` = 存活片的材质；`4..7` = 已拔出但仍留在拔片线以上的材质（原 kind + 4）；`255` = 该槽位本来就没有碎片。`HostBridges.RefreshLayouts` 对已拔出片写 `kind + 4`，`ExtractLayoutBook.TryKind` 统一解码；`ApplyLayoutSprites` 与在线 `ExtractionTickHook` 对 `4..7` 只套贴图、不计入存活。这样迟到打开的客机既能看到已拔出的片，也能看到它正确的材质贴图。
- 版本 1.0.2（1.0.2.0），GUID / 频道 / 协议 / 配置 / 分布数值不变。

**验证**：清 bin/obj Release 重编 0 警告 0 错误；Mono.Cecil 核对程序集 `Embedded Shrapnel Overhaul 1.0.2.0`、`BepInPlugin ... | Embedded Shrapnel Overhaul | 1.0.2`、三张内嵌 PNG 哈希不变、9 个类级钩子、只有 `TogetherGateway` 引用 Together/LiteNetLib 类型；反编译确认 `HideOutsideLayout` 从 `layout.Length` 起循环，DLL 内不再有 `HideMissingPieces`。最终 DLL 55296 B，SHA256 `CF8599522614C12598187B8884CE06D3E567158F3715086CF34D26FDDC137511`。**游戏内尚待梦角复测**。

### 2026-12-25 · v1.0.1：玻璃与金属碎片贴图换为 v2

- 玻璃碎片内嵌贴图替换为 `贴图\玻璃碎片v2.png`（1447 B，26×138 RGBA 8-bit 标准 PNG，SHA256 `FF2B131E2115FD2BF29FD6AC0A8B920A0A5EA1508207FF6FF306B098DD4CB98E`）：`Resources\Embedded\glassSplinter.png` 已覆盖，DLL 逻辑名仍为 `eso.glass.png`。
- 金属碎片内嵌贴图替换为 `贴图\金属碎片v2.png`（1396 B，26×138 RGBA，SHA256 `5E4001EECC7228C19DB044535E182D46F1B042B9091839E349C1BCEB31DB0CD0`）：`Resources\Embedded\metalSplinter.png` 已覆盖，DLL 逻辑名仍为 `eso.metal.png`。梦角需求中金属一栏给出的仍是 `玻璃碎片v2.png` 路径；本龙按目录里新放入的 `金属碎片v2.png` 作为金属替换图执行。
- 钟乳石 `eso.stalactite.png`（1769 B）不变；旧贴图文件仍保留在 `贴图\新玻璃碎片.png` / `新金属碎片.png`（不再内嵌）。
- 版本升到 **1.0.1**：`Entry.cs` 的 `ModVersion`（BepInPlugin 随之 1.0.1）与就绪日志；csproj / Assembly / File 1.0.1.0、InformationalVersion 1.0.1。GUID、频道、数值与逻辑未改。
- 验证：清 `bin`/`obj` 重编 **0 警告 0 错误**；Mono.Cecil 核对 `[Embedded Shrapnel Overhaul] 1.0.1.0`、`BepInPlugin ... | Embedded Shrapnel Overhaul | 1.0.1`、三张内嵌资源大小（eso.metal.png 1396 B、eso.glass.png 1447 B、eso.stalactite.png 1769 B）、9 个类级钩子、只有 `TogetherGateway` 引用 Together/LiteNetLib 类型。最终 DLL 55296 B，SHA256 `631A1E15DCEC71D2FE1EC6B8091A29B9CCAEE79FF15BBFFFC05FCE4116B143A0`；已更新 dist 并部署客机/专服 `BepInEx\plugins\Embedded Shrapnel Overhaul.dll`。**尚未实机**。

### 2026-12-25 · 修复客机 B 与客机 A 的拔片小游戏位置/种类不一致（版本仍 1.0.0）

**实机现象**：客机 A 打开某肢体上的拔碎片小游戏后，客机 B 再反复打开同一肢体的拔片小游戏，B 眼中的碎片位置甚至种类都和 A 不一样；A 自己正常。

**根因（三处叠加）**
1. Together 的 `ShrapnelMinigameSession` 在主机端用一组按对象下标（object index）组织的 `shrapnel_locations`，以约 0.065 秒周期把位置同步给参与客户端；`ClientReceiver_MinigameSchrapnelLocations` 按下标把位置写进 `ShrapnelMinigame.objects[i].anchoredPosition`。旧重写版在 `ExtractionStartHook` 只按本机当前 `limb.shrapnel` 套用“≤5 片取 5 格尾部、>5 片从 0 开始”的本地规则来分配“哪些对象可见、每个对象用什么贴图”，并再次本地随机散布。只要 B 打开时主机会话已经因超过 5 片而扩展过 `shrapnel_locations`，或 A 已经拔出过若干片（主机列表仍保留原长度和空洞），B 的绑定下标与主机会话下标就对不上，且本机多余的可见对象不会被隐藏，产生错误位置/幻影碎片。
2. 材质列表（种类）是每客户端本地账本；`ExtractionTickHook` 在线时每个 Update 都用本机打开的可见列表回写 `limb.shrapnel` 和材质账本。B 打开得晚、账本未齐或与主机顺序不同时，会把自己的错误顺序不断覆盖回去；即使主机 5 秒全量重发也很快又被 B 本地回写冲掉。主机端只按数量 `ShrinkTo(limb, now)` 从尾部裁剪，也不能在任意下标被拔出后保持正确的种类顺序。
3. 首次打开时 `ExtractionStartHook` 的本地随机散布在 B 看来要等主机首包才纠正，且旧版本没有一套按会话下标同步种类的通道；B 反复打开就一直看到本机随机结果/错种类。

**修复**
- **主机会话下标 → 材质种类映射**：`HostBridges.SessionInitBefore` 建立 `SessionSeat`（会话、肢体、`shrapnel_locations` 引用、`KindAt` 每下标材质种类），按初始可见格映射：`wanted > 5` 时主机会话刚扩成 `wanted` 格全部可见（0 起），`wanted ≤ 5` 时保留 5 格、仅尾部 `[5-wanted, 5)` 可见；对象下标与打开客户端 `Minigame.Start` 的初始顺序一致。
- **主机心跳与每帧对账**：`TogetherBinding` 追加对嵌套 `ShrapnelMinigameSession.FixedUpdate` 的 postfix 挂载（`HostBridges.SessionFixedAfter`）作为活跃心跳（`SessionTickBridgeReady`，缺失时 5 秒重试）。`ShardHub.Pump` 主机每个 Update 调 `HostBridges.RefreshLayouts(now)`：按 `shrapnel_locations[i].y < 34` 判断下标是否仍可见，按**下标升序**重建主机肢体的材质账本 `LimbInventory.ReplaceKinds` 并同步 `limb.shrapnel`；1 秒无心跳的会话作为过期清理。`InspectBody` 在活跃会话期间不再做从尾部裁剪的 `ShrinkTo`。
- **新布局包（v2 协议追加 `TagLayout = 3`）**：主机每 0.2 秒通过 `TogetherGateway.SendLayout` 向其余客户端广播布局：`[TagLayout][AnyObjectNetId(limb)][total][每下标 1 字节：0..3 材质种类，0xFF=无片/已拔出/超出]`。`OnHostSnapshot` 解析新 tag；`ShardHub.ReceiveLayout` 存入客户端 `ExtractLayoutBook`（`Hooks/ExtractionView.cs`）。`TagIntent/TagSnapshot` 字节布局未变，仅追加 tag。
- **客户端按主机下标套贴图，不再本地回写账本**：`ExtractionTickHook` 在线分支改为读取 `ExtractLayoutBook`：对每个下标按主机种类设置贴图（`ExtractionBases` 记录每对象的原始底图，Wood/缺省回退底图），把 `y < 34` 的存活对象存入视图；`HideMissingPieces` 把布局外或 `0xFF` 的池对象压到 `y = 9000`，杜绝因本地旧 `wanted` 造成的幻影/错误位置；在线时**不再**写回 `limb.shrapnel` 或 `LimbInventory` 账本（由主机快照与布局包负责）。`ExtractionStartHook` 若已收到布局，立刻按布局套贴图并隐藏缺失（协作客户端即使未开小游戏也能收到主机布局包，因为它广播给所有客机）。`ExtractionEndHook` 在小游戏结束时清掉本地 `ExtractLayoutBook`，下次重新打开等待主机最新布局。单机分支保持原逻辑不变。
- **结果**：A 与 B 的碎片位置都来自 Together 主机的同一 `shrapnel_locations` 下标；A、B 每个下标的贴图种类都来自主机 `KindAt` 映射与同一个 `TagLayout` 包，所以 A/B 看到的碎片位置和种类应一致；B 反复打开同一肢体也不会再被本地随机或本机旧账本带偏。拔片时主机的 `KindAt` 按下标保留存活片的原种类，A 已打开的视图不变，B 新打开也按同一按标映射。

**验证**：清 `bin`/`obj` 重编 **0 警告 0 错误**；Mono.Cecil 复核程序集 `[Embedded Shrapnel Overhaul] 1.0.0.0`、9 个类级 `[HarmonyPatch]` 钩子、只有 `TogetherGateway` 引用 Together/LiteNetLib 类型、新增 `ExtractLayoutBook`/`ExtractionBases` 类型；确认 Together 5.5.9 嵌套 `MinigameMPManager/ShrapnelMinigameSession` 有 `FixedUpdate()` 实例方法可供 postfix 挂载。最终 DLL 54784 B，SHA256 `940CE317F15671FB415205C71DAECD39557A26F5D466F676C436AD195ABAB78F`；已更新 dist 并部署客机/专服 `BepInEx\plugins\Embedded Shrapnel Overhaul.dll`。**仍未实机**，请按 A 先打开、B 反复打开同一肢体（含 >5 片与 A 拔出若干片之后）复测。

### 2026-12-24 · 全量代码审查与修复（版本仍 1.0.0）

对第二稿 `src/` 全部 19 个 `.cs` 文件、工程文件与最终 DLL 做了全量审查（逻辑、边界、联机协议、Harmony 钩子、反射桥接、异常路径），确认并修复以下问题：

1. **满 15 片时联机客机踩玻璃会丢失扎脚伤害（已修）**：客机 `ShardHub.Inject` 原先在 `before >= MaxShards` 时直接 return，不下发 `GlassStep` intent；主机 `ReceiveIntent` 也在已满时提前 return。主机 `HostBridges.GlassBefore` 又抑制了 Together 对远端肢体的玻璃 claim → 已满 15 片的远端肢体踩玻璃既不加碎片也不受 barefoot 伤害/音效。现在客机对 `GlassStep` 在满片时仍下发 intent；主机 `ReceiveIntent` 对 `GlassStep` 放行到 `ResolveGlassIntent`（仍执行一次原版 `ApplyGlassLimb` 伤害，`AddRoll` 自然因满不追加）；其它来源仍在满片时提前结束。
2. **GlassStep 请求增加归属校验（加固）**：`ReceiveIntent` 对 `GlassStep` 要求目标肢体 `limb.body == sender`（玻璃踩踏永远是本地受害者；`GlassFootstepHook` 只快照本地镜头 Body）。防止客机把其它玩家的肢体指定为玻璃踩踏，让主机直接调用 `ApplyGlassLimb` 造成远程伤害。
3. **服务端/客端频道监听注册重试可能永久卡死（已修）**：第二稿初版用单一 `_listening`，`TogetherGateway.OpenChannel` 一次注册两个接收器；若服务端注册成功、客端注册抛异常，下一次重试会先对已注册的服务端再次 `RegisterCustomServerReceiver` 触发重复异常，客端永远安装不上。现在拆为 `TogetherGateway.OpenServerChannel` / `OpenClientChannel`，`ShardHub` 用 `_serverListening` / `_clientListening` 各自判断、各自 try/catch、只重试缺失的一侧。
4. **Together 桥接反射异常可能冲出 `Plugin.Update`（已修）**：`TogetherBinding.Maintain` 每 5 秒重试 `TryWire`，其中 `AccessTools.Method` 等反射查询在 Together 部分加载/异常时可能抛出，原先会从 `Entry.Update` 逃出并中断同一帧的 `ShardHub.Pump`。现在 `TryWire` 内对 claim / gun / needle / session 四个分组分别 try/catch 并只告警一次，任何失败组都不阻断其它组和 `Pump`。
5. **主机广播网络异常未捕获（已修）**：`ShardHub.Publish` 调用 `TogetherGateway.SendSnapshot` 原先未 try/catch；网络发送异常会从 `Inject`/host 钩子逃出。现在捕获并告警，`SentCount` 只在发送成功后更新（发送失败时 0.2 秒巡扫会重试）。
6. **哨兵 -1 的防御性保护（已加）**：`Publish` / `ReceiveSnapshot` / `ReceiveIntent` 在 `limb.shrapnel < 0`（补丁暂存哨兵）时不广播/不覆盖/不处理，避免异常路径残留 -1 时把错误状态广播成 0 或把哨兵覆盖成主机旧数量。
7. **`LimbInventory.OverwriteFromHost` 清片时残留空账本项（已清）**：主机快照 `count == 0` 时直接移除 `Stacks[limb]`，不再写入空 `List`。

审查后编译与核对：清 `bin`/`obj` 重编 **0 警告 0 错误**；Mono.Cecil 复核程序集 `[Embedded Shrapnel Overhaul] 1.0.0.0`、GUID `local.laisiruiwa.embeddedshrapneloverhaul`、显示名与版本、三张内嵌 PNG（`eso.metal.png` 1071 B / `eso.glass.png` 1515 B / `eso.stalactite.png` 1769 B）字节不变、9 个类级 `[HarmonyPatch]` 钩子齐全、**仍只有 `TogetherGateway` 引用 Together/LiteNetLib 类型**、DLL 不含旧 GUID/旧频道。最终 DLL 49664 B，SHA256 `EA6599DA4CE36C516881993912C4F72288CF5FE263D39AB57D8881F4CEF79566`；已更新 dist 并部署客机/专服 `BepInEx\plugins\Embedded Shrapnel Overhaul.dll`。**仍未实机**。

**审查发现但保留的边界/风险（非本次改动引入，供后续实机判断）**：
- 联机信任边界：主机 `ReceiveIntent` 允许客机对任意 20 距离内肢体上报 `Bulb` / `Gunshot` / `LightGunshot` / `Needle` / `Stalactite`（30 次/秒令牌桶）；合法玩法中炮塔/钟乳石可能命中他人肢体，故未收窄。带恶意或异常客机可为附近肢体增加碎片；如要更严格，可改成目标必须是发送者自己或按目标肢体另加冷却。
- 客机 `BlastHook.After` 仍会对本地预测的爆炸逐肢体发 `OtherBlast` intent，主机白名单会拒绝（不发碎片，仅浪费少量包）；爆炸碎片依赖主机端也执行 `CreateExplosion` 并通过主机桥/广播下发（与旧版一致）。实机联机爆炸时需确认主机端确有执行。
- 拔片小游戏 `ExtractionStartHook` 只把开始时可见的碎片记入 `ExtractionViewBook`；若小游戏已打开期间主机又给该肢体加片，客机 `ExtractionTickHook` 的 `left` 最多为原可见数，可能把本机 `limb.shrapnel` 临时写回较小值，直到主机 5 秒 `FullSync` 再覆盖（旧版同结构）。
- `ExtractionStartHook` 绑定可见碎片时跳过没有 `Image` 组件或图像为空的项；正常资源不会出现，属防御边界。
- `BlastHook` 的静态 `Baseline` 不支持嵌套 `CreateExplosion` 重入；`BulbBurstHook` / `NeedleHook` / `SentinelSlot` 假设单线程执行。
- `LimbInventory.ReadKinds` 会调用 `Normalize` 修正账本（并非纯只读）；`Config.DebugLog` 只在 `Awake` 读取一次，运行中修改需重启才影响 `VerboseLog`（旧版同）。

### 2026-12-24 · 修正 DLL / 程序集名：改回带空格的 `Embedded Shrapnel Overhaul.dll`

- 梦角指出新版输出 DLL 名丢了空格。第一稿为区分旧版把 `<AssemblyName>` 改成了连写 `EmbeddedShrapnelOverhaul`，导致产物变成 `EmbeddedShrapnelOverhaul.dll`；现在把 csproj 的 `<AssemblyName>` 改为 `Embedded Shrapnel Overhaul`（与显示名一致），产物恢复为 `Embedded Shrapnel Overhaul.dll`。
- 其它身份不变：版本 1.0.0.0、GUID `local.laisiruiwa.embeddedshrapneloverhaul`、频道 `embeddedshrapneloverhaul.shard.sync.v2`、根命名空间代码 `EmbeddedShrapnelOverhaul` 与 csproj 文件名不变。
- dist 改到 `dist\Embedded Shrapnel Overhaul\Embedded Shrapnel Overhaul.dll`（旧的 `dist\EmbeddedShrapnelOverhaul` 目录已移除）；客机与专服插件目录里的旧连写 DLL 已删除并部署 `Embedded Shrapnel Overhaul.dll`。
- 清 `bin`/`obj` 重编 0 警告 0 错误。最终 DLL 48640 B、版本 1.0.0.0、SHA256 `2E78D12F309DAE1D35EC05170643D4C4692E97B3E9FE7440ED67E906B9809F47`；Mono.Cecil 核对程序集 `[Embedded Shrapnel Overhaul] 1.0.0.0`、`BepInPlugin` 仍为 `local.laisiruiwa.embeddedshrapneloverhaul | Embedded Shrapnel Overhaul | 1.0.0`、9 个挂点与只有 `TogetherGateway` 引用 Together/LiteNetLib 类型不变。

### 2026-12-24 · 重写第二稿：拆分架构并降低旧版相似度

梦角指出第一稿与旧版代码相似度偏高后，保留（实测）行为数据不变，重做了实现结构、类型命名与网络封装：

- **第一稿实测**（旧版 `Embedded Shrapnel Overhaul (旧)\src` 对第一稿）：全量规范化原始字符相似度 6.9%，token 5-gram Jaccard 0.298，旧版 5-gram 有 46.4% 在新版出现，单文件原始最高 `TogetherTransport` 0.79。
- **第二稿结构**：删除第一稿的 `Core/Patches/Network` 与 `Plugin.cs`，改为 `Entry.cs` + `Model/`（Materials、LimbInventory、EmbeddedImage）+ `Hooks/`（SentinelSlot、LimbBaseline、LimbSentinelBatch、GlassFootstepHook、BulbBurstHook、NeedleHook、GunHitHook、BlastHook、IcicleHook、ExtractionView、Recovery）+ `Net/`（ShardHub、TogetherGateway、HostBridges、TogetherBinding）。类型、枚举、字段、方法、日志文字与错误信息整体重命名（例如 ShardLedger→LimbInventory、ShardKind→MaterialKind、ShardCause→DamageCause、ShardProfile→ShardRule、ShardCatalog→CauseTable、ShardNetwork→ShardHub、TogetherBridge→TogetherGateway、TogetherShrapnelPatches→TogetherHooks/HostBridges+TogetherBinding、ShrapnelNetwork.Gain→ShardHub.Inject）；哨兵逻辑抽出为 `SentinelSlot` / `LimbBaseline` / `LimbSentinelBatch` 三个可复用部件；`TogetherGateway` 改为 `LinkRole` 位标志枚举 + 单一 `Query()` 角色判定 + 一次 `OpenChannel` 注册双端（不再多个 IsRunning/IsServer/IsClient 布尔薄包装）。
- **第二稿相似度自查**（同口径）：全量规范化原始字符相似度 **4.3%**；token 5-gram Jaccard **0.149**（旧 5-gram 被新覆盖 26.7% / 新被旧覆盖 25.1%）；8-gram Jaccard **0.089**；12-gram Jaccard **0.048**；单文件原始最高 0.16（`TogetherGateway.cs` 0.52，因共用 Together API 调用形态）。剩余重合主要是游戏/Together 固定 API 名、Harmony/BepInEx 特性与语言关键字模板。
- **行为一致性**：分布表（10 档）、上限 15、钟乳石 ≥15 肌肉扣除 + 70%、客机白名单、30 次/秒令牌桶、距离 20、5 秒快照、0.2 秒巡扫、Together 主机 5 个桥接目标与玻璃/PvP/断针去重逻辑均保留；Together 实际方法名 `ApplyBoomLimb` / `ApplyGlassLimb` / `Stolen_ShootApplyDamageLimb` / `Server_SyringMinigame_BrokeNeedle` / 嵌套 `MinigameMPManager/ShrapnelMinigameSession.Init` 再次核对一致。
- **验证**：清 `bin`/`obj` 重编 0 警告 0 错误；Mono.Cecil 复核程序集 `Embedded Shrapnel Overhaul 1.0.0.0`、GUID 与版本、三张内嵌 PNG 哈希一致、9 个类级挂点、只有 `TogetherGateway` 引用 Together/LiteNetLib 类型、DLL 内不含旧 GUID/旧频道。最终 DLL 改名后 48640 B，SHA256 `2E78D12F309DAE1D35EC05170643D4C4692E97B3E9FE7440ED67E906B9809F47`。已更新 dist 并部署客机/专服，旧版 DLL 仍在备份目录未回到插件目录。**尚未实机**。

## v1.0.0 · 2026-12-24 · 从头重写

旧版 1.2.6 文件已移到 `E:\临时\Embedded Shrapnel Overhaul (旧)\`，本目录为从零重写的 1.0.0。玩法行为与旧版 1.2.6 对齐，但代码、程序集、GUID、配置与网络协议全部新起。

**全新身份**

- GUID `local.laisiruiwa.embeddedshrapneloverhaul`；插件显示名仍为 `Embedded Shrapnel Overhaul`。
- 程序集 / DLL `Embedded Shrapnel Overhaul`（初稿曾误写成连写 `EmbeddedShrapnelOverhaul`，已纠正）；版本 1.0.0 / 1.0.0.0。
- 网络频道 `embeddedshrapneloverhaul.shard.sync.v2`（新 v2 协议：Request = 来源 + AnyObjectNetId；State = AnyObjectNetId + 数量 + 材质列表）。
- 新 GUID 意味着新配置文件、不继承旧版 cfg；旧版 DLL 必须删除，不能与新版同时安装。

**重写内容**

- 核心数据：`Core/ShardTypes.cs`（`ShardKind`、`ShardCause`、`ShardProfile`、`ShardCatalog`）与 `Core/ShardLedger.cs`（每肢体材质账本，上限 15，Reconcile/AddRoll/Trim/View/SetRemote/ResolveSprite/Prune）。
- 现代 HarmonyX 补丁全部重写：`GroundGlassPatch`、`LightbulbPatch`、`TurretShootPatch`、`SyringeMinigamePatch`、`ExplosionPatch`、`StalactitePatch`、`MinigameStartPatch` / `MinigameUpdatePatch` / `MinigameEndPatch`、`PatchRecovery` / `LimbCollector`。
- 多人层重写：`Network/ShardNetwork.cs`（主机权威、客机不本机随机、30 次/秒令牌桶、距离 ≤20、5 秒全量重发、0.2 秒巡扫、5 秒清理）；`Network/TogetherTransport.cs`（唯一引用 Together/LiteNetLib 类型、NoInlining 隔离）；`Network/TogetherHooks.cs`（反射安装 Together 主机侧桥接并每 5 秒重试安装）。
- 保留旧版 1.2.6 全部行为：10 类来源的数量/材质表、每肢 15 上限、地雷 60/20/20、炮塔自毁 80/10/10、通用爆炸各 1/3、钟乳石 ≥15 肌肉扣除后 70% 出 1–2 片、拔出小游戏 >5 对象克隆与贴图、假肢保留原版贴图、联机阈值 `y < 34` / 单机 `y < 35`、Together claim 桥接与哨兵恢复。
- 贴图复用旧版三张 26×138 RGBA PNG（金属 / 玻璃 / 钟乳石），以新逻辑名 `eso.metal.png`、`eso.glass.png`、`eso.stalactite.png` 内嵌；原始贴图副本保留在 `贴图/`。

**验证**

- `dotnet build src\EmbeddedShrapnelOverhaul.csproj -c Release`：0 警告 0 错误。
- Mono.Cecil 核对：程序集 `EmbeddedShrapnelOverhaul 1.0.0.0`；`BepInPlugin` 为 `local.laisiruiwa.embeddedshrapneloverhaul | Embedded Shrapnel Overhaul | 1.0.0`；三张内嵌 PNG 与源文件 SHA256 一致；9 个类级 `[HarmonyPatch]` 挂点齐全；只有 `TogetherTransport` 类型引用 Together/LiteNetLib 成员；DLL 不含旧 GUID 与旧频道。
- **尚未在游戏内实测**，单机、联机与 Together 桥接仍需实机验收（见 README 的验证边界）。
