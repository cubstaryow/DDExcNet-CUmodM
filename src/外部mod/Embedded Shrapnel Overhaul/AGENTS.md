# Embedded Shrapnel Overhaul 1.0.2 维护说明（重写第二稿）

本目录 `E:\临时\Embedded Shrapnel Overhaul\` 是从零重写的版本（当前 **1.0.2**）；旧版 1.2.6 在 `E:\临时\Embedded Shrapnel Overhaul (旧)\`，仅作行为参考，不要从中复制代码回来。第二稿为降低与旧版结构的相似度，已整体改成 Model / Hooks / Net 分层并重命名大部分类型与入口（第一稿源码备份在 `E:\临时\临时文件\_eso_rewrite_v1_src_backup`）。工作区与 GitHub 仓库 `src/外部mod/Embedded Shrapnel Overhaul` 已同步（2026-12-28：重写版 1.0.2 替换旧 1.2.6）。

## 身份（全新，不可与旧版混用）

- 插件显示名：`Embedded Shrapnel Overhaul`
- GUID：`local.laisiruiwa.embeddedshrapneloverhaul`
- 程序集 / DLL：`Embedded Shrapnel Overhaul`（`Embedded Shrapnel Overhaul.dll`）
- 版本：**1.0.2**（Assembly / File 1.0.2.0）
- 网络频道：`embeddedshrapneloverhaul.shard.sync.v2`
- 旧版 GUID `local.casualtiesunknown.randomshrapnelpieces`、旧频道 `shrapnelvariants.shard.sync.v1` 一律不复用；程序集/DLL 名虽与显示名一致，GUID/频道/文件均与旧版不同；游戏内必须没有旧 `破片大修-Embedded Shrapnel Overhaul.dll`。

## 文件入口（第二稿）

- `src/Entry.cs`：`ShardOverhaulPlugin`（`[BepInPlugin(ModGuid, ModTitle, ModVersion)]`、`[BepInDependency("CasualtiesMP", SoftDependency)]`）。`Awake` 读取 `Config.Bind("General","DebugLog",true,...)` → `VerboseLog`，用 `EmbeddedImage.Decode` 加载三张内嵌贴图到 `MetalShardSprite` / `GlassShardSprite` / `StalactiteShardSprite`；`new Harmony(ModGuid)` + `PatchAll(Assembly)` + `TogetherBinding.Install(patchSet)`；`Update` 驱动 `TogetherBinding.Maintain()` 与 `ShardHub.Pump()`。日志前缀 `[ESO]`。
- `src/Model/Materials.cs`：`MaterialKind`（Wood0/Glass1/Metal2/Stalactite3）、`DamageCause`（GlassStep1/Bulb2/Gunshot3/MineBlast4/DynamiteBlast5/TurretBlast6/OtherBlast7/Needle8/LightGunshot9/Stalactite10）、`MaterialOdds`、`ShardRule`（DrawCount/DrawKind）、`CauseTable`（固定表 + `GuestMayReport`）。
- `src/Model/LimbInventory.cs`：`MaxShards = 15`；`Dictionary<Limb,List<MaterialKind>> Stacks`；`Normalize`（对齐 limb.shrapnel、缺项补 Metal、负值哨兵放过）、`AddRoll`（按 ShardRule 抽数量并累加，不超上限）、`ShrinkTo`、`ReplaceKinds`、`KindsCount`、`OverwriteFromHost`、`ReadKinds`（只读视图）、`PickSprite`、`DropDead`。
- `src/Model/EmbeddedImage.cs`：`EmbeddedImage.Decode(resourceName, spriteName)`，把 csproj 内嵌 PNG 解码成 Texture2D + Sprite。
- `src/Hooks/SentinelSlot.cs`：`Limb` 单槽 -1 哨兵（`Park` / `Unpark(out Limb, out int written, out int saved)` / `Restore`）。
- `src/Hooks/LimbBaseline.cs`：`LimbBaseline` 多肢体基线（`Capture` / `RestoreGrown` / `RestoreChanged` / `RestoreAll`）。
- `src/Hooks/LimbSentinelBatch.cs`：`LimbSentinelBatch` 批量置 -1（`Arm` / `ReleaseWritten` 返回 `List<LimbWrite>` / `RestoreAll`）。
- `src/Hooks/GlassFootstepHook.cs`：`[HarmonyPatch(typeof(GroundGlass), "OnCollisionEnter2D")]`，`Before` 快照目标 Body 各肢体 `shrapnel`/`pain`，`After` 仅本地 Body 且非假肢、`pain` 升高的肢体还原旧值后 `ShardHub.Inject(GlassStep)`。`Undo` 恢复。
- `src/Hooks/BulbBurstHook.cs`：`[HarmonyPatch(typeof(CustomItemBehaviour), nameof(CustomItemBehaviour.Update))]`，只对 `lightbulb` 用 `SentinelSlot`，写入发生则 `Inject(Bulb)`。
- `src/Hooks/NeedleHook.cs`：`[HarmonyPatch(typeof(SyringeMinigame), nameof(SyringeMinigame.Update))]`，反射字段 `limb`，写入不是 -1 则 `Inject(Needle)`。
- `src/Hooks/GunHitHook.cs`：`[HarmonyPatch(typeof(TurretScript), nameof(TurretScript.Shoot))]`，`CollectReachable` 复刻 `Physics2D.RaycastAll` 取最近/头肢体，`LimbSentinelBatch` 暂存；`After` 还原写入后按 `written <= 2 ? LightGunshot : Gunshot` 注入；联机客机且 `TogetherBinding.BulletBridgeReady` 时跳过本地注入（由 Together 主机桥负责，避免双倍）。
- `src/Hooks/BlastHook.cs`：`[HarmonyPatch(typeof(WorldGeneration), nameof(WorldGeneration.CreateExplosion))]`，`Before` 记来源并 `LimbBaseline.Capture` 所有玩家肢体，`After` 用 `RestoreGrown` 取得本次升高的肢体并注入对应爆炸档。`ReadCallStack` / `ClassifyFrame` 分类：`TrapClaim.ConsumeMine`、`MineScript.Update|OnDestroy` → MineBlast；`CustomItemBehaviour.DynamiteExplode` → DynamiteBlast；`TurretScript.Update` → TurretBlast；其余 OtherBlast。`CauseLookup` 缓存每 `ExplosionParams` 的来源，`CauseOrder` 是 FIFO，容量 256，只淘汰最旧；`CauseOf(param)` 给 Together 主机桥用。
- `src/Hooks/IcicleHook.cs`：`[HarmonyPatch(typeof(DamagingCrate), "OnCollisionEnter2D")]`，仅 `BuildingEntity.id == "stalactite"`（普通钟乳石，冰 `icestalactite` 不触发）；`Before` 记肢体与 `muscleHealth`；`After` 仅当 `_muscleBefore - limb.muscleHealth >= 15f` 且 `UnityEngine.Random.value < 0.7f` 时 `Inject(Stalactite)`；不改原伤害。
- `src/Hooks/ExtractionView.cs`：`ShardPieceView`、`ExtractionViewBook`、`ExtractLayoutBook`（每肢体主机布局：下标→材质种类，`NoPiece=255`）、`ExtractionBases`（每个碎片对象的原始底图）、`ExtractionStartHook`（`[HarmonyPatch(typeof(ShrapnelMinigame), "Start")]`，GrowPool 克隆超过原版 5 个的对象，联机始终到 15 并扩展 `client_shrapnel_owners`；按本机初始 wanted 设布局只作无布局包时的首帧回退，收到主机 `TagLayout` 后按主机下标套贴图；`HideOutsideLayout` 只隐藏 `i >= layout.Length` 的多余克隆对象，布局内的已拔出片不再由本模组写 `y=9000`；布局字节 `0..3`=存活、`4..7`=已拔出保留材质、`255`=无槽位，由 `ExtractLayoutBook.TryKind` 解码）、`ExtractionTickHook`（在线：只按 `ExtractLayoutBook` 套贴图与统计 `y＜34` 的视图，只隐藏布局外对象，**不回写** `limb.shrapnel` 或账本；单机：保留 `y＜35` 计数与 `ReplaceKinds`/`ShardLedger` 逻辑）、`ExtractionEndHook`（`MinigameBase.EndMinigame` 前缀清 `ExtractionViewBook` 与 `ExtractLayoutBook`）。
- `src/Hooks/Recovery.cs`：`LimbScan.Fill`（玩家肢体去重收集）；`PendingRestore.RecoverAll()`（每帧调各 hook `Undo` 与 `TogetherBinding.RecoverBridges()`）。
- `src/Net/ShardHub.cs`：纯逻辑主机权威层，不引用 Together/LiteNetLib 类型。`WireChannel="embeddedshrapneloverhaul.shard.sync.v2"`、`TagIntent=1`、`TagSnapshot=2`、`TagLayout=3`；`TransportAvailable`（CasualtiesMP 在 Chainloader 插件表）、`InSession = TransportAvailable && (TogetherGateway.Query() & LinkRole.Alive) != 0`、`ActiveHost`、`ActiveGuest`；`Inject`（满片时客机 `GlassStep` 仍发 intent，主机 `ReceiveIntent` 对 `GlassStep` 放行到 `ResolveGlassIntent`，GlassStep 还校验 `limb.body == sender`；哨兵 -1 不处理）、`Publish`（`SendSnapshot` 异常捕获，发送成功才更新 `SentCount`）、`ReceiveSnapshot`、`ReceiveLayout`（存 `ExtractLayoutBook`）、`ResolveGlassIntent`、`SpendToken`（30 次/秒令牌桶）、`Pump`（恢复、清理、分开注册 server/client 监听、主机 `HostBridges.RefreshLayouts` + `PushAll` 每 5 秒 + `ScanAllBodies`/`SpreadLayouts` 每 0.2 秒 + `Cleanup` 每 5 秒）。
- `src/Net/TogetherGateway.cs`：**唯一**允许出现 Together / LiteNetLib 类型的文件。`LinkRole` 位枚举（Offline0/Alive1/Host2/Guest4）与 `Query()` 是角色判断唯一入口；`OpenServerChannel` / `OpenClientChannel` 分别注册服务端与客端接收器（由 `ShardHub` 的 `_serverListening` / `_clientListening` 分开重试，避免重复注册）；`SendIntent` / `SendSnapshot` / `SendLayout`（广播 `TagLayout` 布局包）、`ForEachBody`、`AppendPlayerLimbs`、`GrowClientOwnerList`。`OnHostSnapshot` 解析 `TagLayout` 与 `TagSnapshot`。所有入口标 `[MethodImpl(MethodImplOptions.NoInlining)]`，只在 `TransportAvailable` 为真后调用。
- `src/Net/HostBridges.cs`：Together 主机写入点回调（不引用 Together 类型）：`BoomBefore/After`（爆炸 claim → `BlastHook.CauseOf`）、`GlassBefore/After`（远端 limb 且非 `_glassAllowed` 时返回 false 抑制 claim；`ApplyGlassOnce` 设 `_glassAllowed=true` 调一次原 `ApplyGlassLimb`）、`BulletBefore/After`（PvP `use_pvp_damage_model` 且写入 ≤ 旧值时不叠加；`written <= 2 ? LightGunshot : Gunshot`）、`SyringeBefore/After`（`LimbBaseline` 还原 Together 的 `Max(shrapnel,1)` 写值，保留 pain/音效）、`SessionInitBefore`（`Priority.First`，扩 `shrapnel_locations` 到 `min(shrapnel,15)` 并建立 `SessionSeat` 下标→种类映射 `KindAt`）、`SessionFixedAfter`（`ShrapnelMinigameSession.FixedUpdate` postfix 心跳）、`RefreshLayouts(now)`（按主机 `shrapnel_locations[i].y＜34` 更新主机账本并按升序生成布局字节，1 秒无心跳淘汰；`ActiveLayoutLimbs` 供广播）、`HasActiveLayout`（ShardHub 活跃会话时跳过 `ShrinkTo`）。
- `src/Net/TogetherBinding.cs`：反射查找并手动挂载。`Install(patchSet)`、`Maintain()`（每 5 秒重试，四组分别 try/catch）；`WireClaimGroup`（TrapClaim.ApplyBoomLimb / ApplyGlassLimb）、`WireGunGroup`（TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb）、`WireNeedleGroup`（MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle）、`WireSessionGroup`（嵌套 `MinigameMPManager+ShrapnelMinigameSession.Init` 前缀 + `FixedUpdate` 后置）；标志 `BulletBridgeReady` / `BoomBridgeReady` / `GlassBridgeReady` / `SyringeBridgeReady` / `SessionBridgeReady` / `SessionTickBridgeReady`。`ApplyGlassOnce` / `InvokeApplyGlass` / `RecoverBridges`。
- `Resources/Embedded/`：三张 26×138 RGBA PNG（metalSplinter.png 1396 B＝`贴图\金属碎片v2.png`、glassSplinter.png 1447 B＝`贴图\玻璃碎片v2.png`、stalactiteSplinter.png 1769 B），csproj 以逻辑名 `eso.metal.png`、`eso.glass.png`、`eso.stalactite.png` 内嵌。
- `贴图/`：原件副本与说明（不参与构建）。
- `src/EmbeddedShrapnelOverhaul.csproj`、`README.md`、`CHANGE.md`。

## 不变量

1. 分布数值（不可改）：GroundGlass 3–5 玻璃；Lightbulb 2–4 玻璃；Bullet 4–5 金属；SmallBullet 1–2 金属；MineExplosion 4–5 金属 .6/木 .2/玻璃 .2；DynamiteExplosion 4–5 木；TurretExplosion 4–5 金属 .8/木 .1/玻璃 .1；GenericExplosion 4–5 木/金属/玻璃各 1/3；Syringe 1 金属；Stalactite 1–2 钟乳石。每肢上限 15。
2. 钟乳石只认 `BuildingEntity.id == "stalactite"`；`beforeMuscle - afterMuscle >= 15` 才进入 70% 判定；不额外扣生命。
3. 客机来源白名单只含 GlassStep / Bulb / Gunshot / LightGunshot / Needle / Stalactite；爆炸由主机自己判定。客机永不本地随机。
4. 软依赖隔离：除 `TogetherGateway.cs` 外任何类型（含类级 `[HarmonyPatch]`）不得引用 Together / LiteNetLib 类型或 `typeof` 它们；未装 Together 时单机可用。
5. 游戏挂点方法/参数名保持：`GroundGlass.OnCollisionEnter2D(Collision2D)`、`CustomItemBehaviour.Update()`、`TurretScript.Shoot(FireInfo)`、`SyringeMinigame.Update(List<RaycastResult>)`、`WorldGeneration.CreateExplosion(ExplosionParams)`、`DamagingCrate.OnCollisionEnter2D(Collision2D)`、`ShrapnelMinigame.Start/Update`、`MinigameBase.EndMinigame`。
6. Together 主机桥接目标：`TrapClaim.ApplyBoomLimb(Limb,ExplosionParams,bool)`、`TrapClaim.ApplyGlassLimb(Limb)`、`TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb(Limb,bool)`、`MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle()`、`MinigameMPManager+ShrapnelMinigameSession.Init`。
7. `bin/`、`obj/` 是生成物，不交付、不复制进 dist。
8. **联机布局内下标的位置由 Together 的 `shrapnel_locations` 包控制**：在线不要每帧把 `0xFF`/已拔出片压到 `y=9000`——会与 0.065 秒的位置包互搏，触发 Together 的 `last_packet_was_a_change` 让拔片音效不停，并可能让迟到客机本地计数为 0 直接关掉小游戏。只隐藏 `i >= layout.Length` 的多余克隆片（`HideOutsideLayout`）。

## 构建与检查

```powershell
dotnet build "E:\临时\Embedded Shrapnel Overhaul\src\EmbeddedShrapnelOverhaul.csproj" -c Release --nologo -m:1 -nodeReuse:false
```

- 产物 `src\bin\Release\netstandard2.1\Embedded Shrapnel Overhaul.dll`，复制到 `dist\Embedded Shrapnel Overhaul\Embedded Shrapnel Overhaul.dll` 并部署到客机/专服 `BepInEx\plugins\Embedded Shrapnel Overhaul.dll`。
- 改完清 `bin`/`obj` 重编，必须 0 警告 0 错误；用 Mono.Cecil 核对程序集/版本/`BepInPlugin`、三张 PNG 内嵌哈希、9 个挂点、只有 `TogetherGateway` 引用 Together/LiteNetLib 类型、DLL 不含旧 GUID/旧频道。
- 现行 1.0.2 最终 DLL（玻璃/金属 v2 贴图 + 拔片显示/音效修复）：55296 B，SHA256 `CF8599522614C12598187B8884CE06D3E567158F3715086CF34D26FDDC137511`；Together 5.5.9 嵌套 `ShrapnelMinigameSession.FixedUpdate()` 已由 Cecil 核对存在。此前 1.0.1 55296 B / `631A1E15…`、1.0.0 修复版 54784 B / `940CE317…` 已被替代。
- 源码相似度（相对旧版 1.2.6）当前自查：全量规范化原始字符相似度 4.3%；token 5-gram Jaccard 0.149（旧覆盖 26.7% / 新覆盖 25.1%）；8-gram Jaccard 0.089；12-gram 0.048；单文件最高原始 0.16（`TogetherGateway.cs` 0.52 因共用 Together API）。以后改动不要回退成旧版结构/命名。
- 实机验收项见 `README.md`；当前 1.0.2 修复待梦角实机复测。
