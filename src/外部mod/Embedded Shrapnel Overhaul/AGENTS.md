# Embedded Shrapnel Overhaul 维护说明

独立外部模组：重置自旧 `更多破片-ShrapnelVariants.dll` 并补多人同步。显示名 / 程序集名 `Embedded Shrapnel Overhaul`（原名 `ShrapnelVariants`）；GUID `local.casualtiesunknown.randomshrapnelpieces` 与网络频道保持不变；版本 **1.2.4**。

## 文件入口

- `ShrapnelVariants.cs`：核心数据。
  - `Plugin`：加载内嵌 `metalSplinter.png` / `glassSplinter.png`，`new Harmony(Guid).PatchAll(typeof(Plugin).Assembly)` 后调 `TogetherShrapnelPatches.Install(harmony)`，`Update()` 驱动 `ShrapnelNetwork.Tick()`。BepInEx 配置 `General.DebugLog`（默认 true）控制 `[Embedded Shrapnel Overhaul]` 日志。
  - `ShrapnelProfile` / `ShrapnelProfiles`：各来源数量/材质分布。
  - `ShrapnelState`：按 `Limb` 记录材质列表；`Reconcile`（把材质列表对齐 `limb.shrapnel`，缺项补金属）、`ApplyProfile`（先 Reconcile 再累加）、`TrimToCount`、`GetVisuals`、`SetRemote`、`ResolveSprite`（金属/玻璃换内嵌贴图、木保留原版）。已无 `ChooseFallbackCategory` 随机回填。
  - `ShrapnelSessionInitPatch`：`MinigameMPManager.ShrapnelMinigameSession.Init` 的 `[HarmonyPriority(Priority.First)]` Prefix；主机侧在 `Init` 算 `5 - shrapnel` 前把 `shrapnel_locations` 扩到 `limb.shrapnel`（>5 片拔片同步的关键）。
  - `ShrapnelMinigameStartPatch` / `ShrapnelMinigameUpdatePatch`：`ShrapnelMinigame.Start`/`Update` 的普通 Postfix，按种类套贴图并在 >5 时克隆碎片对象。
- `ShrapnelPatches.cs`：1.2.1 起的**现代 HarmonyX 补丁**（无 IL 转译器）。
  - `GroundGlassPatch`：`[HarmonyPriority(Priority.First)] [HarmonyPrefix]` 快照（记录各 Limb 的 `shrapnel`/`pain`）+ `[HarmonyPostfix]` 调整。Together 5.5.9 自己的 GroundGlass 多人前缀或单机原版照常运行；后置只对本地 Body 中 `pain` 确实升高的非假肢 Limb 还原旧 `shrapnel` 再 `Gain(limb, GroundGlass)`。`GroundGlassPatch.RecoverPending` 兜底还原。
  - `CustomItemBehaviourUpdatePatch`：`CustomItemBehaviour.Update` Prefix/Postfix，仅 `lightbulb`（哨兵 -1 检测爆裂 → `Gain(Lightbulb)`）。
  - `TurretShootPatch`：`TurretScript.Shoot`（静态）Prefix/Postfix 哨兵 → 命中肢体还原后按原版写下的数量选 profile：≤2 → `Gain(SmallBullet)`（1–2 金属），≥3 → `Gain(Bullet)`（4–5 金属）；联机客机跳过（Together claim 由主机 `Stolen_ShootApplyDamageLimb` 桥处理，避免叠加）。
  - `SyringeMinigamePatch`：`SyringeMinigame.Update` Prefix/Postfix，经 `AccessTools.Field(typeof(SyringeMinigame), "limb")` 取目标 → 事故后 `Gain(Syringe)`。
  - `WorldGenerationCreateExplosionPatch`：`WorldGeneration.CreateExplosion`（静态）Prefix 快照并登记 `ExplosionParams → ShardSource`（`SourceFor(param)` 供 Together 桥复用）/ Postfix 比较；变值肢体还原后按调用栈判来源 `Gain`（新增 `TrapClaim.ConsumeMine` → 地雷）。
  - `ShardPatchRecover`：每帧由 `Tick` 调用，还原未配对前缀留下的哨兵值。
  - `ShardPatchUtil.CollectLimbs`：收集 `ScavPlayer.AllPlayers` 与本地 `PlayerCamera.main.body` 的所有肢体。
