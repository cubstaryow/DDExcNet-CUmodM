# Embedded Shrapnel Overhaul 维护说明

独立外部模组：重置自旧 `更多破片-ShrapnelVariants.dll` 并补多人同步。显示名 / 程序集名 `Embedded Shrapnel Overhaul`（原名 `ShrapnelVariants`）；GUID `local.casualtiesunknown.randomshrapnelpieces` 与网络频道保持不变；版本 **1.2.6**。**Together 是真正的软依赖**：除 `TogetherBridge.cs` 外任何文件都不得出现 Together / LiteNetLib 的类型（类级 `[HarmonyPatch]` 也不得 `typeof` Together 类型）；桥方法必须标 `[MethodImpl(MethodImplOptions.NoInlining)]` 且只在 `ShrapnelNetwork.Available` 为真后调用。

## 文件入口

- `ShrapnelVariants.cs`：核心数据。
  - `Plugin`：加载内嵌 `metalSplinter.png` / `glassSplinter.png` / `stalactiteSplinter.png`，`new Harmony(Guid).PatchAll(typeof(Plugin).Assembly)` 后调 `TogetherShrapnelPatches.Install(harmony)`，`Update()` 驱动 `ShrapnelNetwork.Tick()`。BepInEx 配置 `General.DebugLog`（默认 true）控制 `[Embedded Shrapnel Overhaul]` 日志。
  - `ShrapnelProfile` / `ShrapnelProfiles`：各来源数量/材质分布（1.2.6：MineExplosion 4–5 金属 .6/木 .2/玻璃 .2；TurretExplosion 4–5 金属 .8/木 .1/玻璃 .1；GenericExplosion 4–5 木/金属/玻璃各 1/3；新增 Stalactite 1–2 钟乳石 1f）。
  - `ShrapnelState`：上限常量 `MaxShrapnel = 15`；按 `Limb` 记录材质列表；`Reconcile`（钳 0..15、把材质列表对齐 `limb.shrapnel`、缺项补金属、-1 哨兵值不动）、`ApplyProfile`（只加 `min(15, before + roll)`，材质只加实际增量）、`TrimToCount`、`GetVisuals`（只读不写，返回副本，参数钳 0..15）、`SetRemote`（钳 0..15）、`ResolveSprite`（金属/玻璃/钟乳石换内嵌贴图、木保留原版）、`PruneStale`（清已销毁肢体）。已无 `ChooseFallbackCategory` 随机回填。
  - `ShrapnelSessionInitPatch`：**不再有类级 `[HarmonyPatch]`**；由 `TogetherShrapnelPatches.Install` 在 Together 存在时反射找到 `MinigameMPManager.ShrapnelMinigameSession.Init` 并手动 `harmony.Patch`，`Prefix(object __instance)` 经 `PropertyInfo`/`FieldInfo` 取 `limb` / `shrapnel_locations`；主机侧在 `Init` 算 `5 - shrapnel` 前把位置扩到 `min(shrapnel, 15)`。
  - `ShrapnelMinigameStartPatch` / `ShrapnelMinigameUpdatePatch`：`ShrapnelMinigame.Start`/`Update` 的普通 Postfix。联机时对象和 `client_shrapnel_owners` 总是预备 15 个（`TogetherBridge.ExtendShrapnelSessionOwners`）；可见对象/贴图/`SessionVisuals` 保持原版顺序：≤5 片可见尾部 `[5-n, 5)`，>5 片可见 `[0, n)`，其余 y 置 9000。按种类套贴图（假肢保留原版 `shrapnelprosthesis`；木保留原版）。联机 `Update` 按主机同一阈值 `y < 34f` 计剩余片并写回 `limb.shrapnel`，单机保持 `< 35f`。
  - `ShrapnelMinigameEndPatch`：`MinigameBase.EndMinigame` 的 `[HarmonyPrefix]`，小游戏结束即移除该 `ShrapnelMinigame` 的 `SessionVisuals`；`PruneStale` 再按当前小游戏兜底。
