# ShrapnelVariants 维护说明

独立外部模组：重置自旧 `更多破片-ShrapnelVariants.dll` 并补多人同步。保持程序集 / 插件名 `ShrapnelVariants`、GUID `local.casualtiesunknown.randomshrapnelpieces`、版本 **1.2.1**。

## 文件入口

- `ShrapnelVariants.cs`：核心数据。
  - `Plugin`：加载内嵌 `metalSplinter.png` / `glassSplinter.png`，`new Harmony(Guid).PatchAll(typeof(Plugin).Assembly)`，`Update()` 驱动 `ShrapnelNetwork.Tick()`。
  - `ShrapnelProfile` / `ShrapnelProfiles`：各来源数量/材质分布。
  - `ShrapnelState`：按 `Limb` 记录材质列表；`ApplyProfile`（累加）、`TrimToCount`、`GetVisuals`、`SetRemote`、`ResolveSprite`（金属/玻璃换内嵌贴图、木保留原版）。
  - `ShrapnelMinigameStartPatch` / `ShrapnelMinigameUpdatePatch`：`ShrapnelMinigame.Start`/`Update` 的普通 Postfix，按种类套贴图并在 >5 时克隆碎片对象。
- `ShrapnelPatches.cs`：1.2.1 起的**现代 HarmonyX 补丁**（无 IL 转译器）。
  - `GroundGlassPatch`：`[HarmonyPriority(Priority.First)] [HarmonyPrefix]` 快照（记录各 Limb 的 `shrapnel`/`pain`）+ `[HarmonyPostfix]` 调整。Together 5.5.9 自己的 GroundGlass 多人前缀或单机原版照常运行；后置只对本地 Body 中 `pain` 确实升高的非假肢 Limb 还原旧 `shrapnel` 再 `Gain(limb, GroundGlass)`。`GroundGlassPatch.RecoverPending` 兜底还原。
  - `CustomItemBehaviourUpdatePatch`：`CustomItemBehaviour.Update` Prefix/Postfix，仅 `lightbulb`（哨兵 -1 检测爆裂 → `Gain(Lightbulb)`）。
  - `TurretShootPatch`：`TurretScript.Shoot`（静态）Prefix/Postfix 哨兵 → 命中肢体还原后 `Gain(Bullet)`。
  - `SyringeMinigamePatch`：`SyringeMinigame.Update` Prefix/Postfix，经 `AccessTools.Field(typeof(SyringeMinigame), "limb")` 取目标 → 事故后 `Gain(Syringe)`。
  - `WorldGenerationCreateExplosionPatch`：`WorldGeneration.CreateExplosion`（静态）Prefix 快照 / Postfix 比较；变值肢体还原后按调用栈判来源 `Gain`。
  - `ShardPatchRecover`：每帧由 `Tick` 调用，还原未配对前缀留下的哨兵值。
  - `ShardPatchUtil.CollectLimbs`：收集 `ScavPlayer.AllPlayers` 与本地 `PlayerCamera.main.body` 的所有肢体。
- `ShrapnelNetwork.cs`：多人桥（`Gain`、频道 `shrapnelvariants.shard.sync.v1`、消息 1=请求 / 2=状态、主机广播、`Tick` 注册与巡扫）。
- `Resources/Embedded/`：从旧 DLL 提取的两张内嵌贴图数据（游戏自订 PGN/IHDR 数据块，不是普通 PNG，不要用图片编辑器改写）。
- `ShrapnelVariants.csproj`、[README.md](README.md)、[CHANGE.md](CHANGE.md)。

## 不变量

1. 八个分布的数值与材质概率（GroundGlass 3–5 玻璃；Lightbulb 2–4 玻璃；Bullet 4–5 金属；MineExplosion 4–5 金属 .8/木 .2；DynamiteExplosion 4–5 木；TurretExplosion 4–5 金属 .9/木 .1；GenericExplosion 4–5 三材质各 1/3；Syringe 1 金属）。
2. 碎片累加（`limb.shrapnel += num`）；木材质保留原版碎片贴图，仅金属/玻璃替换成内嵌贴图。
3. 现代补丁的原方法挂点、参数名须与原方法一致（`GroundGlass.OnCollisionEnter2D(Collision2D collision)`、`CustomItemBehaviour.Update()`、`TurretScript.Shoot(FireInfo info)`、`SyringeMinigame.Update(List<RaycastResult> uiCasts)`、`WorldGeneration.CreateExplosion(ExplosionParams param)`）。
4. `ShrapnelNetwork` 的频道名、消息字节、枚举 `ShardSource` 的值保持稳定。
5. `bin/`、`obj/` 为生成物，不提交。

## 构建

仓库根目录下：

```powershell
dotnet build "src\外部mod\ShrapnelVariants\ShrapnelVariants.csproj" -c Release --nologo -m:1 -nodeReuse:false -p:GameDir="E:\Steam\steamapps\common\Casualties Unknown" -p:DeployOnBuild=false
```

工作区副本 `E:\临时\ShrapnelVariants\src\ShrapnelVariants.csproj` 用自己的绝对路径引用（额外含 UI/ImageConversion 等引用），同样可独立编译。

## 检查要点

Release 编译 0 警告 0 错误；产物含两个 PGN/IHDR 图像块与 `metalSplinter.png` / `glassSplinter.png` 资源名。游戏内重点看日志 `patched:` 是否列出上面五个现代挂点；再验踩玻璃只出玻璃且能累加、各爆炸来源分布、拔出、联机两端同步。中文字符的 C# 文件只能经 Python 读写；当前 `.cs` 为纯英文标识与注释。