- `ShrapnelNetwork.cs`：多人桥（`Gain`、频道 `shrapnelvariants.shard.sync.v1`、消息 1=请求 / 2=状态、主机广播、`Tick` 注册与巡扫）。
- `ShrapnelTogetherPatches.cs`：主机侧 Together 5.5.9 桥（`AccessTools.TypeByName("Together.TrapClaim")` + `Harmony.Patch`）：`Stolen_ShootApplyDamageLimb`（炮塔/枪地雷/PvP 枪击）、`ApplyBoomLimb`（爆炸 claim）、`ApplyGlassLimb`（踩玻璃 claim，远端肢体抑制后由 `HandleGroundGlass` 调 `AllowApplyOnce` 跑一次原版伤害）、`MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle`（注射器断针：快照/还原 Together 的 `Math.Max(shrapnel,1)` 写值，保留 `pain += 20`，`SyringeBrokePatch`）。`RecoverPending` 由 `ShardPatchRecover` 调用。
- `Resources/Embedded/`：内嵌的金属（`metalSplinter.png`，1071 B）与玻璃（`glassSplinter.png`，1515 B）碎片贴图。1.2.4 起是梦角新做的两张，26×138 RGBA 8-bit 标准 PNG（块名 IHDR/IDAT/IEND、CRC 正常，可直接用图片查看器看，也可编辑后原样重嵌）；游戏原版破片贴图 `shrapnelPiece`（26×138）以及新旧贴图副本在 `E:\临时\Embedded Shrapnel Overhaul\贴图\`。
- `Embedded Shrapnel Overhaul.csproj`、[README.md](README.md)、[CHANGE.md](CHANGE.md)。

## 不变量

1. 分布的数值与材质概率（GroundGlass 3–5 玻璃；Lightbulb 2–4 玻璃；Bullet 4–5 金属；SmallBullet 1–2 金属；MineExplosion 4–5 金属 .8/木 .2；DynamiteExplosion 4–5 木；TurretExplosion 4–5 金属 .9/木 .1；GenericExplosion 4–5 三材质各 1/3；Syringe 1 金属）。
2. 碎片累加（`limb.shrapnel += num`）；木材质保留原版碎片贴图，仅金属/玻璃替换成内嵌贴图。
3. 现代补丁的原方法挂点、参数名须与原方法一致（`GroundGlass.OnCollisionEnter2D(Collision2D collision)`、`CustomItemBehaviour.Update()`、`TurretScript.Shoot(FireInfo info)`、`SyringeMinigame.Update(List<RaycastResult> uiCasts)`、`WorldGeneration.CreateExplosion(ExplosionParams param)`）。
4. `ShrapnelNetwork` 的频道名、消息字节、枚举 `ShardSource` 的值保持稳定（1.2.2 仅追加 `SmallBullet = 9`，旧值未改）。
5. `bin/`、`obj/` 为生成物，不提交。

## 构建

仓库根目录下：

```powershell
dotnet build "src\外部mod\Embedded Shrapnel Overhaul\Embedded Shrapnel Overhaul.csproj" -c Release --nologo -m:1 -nodeReuse:false -p:GameDir="E:\Steam\steamapps\common\Casualties Unknown" -p:DeployOnBuild=false
```

工作区副本 `E:\临时\Embedded Shrapnel Overhaul\src\Embedded Shrapnel Overhaul.csproj` 用自己的绝对路径引用（额外含 UI/ImageConversion 等引用），同样可独立编译。

## 检查要点

Release 编译 0 警告 0 错误；产物含两个 PGN/IHDR 图像块与 `metalSplinter.png` / `glassSplinter.png` 资源名。游戏内重点看日志 `patched:` 是否列出上面五个现代挂点以及 `Together.TrapClaim.ApplyBoomLimb`、`Together.TrapClaim.ApplyGlassLimb`、`Together.TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb`、`Together.MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle`；再验踩玻璃只出玻璃且能累加、各爆炸来源分布、拔出、联机两端同步。中文字符的 C# 文件只能经 Python 读写；当前 `.cs` 为纯英文标识与注释。