- `ShrapnelPatches.cs`：1.2.1 起的**现代 HarmonyX 补丁**（无 IL 转译器）。
  - `GroundGlassPatch`：`[HarmonyPriority(Priority.First)] [HarmonyPrefix]` 快照（记录各 Limb 的 `shrapnel`/`pain`）+ `[HarmonyPostfix]` 调整。Together 5.5.9 自己的 GroundGlass 多人前缀或单机原版照常运行；后置只对本地 Body 中 `pain` 确实升高的非假肢 Limb 还原旧 `shrapnel` 再 `Gain(limb, GroundGlass)`。`GroundGlassPatch.RecoverPending` 兜底还原。
  - `CustomItemBehaviourUpdatePatch`：`CustomItemBehaviour.Update` Prefix/Postfix，仅 `lightbulb`（哨兵 -1 检测爆裂 → `Gain(Lightbulb)`）。
  - `TurretShootPatch`：`TurretScript.Shoot`（静态）Prefix 只用与 Shoot 相同的 `Physics2D.RaycastAll` 找出本次可能命中的最近肢体（`forceHead` 取头）并哨兵为 -1；Postfix 还原后按原版写下的数量选 profile：≤2 → `Gain(SmallBullet)`（1–2 金属），≥3 → `Gain(Bullet)`（4–5 金属）；联机客机仅在 `TogetherShrapnelPatches.BulletInstalled` 时跳过本地 Gain（Together claim 由主机 `Stolen_ShootApplyDamageLimb` 桥处理）。
  - `SyringeMinigamePatch`：`SyringeMinigame.Update` Prefix/Postfix，经 `AccessTools.Field(typeof(SyringeMinigame), "limb")` 取目标 → 事故后 `Gain(Syringe)`。
  - `WorldGenerationCreateExplosionPatch`：`WorldGeneration.CreateExplosion`（静态）Prefix 快照；只有单机 / 主机才 `ResolveExplosionSource`（StackTrace）并登记 `ExplosionParams → ShardSource`（`Sources` 为普通字典 + FIFO `SourcesOrder`，上限 256，超出只丢最旧，不整表 Clear；`SourceFor(param)` 供 Together 桥复用）；Postfix 只认 `now > prev` 的肢体，还原后按来源 `Gain`（`TrapClaim.ConsumeMine` → 地雷）。
- `StalactiteHitPatch`：`[HarmonyPatch(typeof(DamagingCrate), "OnCollisionEnter2D")]` Prefix/Postfix。只识别同一物件 `BuildingEntity.id == "stalactite"`（普通钟乳石；冰 `icestalactite` 不触发）。Prefix 记下原方法将命中的肢体（`Body.LimbFromObject(collision.gameObject, collision.GetContact(0).point)`）及 `muscleHealth`；Postfix 算本次肌肉健康度实际扣除量 `musleLoss = beforeMuscle - afterMuscle`，**必须 `musleLoss >= 15f`（扣除 15 点以上）**才继续；然后以 `UnityEngine.Random.value < 0.7f` 判 70%，成功则 `ShrapnelNetwork.Gain(limb, ShardSource.Stalactite)`（1–2 片钟乳石破片）。不改原伤害、不额外扣血。
  - `ShardPatchRecover`：每帧由 `Tick` 调用，还原未配对前缀留下的哨兵值。
  - `ShardPatchUtil.CollectLimbs`：收集 `ScavPlayer.AllPlayers` 与本地 `PlayerCamera.main.body` 的所有肢体。
