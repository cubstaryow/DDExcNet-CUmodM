# Embedded Shrapnel Overhaul 1.0.2（重写版）

《Casualties Unknown》的独立外部模组：按伤害来源调整弹出的弹片数量与材质，新增玻璃 / 金属 / 钟乳石视觉碎片，并支持单机与 Together 联机。

**本工程是从头重写的版本（当前 1.0.2），采用新 GUID 与新网络频道，不继承旧版 1.2.6 的配置；程序集与 DLL 名使用带空格的 `Embedded Shrapnel Overhaul`（与显示名一致）。**

| 项目 | 1.0.2 重写版 |
| --- | --- |
| 插件显示名 | `Embedded Shrapnel Overhaul` |
| GUID | `local.laisiruiwa.embeddedshrapneloverhaul` |
| 程序集 / DLL | `Embedded Shrapnel Overhaul`（`Embedded Shrapnel Overhaul.dll`） |
| 版本 | **1.0.2** |
| 网络频道 | `embeddedshrapneloverhaul.shard.sync.v2` |
| 前置 | BepInEx 5 + HarmonyX；Together（`CasualtiesMP`）仅联机需要，是真正的软依赖 |

> 旧版 `破片大修-Embedded Shrapnel Overhaul.dll`（GUID `local.casualtiesunknown.randomshrapnelpieces`，1.2.6）已从游戏插件目录移除并备份到 `E:\临时\临时文件\_backup_ESO_1.2.6_破片大修-Embedded Shrapnel Overhaul.dll`。旧版工作区文件在 `E:\临时\Embedded Shrapnel Overhaul (旧)\`。新 GUID 不会读取旧 cfg，两个模组也不能同时安装。

## 玩法行为（与旧版 1.2.6 一致）

每次“弹片注入”按来源抽取数量与材质，并**累加**到肢体已有的 `shrapnel` 上；**每个肢体上限 15 片**，达到上限后新的来源不再累加。

| 来源 | 数量 | 材质分布 |
| --- | --- | --- |
| 踩到地面玻璃碎片（`GroundGlass.OnCollisionEnter2D`） | 3–5 | 100% 玻璃 |
| 灯泡在头部槽位爆裂（`lightbulb`，`CustomItemBehaviour.Update`） | 2–4 | 100% 玻璃 |
| 炮塔 / 枪地雷 / 陷阱弹击杀（`TurretScript.Shoot`，原版写 3–5） | 4–5 | 100% 金属 |
| 员工手枪等低伤害枪击（`GuardScript.Fire` → `TurretScript.Shoot`，原版写 1–2） | 1–2 | 100% 金属 |
| 地雷爆炸（`MineScript.Update` / `OnDestroy` 引发的 `CreateExplosion`） | 4–5 | 60% 金属、20% 木头、20% 玻璃 |
| 炸药爆炸（`CustomItemBehaviour.DynamiteExplode` 引发的 `CreateExplosion`） | 4–5 | 100% 木头 |
| 受损炮塔自毁（`TurretScript.Update` 引发的 `CreateExplosion`） | 4–5 | 80% 金属、10% 木头、10% 玻璃 |
| 通用爆炸（其余 `CreateExplosion`，包括重力袋等） | 4–5 | 木头 / 金属 / 玻璃各 1/3 |
| 注射器事故（`SyringeMinigame.Update` 拔针过深） | 1 | 100% 金属 |
| 被普通钟乳石（`stalactite`）坠落命中，且本次伤害扣除的肌肉健康度 ≥15 点（`DamagingCrate.OnCollisionEnter2D`） | 1–2（先过 15 点门槛再判定 70% 概率，否则 0 片） | 100% 钟乳石破片 |

- 钟乳石：普通 `stalactite` 与冰 `icestalactite` 共用命中代码，本模组只按同物件上的 `BuildingEntity.id == "stalactite"` 识别普通版；不额外扣任何生命值。肌肉健康度实际扣除量 `before - after` 必须 `>= 15` 才进入 70% 判定。
- 炮塔命中写入的数量决定档位：≤2 走轻枪档（1–2 金属），≥3 走炮塔档（4–5 金属）。
- 分布与数量表在 `src/Model/Materials.cs` 的 `CauseTable` / `ShardRule`。

### 视觉

- 每个受伤肢体记录一份材质列表（`LimbInventory` 的 `Stacks`，`Wood` / `Glass` / `Metal` / `Stalactite`）；抽出弹片的迷你游戏（`ShrapnelMinigame`）按材质渲染：
  - 金属 → `eso.metal.png`（1.0.1 起为 `贴图\金属碎片v2.png`，1396 B，26×138 RGBA）
  - 玻璃 → `eso.glass.png`（1.0.1 起为 `贴图\玻璃碎片v2.png`，1447 B，26×138 RGBA）
  - 钟乳石 → `eso.stalactite.png`（1769 B，26×138 RGBA）
  - 木头 → 保持原版碎片贴图
- 三张贴图内嵌在 DLL 中，没有外部资源目录；假肢保留原版 `shrapnelprosthesis` 贴图。
- 原版迷你游戏只有 5 个碎片对象；`ExtractionStartHook` 在需要时克隆出额外对象（联机时始终预备 15 个对象与 `client_shrapnel_owners` 槽位）。首帧按本机 `wanted` 回退：≤5 片为尾部 `[5-n, 5)`，>5 片为 `[0, n)`，其余停放在 `y = 9000`；联机收到主机布局后，存活与拔出的位置以 Together 主机的 `shrapnel_locations` 为准，本模组只隐藏 `i >= 布局长度` 的多余克隆对象（1.0.2 起不再把布局内的已拔出片每帧压到 9000；布局字节 `0..3` 存活、`4..7` 已拔出保留材质、`255` 无槽位）。
- `ExtractionTickHook` 在拔出后重数剩余可见碎片并裁剪材质列表；联机按主机布局统计 `y < 34` 的存活视图并套用主机材质，不自行改写 `limb.shrapnel` 或账本（由主机快照/布局负责；原版 Update 的本地计数在正确布局下与主机一致），单机保持 `y < 35` 计数与 `ReplaceKinds` 账本逻辑。`ExtractionEndHook` 在 `MinigameBase.EndMinigame` 时移除会话记录。

## 重写后的代码结构

这是第二稿结构：第一稿与旧版骨架过近，已整体换成按语义拆分的分层写法，并重命名大部分私有类型/成员。

```
src/
  Entry.cs                      ShardOverhaulPlugin：BepInPlugin、Config、贴图解码加载、Harmony 注册、Update 驱动
  Model/
    Materials.cs                MaterialKind、DamageCause、MaterialOdds、ShardRule、CauseTable
    LimbInventory.cs            LimbInventory：材质账本（Stacks）、上限 15、Normalize/AddRoll/ShrinkTo/ReplaceKinds/ReadKinds/OverwriteFromHost/PickSprite
    EmbeddedImage.cs            EmbeddedImage.Decode：内嵌 PNG 解码为 Sprite
  Hooks/
    SentinelSlot.cs             单个肢体 -1 哨兵槽（Park/Unpark/Restore）
    LimbBaseline.cs             多肢体快照（Capture/RestoreGrown/RestoreChanged/RestoreAll）
    LimbSentinelBatch.cs        多肢体 -1 批量哨兵（Arm/ReleaseWritten/RestoreAll）
    GlassFootstepHook.cs        GroundGlass.OnCollisionEnter2D
    BulbBurstHook.cs            CustomItemBehaviour.Update（lightbulb）
    NeedleHook.cs               SyringeMinigame.Update
    GunHitHook.cs               TurretScript.Shoot（炮塔 / 枪地雷 / 手枪）
    BlastHook.cs                WorldGeneration.CreateExplosion（栈分类 + FIFO 256）
    IcicleHook.cs               DamagingCrate.OnCollisionEnter2D（普通钟乳石）
    ExtractionView.cs           ExtractionStartHook / ExtractionTickHook / ExtractionEndHook / ExtractionViewBook / ShardPieceView
    Recovery.cs                 LimbScan + PendingRestore
  Net/
    ShardHub.cs                 纯逻辑主机权威层（不引用 Together / LiteNetLib 类型）
    TogetherGateway.cs          唯一引用 Together / LiteNetLib 类型的文件；LinkRole 位标志角色查询、收发与玩家遍历
    HostBridges.cs              Together 主机侧写入点的回调（Boom/Glass/Bullet/Syringe/SessionInit）
    TogetherBinding.cs          反射查找 Together 方法并挂载 HostBridges；5 秒重试缺失项