- `ShrapnelNetwork.cs`：纯逻辑多人层（不引用 Together / LiteNetLib 类型）：`Gain`、频道 `shrapnelvariants.shard.sync.v1`、消息 1=请求 / 2=状态；`HandleRequest`（来源白名单 GroundGlass/Lightbulb/Bullet/SmallBullet/Syringe/Stalactite、发送者与目标肢体 ≤20、30 次/秒令牌桶、当前 <15）、`HandleState`（钳 ≤15、过滤非法材质，`Stalactite = 3` 合法）、`BroadcastState`、`Tick` 注册（经桥）、每 5 秒 `FullSync` 重发所有带片肢体、0.2 秒 `SweepPlayers` 巡扫、每 5 秒 `PruneStale` 清 `LastBroadcast` / 预算 / 状态 / 会话。
- `TogetherBridge.cs`：**唯一**出现 Together / LiteNetLib 类型的文件，全部方法标 `[MethodImpl(MethodImplOptions.NoInlining)]`，只在 `Available` 为真后调用：`IsRunning/IsServer/IsClient`、注册收发器、`SendRequest/SendState`、`ForEachPlayerBody`、`CollectPlayerLimbs`、`ExtendShrapnelSessionOwners`、消息读取与转发到 `ShrapnelNetwork`。
- `ShrapnelTogetherPatches.cs`：仅当 `ShrapnelNetwork.Available` 时 `Install`；类型按名字查找（`AccessTools.TypeByName` + 程序集扫描）并手动 `Harmony.Patch`，分成 `BulletInstalled` / `BoomInstalled` / `GlassInstalled` / `BrokeInstalled` / `SessionInitInstalled`：`Stolen_ShootApplyDamageLimb`（炮塔/枪地雷/PvP 枪击，带 `use_pvp_damage_model` 语义）、`ApplyBoomLimb`（爆炸 claim）、`ApplyGlassLimb`（踩玻璃 claim，远端肢体抑制后由 `HandleGroundGlass` 调 `AllowApplyOnce` 跑一次原版伤害）、`MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle`（注射器断针：快照/还原 Together 的 `Math.Max(shrapnel,1)`，保留 `pain += 20`，`SyringeBrokePatch`）、`ShrapnelMinigameSession.Init`（`ShrapnelSessionInitPatch`）。`RecoverPending` 由 `ShardPatchRecover` 调用。
- `Resources/Embedded/`：内嵌的金属（`metalSplinter.png`，1071 B）、玻璃（`glassSplinter.png`，1515 B）与钟乳石（`stalactiteSplinter.png`，1769 B，1.2.6 起取自 `贴图\钟乳石破片.png`）碎片贴图，都是 26×138 RGBA 8-bit 标准 PNG（块名 IHDR/IDAT/IEND、CRC 正常，可直接用图片查看器看，也可编辑后原样重嵌）；游戏原版破片贴图 `shrapnelPiece`（26×138）以及新旧贴图副本在 `E:\临时\Embedded Shrapnel Overhaul\贴图\`。
- `Embedded Shrapnel Overhaul.csproj`、[README.md](README.md)、[CHANGE.md](CHANGE.md)。

## 不变量

1. 分布的数值与材质概率（GroundGlass 3–5 玻璃；Lightbulb 2–4 玻璃；Bullet 4–5 金属；SmallBullet 1–2 金属；MineExplosion 4–5 金属 .6/木 .2/玻璃 .2；DynamiteExplosion 4–5 木；TurretExplosion 4–5 金属 .8/木 .1/玻璃 .1；GenericExplosion 4–5 三材质各 1/3；Syringe 1 金属；Stalactite 1–2 钟乳石，只在普通钟乳石命中实际扣除 ≥15 点肌肉健康度后，再过 70% 概率判定）；**每肢体上限 `ShrapnelState.MaxShrapnel = 15`**，达到后不再累加。
2. 碎片累加（`limb.shrapnel += num`）；木材质保留原版碎片贴图，金属/玻璃/钟乳石替换成内嵌贴图。钟乳石破片只在普通 `stalactite` 的命中实际扣除了 ≥15 点 `muscleHealth` 后，按 70% 概率给出 1–2 片，不额外扣任何生命值。
3. 现代补丁的原方法挂点、参数名须与原方法一致（`GroundGlass.OnCollisionEnter2D(Collision2D collision)`、`CustomItemBehaviour.Update()`、`TurretScript.Shoot(FireInfo info)`、`SyringeMinigame.Update(List<RaycastResult> uiCasts)`、`WorldGeneration.CreateExplosion(ExplosionParams param)`、`DamagingCrate.OnCollisionEnter2D(Collision2D collision)`）。
4. `ShrapnelNetwork` 的频道名、消息字节、枚举 `ShardSource` 的值保持稳定（1.2.2 追加 `SmallBullet = 9`、1.2.6 追加 `Stalactite = 10`，旧值未改）；`ShrapnelVisualCategory` 1.2.6 追加 `Stalactite = 3`，旧值 Wood0/Glass1/Metal2 未改；客机白名单与状态过滤需同步接受新值。
5. `bin/`、`obj/` 为生成物，不提交。

## 构建

仓库根目录下：

```powershell
dotnet build "src\外部mod\Embedded Shrapnel Overhaul\Embedded Shrapnel Overhaul.csproj" -c Release --nologo -m:1 -nodeReuse:false -p:GameDir="E:\Steam\steamapps\common\Casualties Unknown" -p:DeployOnBuild=false
```

工作区副本 `E:\临时\Embedded Shrapnel Overhaul\src\Embedded Shrapnel Overhaul.csproj` 用自己的绝对路径引用（额外含 UI/ImageConversion 等引用），同样可独立编译。

## 检查要点

改完清 `bin`/`obj` 全量重编，Release 0 警告 0 错误；产物含三个 PNG 图像块与 `metalSplinter.png` / `glassSplinter.png` / `stalactiteSplinter.png` 资源名。游戏内重点看日志 `patched:` 是否列出上面现代挂点（含 `DamagingCrate.OnCollisionEnter2D`）+ `MinigameBase.EndMinigame`，以及 `Together.TrapClaim.ApplyBoomLimb`、`Together.TrapClaim.ApplyGlassLimb`、`Together.TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb`、`Together.MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle`、`Together.MinigameMPManager+ShrapnelMinigameSession.Init`；再验无 Together 单机加载、踩玻璃只出玻璃且能累加、各爆炸来源分布、普通钟乳石命中且肌肉扣除 ≥15 点才进 70% 判定留 1–2 片钟乳石破片且不额外扣血、扣除 <15 点或冰钟乳石不触发、拔出（含 6–15 片与新贴图）、15 上限、联机两端同步。中文字符的 C# 文件只能经 Python 读写；当前 `.cs` 为纯英文标识与注释。