Resources/Embedded/             三张 PNG 源文件（metal / glass / stalactite，csproj 以 eso.*.png 内嵌）
贴图/                           贴图原件与说明（不参与构建）
```

### 游戏侧钩子（现代 HarmonyX，无 IL 转译器）

- `GlassFootstepHook`：`GroundGlass.OnCollisionEnter2D` 前缀快照目标 Body 各肢体 `shrapnel`/`pain`，原版 / Together 前缀照常执行；后置只对本地 Body 中 `pain` 确实升高的非假肢肢体还原旧 `shrapnel`，再 `ShardHub.Inject(GlasStep)`。
- `BulbBurstHook`：`CustomItemBehaviour.Update` 用 `SentinelSlot` 暂存灯泡槽肢体；写入发生后 `Inject(Bulb)`。
- `GunHitHook`：`TurretScript.Shoot` 前缀用与游戏相同的 `Physics2D.RaycastAll` 取本次可命中的最近肢体（`forceHead` 取头）并用 `LimbSentinelBatch` 全部置 -1；后置把被写入的肢体还原后按写入数发 `Gunshot`（≥3）或 `LightGunshot`（≤2）。联机客机在 Together 子弹桥已装上时跳过本地注入，由主机桥处理。
- `NeedleHook`：`SyringeMinigame.Update` 经反射字段 `limb` 取目标肢体，事故分支写入后发 `Needle`。
- `BlastHook`：`WorldGeneration.CreateExplosion` 用 `LimbBaseline` 快照所有玩家肢体，后置 `RestoreGrown` 还原本次升高的肢体并按 `ReadCallStack` 分类（`TrapClaim.ConsumeMine` / `MineScript.Update|OnDestroy` → 地雷；`CustomItemBehaviour.DynamiteExplode` → 炸药；`TurretScript.Update` → 炮塔自毁；其余 → 通用爆炸）发对应档位。每个 `ExplosionParams` 的分类记在 FIFO `CauseOrder`（容量 256，只淘汰最旧）供 Together 桥复用。
- `IcicleHook`：只识别 `BuildingEntity.id == "stalactite"`；前缀记肢体与 `muscleHealth`，后置在 `_muscleBefore - limb.muscleHealth >= 15f` 且 `UnityEngine.Random.value < 0.7f` 时发 `Stalactite`；不修改原伤害。
- `PendingRestore.RecoverAll`（`PendingRestore`）：每帧开头恢复未配对前缀留下的 -1 哨兵。

### 联机（主机权威，v2 新协议）

- 角色判定集中在 `TogetherGateway.Query()`：返回 `LinkRole` 位标志（`Offline=0`、`Alive=1`、`Host=2`、`Guest=4`）；`ShardHub.ActiveHost` / `ActiveGuestt` 由位与判断，不再用多个布尔属性。
- 频道 `embeddedshrapneloverhaul.shard.sync.v2`；消息 tag：`TagIntent=1`（客机→主机：来源 byte + `AnyObjectNetId(limb)`），`TagSnapshot=2`（主机→其余客户端：`AnyObjectNetId(limb)` + 数量 byte + 材质数量 byte + 材质 byte[]）。
- 单机：`ShardHub.Inject` 直接 `LimbInventory.AddRoll`。
- 主机 / 专服：本地 `AddRoll` 后 `Publish` 该肢体 `{数量, 材质列表}`。
- 客机：**不本机随机**，只发 intent；主机校验后抽取并广播，客机用 `LimbInventory.OverwriteFromHost` 覆盖本机对应肢体。
- 主机校验：来源白名单在 `CauseTable.GuestMayReport`（GlassStep/Bulb/Gunshot/LightGunshot/Needle/Stalactite）；发送者 Body 与目标肢体距离 ≤20；每发送者 30 次/秒令牌桶；已达 15 片忽略；爆炸类只由主机产生，不接受客机请求。
- 迟到 / 重连：主机每 5 秒 `PushAll` 对所有带片（或带材质记录）的肢体重发快照；每 0.2 秒 `ScanAllBodies` 巡扫玩家肢体，发现外部改动（例如拔出碎片）时裁剪材质列表并重新广播；每 5 秒 `Cleanup` 清理已销毁对象、过期预算、旧会话。
- 踩玻璃的 Together claim 竞态：主机在 `HostBridges.GlassBefore` 对远端肢体的 `ApplyGlassLimb` 返回 false（抑制 claim 的伤害/写入），由有序的 `ShardHub.ResolveGlassIntent` 通过 `TogetherBinding.ApplyGlassOnce` 调用一次原方法（伤害、音效），再叠加 `GlassStep` 档位；本地主机 Body 保持原版伤害，只替换固定写入。
- Together 5.5.9 主机侧桥接（`TogetherBinding` 反射查找，`HostBridges` 回调，不用类级 HarmonyPatch 引用 Together 类型）：
  - `Together.TrapClaim.ApplyBoomLimb(Limb, ExplosionParams, bool)`：`SentinelSlot` 暂存并替换固定写入为爆炸档位（`BlastHook.CauseOf`）。
  - `Together.TrapClaim.ApplyGlassLimb(Limb)`：见上。
  - `Together.TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb(Limb, bool)`：炮塔/枪地雷/PvP 枪击，遵循 `use_pvp_damage_model` 的 `Math.Max` 语义（写入不大于旧值时不叠加）。
  - `Together.MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle()`：`LimbBaseline` 暂存并还原 Together 的 `Math.Max(shrapnel, 1)` 写入（保留 `pain += 20` 与音效），金属碎片只由本模组的 `Needle` 请求产生。
  - `Together.MinigameMPManager+ShrapnelMinigameSession.Init`：主机侧把 `shrapnel_locations` 从 5 扩到 `min(limb.shrapnel, 15)`（`HarmonyPriority(Priority.First)`）。
- 软依赖：只有 `Net/TogetherGateway.cs` 出现 Together / LiteNetLib 类型，全部入口 `[MethodImpl(MethodImplOptions.NoInlining)]`，只在 `ShardHub.TransportAvailable` 为真后调用；未装 Together 时按单机运行。

## 安装

把 `Embedded Shrapnel Overhaul.dll` 直接放进 `BepInEx/plugins/`（无需子目录，贴图已内嵌）：

```
BepInEx/plugins/Embedded Shrapnel Overhaul.dll
```

**不能与旧版 `破片大修-Embedded Shrapnel Overhaul.dll` 同时安装。**

## 构建（工作区）

```powershell
dotnet build "E:\临时\Embedded Shrapnel Overhaul\src\EmbeddedShrapnelOverhaul.csproj" -c Release --nologo -m:1 -nodeReuse:false
```

产物：`src\bin\Release\netstandard2.1\Embedded Shrapnel Overhaul.dll`；分发副本：`dist\Embedded Shrapnel Overhaul\Embedded Shrapnel Overhaul.dll`。

## 1.0.2 拔片显示与音效修复（2026-12-27）

**问题**：1.0.1 中碎片拔出来后直接消失；即使松手，拔碎片的音效也一直播放。主机日志里同一肢体还反复出现 `WoundSpecialAction` / `session layout ready`，说明迟到打开或重复打开的小游戏会被瞬间关闭。

**原因**：`ExtractionTickHook` 在线分支每帧用 `HideMissingPieces` 把所有 `0xFF` 槽（含已拔出片）压到 `y=9000`，与 Together 每 0.065 秒写回的主机 `shrapnel_locations` 互相覆盖；每次位置包都像“有变化”，Together 就把拔片音效维持在最大音量。对迟到客机，本地回退可见下标与主机当前存活下标不一致时，活片也可能被藏光，原版 `Update` 数到 0 就立刻 `EndMinigame`。

**修复**：只隐藏 `i >= layout.Length` 的多余克隆对象（`HideOutsideLayout`）；布局内的 `0xFF` 槽不再写 `y=9000`，位置完全交给 Together 的 `shrapnel_locations`。初始隐藏槽仍由 Together 抬到 +2500，已拔出的片保持松手时的 y>35 位置（与原版一致）。GUID、频道、协议、配置键与分布数值不变。

**布局字节**：同一个 `TagLayout` 内 `0..3` = 存活片的材质，`4..7` = 已拔出但仍留在拔片线以上的材质（原 kind + 4），`255` = 该槽位本来就没有碎片；`ExtractLayoutBook.TryKind` 统一解码，迟到客机也能给已拔出片套上正确贴图。

**验证**：清 `bin`/`obj` Release 重编 0 警告 0 错误；Mono.Cecil 核对程序集 `Embedded Shrapnel Overhaul 1.0.2.0`、`BepInPlugin` 版本 1.0.2、三张内嵌 PNG 哈希不变、9 个类级钩子、只有 `TogetherGateway` 引用 Together/LiteNetLib 类型；反编译确认 `HideOutsideLayout` 从 `layout.Length` 起循环、DLL 内不再有 `HideMissingPieces`。最终 DLL 55296 B，SHA256 `CF8599522614C12598187B8884CE06D3E567158F3715086CF34D26FDDC137511`。**1.0.2 待梦角游戏内复测**（重点：拔出后碎片仍留在拔片线以上、松手后音效停止、迟到客机不再一开就关）。

## 1.0.1 贴图更新（2026-12-25）

- 玻璃碎片贴图替换为 `贴图\玻璃碎片v2.png`（1447 B，26×138 RGBA 8-bit 标准 PNG，SHA256 `FF2B131E2115FD2BF29FD6AC0A8B920A0A5EA1508207FF6FF306B098DD4CB98E`），源文件 `Resources\Embedded\glassSplinter.png` 已同步覆盖，内嵌逻辑名仍为 `eso.glass.png`。
- 金属碎片贴图替换为 `贴图\金属碎片v2.png`（1396 B，26×138 RGBA 8-bit 标准 PNG，SHA256 `5E4001EECC7228C19DB044535E182D46F1B042B9091839E349C1BCEB31DB0CD0`），源文件 `Resources\Embedded\metalSplinter.png` 已同步覆盖，内嵌逻辑名仍为 `eso.metal.png`。
  （梦角需求里金属一栏贴的仍是玻璃路径，本龙按目录里新放入的 `金属碎片v2.png` 作为金属替换图执行；若金属应改用别的文件，替换 `Resources\Embedded\metalSplinter.png` 重编即可。）
- 钟乳石 `eso.stalactite.png`（1769 B）与木头原版贴图不变；三张贴图的尺寸/CRC 已核对。版本升到 **1.0.1**（程序集/文件 1.0.1.0），GUID、频道、配方数值与 1.0.0 相同。
- 验证：清 `bin`/`obj` 重编 **0 警告 0 错误**；Mono.Cecil 核对 `BepInPlugin ... 1.0.1`、程序集 `Embedded Shrapnel Overhaul 1.0.1.0`、内嵌资源 `eso.metal.png` 1396 B、`eso.glass.png` 1447 B、`eso.stalactite.png` 1769 B；只有 `TogetherGateway` 引用 Together/LiteNetLib 类型、9 个类级钩子不变。最终 DLL 55296 B，SHA256 `631A1E15DCEC71D2FE1EC6B8091A29B9CCAEE79FF15BBFFFC05FCE4116B143A0`；已更新 dist 并部署客机/专服。**尚未实机**。

## 多人拔片小游戏布局同步修复（2026-12-25，1.0.0 时修复）

**问题**：客机 A 打开某肢体的拔碎片小游戏后，客机 B 再反复打开同一肢体的拔片小游戏，B 看到的碎片位置甚至种类都与 A 不同；A 正常。

**根因**：Together 的主机 `ShrapnelMinigameSession` 按对象下标同步 `shrapnel_locations` 位置，但旧重写版让每个客户端按本机 `limb.shrapnel` 与 5 格尾部规则自行决定哪些对象可见、贴什么种类，并每帧用本机打开的可见列表回写 `limb.shrapnel` 与材质账本。只要主机会话曾因超过 5 片扩展过、或 A 已拔出过碎片，B 的本地下标/账本顺序就会与主机错位，且多余对象不会隐藏；B 本地回写还会冲掉主机 5 秒全量重发，A 则因早已按初始下标贴好图而正常。

**修复**：
- 主机在 `ShrapnelMinigameSession.Init` 时记录**会话下标 → 材质种类**的 `KindAt`；`TogetherBinding` 挂载 `FixedUpdate` 心跳，`ShardHub` 主机每帧由 `HostBridges.RefreshLayouts` 按 `shrapnel_locations[i].y < 34` 对账：以**下标升序**重建主机肢体材质账本，保持存活碎片原种类顺序，不再用尾部裁剪。
- v2 协议新增 `TagLayout = 3` 布局包（`TagIntent/TagSnapshot` 不变）：主机每 0.2 秒经 `TogetherGateway.SendLayout` 广播各下标材质种类（`0xFF` 表示无片/已拔出/超出）。客机存在 `ExtractLayoutBook` 中。
- `ExtractionTickHook` 在线时只按 `ExtractLayoutBook` 的下标套贴图（`ExtractionBases` 保留原始底图用于 Wood/回退），隐藏布局外或 `0xFF` 的对象，**不再回写** `limb.shrapnel` 或材质账本；在线数值由主机快照与布局包管理。`ExtractionStartHook` 已有布局时立即按布局套贴图并隐藏缺失；`ExtractionEndHook` 结束时清本地布局。单机逻辑不变。
- 结果：A、B 的位置都来自 Together 主机的同一批对象下标，贴图种类都来自同一份主机 `TagLayout`，B 反复打开同一肢体也不会再看到本地随机或旧账本造成的差异。

验证：清 `bin`/`obj` 重编 0 警告 0 错误；当版最终 DLL 54784 B，SHA256 `940CE317F15671FB415205C71DAECD39557A26F5D466F676C436AD195ABAB78F`（现行产物见顶部 1.0.2 节），已部署客机/专服并更新 dist。确认 Together 5.5.9 嵌套 `ShrapnelMinigameSession.FixedUpdate()` 存在。**尚未实机**，请按“A 先开、B 反复开同一肢体”（含 >5 片与 A 拔出若干片之后）复测。

## 代码审查与修复（2026-12-24，版本仍 1.0.0）

对重写第二稿全部 19 个源码文件做了全量代码审查，修复如下问题（细节见 CHANGE.md 顶部）：

- **满 15 片时客机踩玻璃丢伤害**：`ShardHub.Inject` 和主机 `ReceiveIntent` 原先在肢体已满时提前返回，而主机又抑制了远端肢体的 Together 玻璃 claim，导致满片肢体踩玻璃不再受到 barefoot 伤害。现改为客机满片仍下发 `GlassStep`，主机仍放行到 `ResolveGlassIntent` 执行一次原版伤害，只不再追加碎片；其它来源满片时仍直接结束。
- **GlassStep 请求归属校验**：主机现在要求 `GlassStep` 的目标肢体就是发送者自己的身体，防止客机借玻璃踩踏给其它玩家肢体造成伤害。
- **监听注册重试卡死**：拆分为 `OpenServerChannel` / `OpenClientChannel`，`ShardHub` 分别以 `_serverListening` / `_clientListening` 重试，避免某次只注册成功一半后在重试时触发重复注册异常、另一半永远装不上。
- **Together 桥接反射异常逃出 `Update`**：`TogetherBinding.TryWire` 的四个分组各自 try/catch，失败只告警，不再中断 `Plugin.Update` 与同一帧的 `ShardHub.Pump`。
- **主机广播异常**：`ShardHub.Publish` 捕获 `SendSnapshot` 异常，发送失败时不更新 `SentCount`，由巡扫重试。
- **哨兵 -1 防御**：`Publish` / `ReceiveSnapshot` / `ReceiveIntent` 遇到 `limb.shrapnel < 0` 的补丁哨兵状态时不广播、不覆盖、不处理；`LimbInventory.OverwriteFromHost(0)` 清掉空账本项。

仍保留的边界：主机信任客机上报的 `Bulb` / `Gunshot` / `LightGunshot` / `Needle` / `Stalactite`（20 距离 + 30 次/秒令牌桶，合法玩法可命中他人肢体）；客机本地预测的爆炸会向主机发会被白名单拒绝的 `OtherBlast` intent，爆炸碎片依赖主机端执行并用主机桥广播；拔片界面打开期间主机追加碎片会在客机临时被旧可见列表截回，待主机 5 秒全量重发修正。

修复后重新编译：**0 警告 0 错误**；最终 DLL 49664 B，SHA256 `EA6599DA4CE36C516881993912C4F72288CF5FE263D39AB57D8881F4CEF79566`，已更新 dist 并部署客机与专服。**尚未实机**。

## 验证边界

- 已完成：Release 编译 0 警告 0 错误；Mono.Cecil 核对程序集 `Embedded Shrapnel Overhaul 1.0.2.0`、`BepInPlugin` GUID `local.laisiruiwa.embeddedshrapneloverhaul` / 显示名 / 版本、三张内嵌 PNG 与源文件 SHA256 一致、9 个类级 `[HarmonyPatch]` 挂点、**只有 `TogetherGateway` 引用 Together/LiteNetLib 类型**、DLL 内不含旧 GUID 或旧频道；游戏方法与 Together 5.5.9 桥接目标逐一核对存在且参数名匹配。
- **与旧版 1.2.6 源码相似度自查**（旧源 `Embedded Shrapnel Overhaul (旧)\src`，新源 `src`，去掉注释与空白后统计）：
  - 全量规范化原始字符相似度 **4.3%**；单文件对旧版最高的原始相似度为 0.16（薄网关 `TogetherGateway` 因共用 Together API 调用形态为 0.52）。
  - token 5-gram Jaccard **0.149**（旧版 5-gram 被新版覆盖 26.7%，新版被旧版覆盖 25.1%）；8-gram Jaccard **0.089**；12-gram Jaccard **0.048**。剩余重合主要是游戏/Together 固定 API 名、关键字模板与 BepInEx/Harmony 特性写法。
  - 初稿（换名前的 v1 结构）同口径为全量原始 6.9%、5-gram Jaccard 0.298、旧 5-gram 覆盖 46.4%；第二稿已按语义分层重构并重命名多数私有类型与入口。
- **尚未在游戏内实测**。需验证：单机（不装 Together）加载与出片、踩玻璃 3–5 玻璃可累加、灯泡 2–4 玻璃、炮塔/枪地雷 4–5 金属、员工手枪 1–2 金属、注射器 1 金属、地雷/炸药/炮塔自毁/通用爆炸各档、普通钟乳石扣肌肉 ≥15 后 70% 出 1–2 片且无额外扣血、冰钟乳石不触发、拔出时新贴图显示及 6–15 片可拔、每肢 15 上限、联机两端一致、与旧 DLL 不共存。
