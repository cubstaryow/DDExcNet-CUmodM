# ShrapnelVariants 维护说明

独立外部模组：重置自旧 `更多破片-ShrapnelVariants.dll` 并补多人同步。保持程序集 / 插件名 `ShrapnelVariants`、GUID `local.casualtiesunknown.randomshrapnelpieces`、版本 **1.1.0**。

## 文件入口

- `ShrapnelVariants.cs`：核心。`Plugin`（加载内嵌贴图、`PatchAll(typeof(Plugin).Assembly)`、Update 驱动网络 Tick）；`ShrapnelProfile(s)`（每来源数量/材质分布）；`ShrapnelState`（按 `Limb` 记录材质列表；`ApplyProfile`/`TrimToCount`/`GetVisuals`/`SetRemote`）；`ShrapnelHooks`（`AddGroundGlass`/`AddLightbulb`/`AddBullet`/`AddSyringe`/`AddExplosion` → `ShrapnelNetwork.Gain`）；六个带 `[HarmonyPatch]` 的转译器类（`GroundGlassPatch`、`CustomItemBehaviourUpdatePatch`、`TurretShootPatch`、`SyringeMinigamePatch`、`WorldGenerationCreateExplosionPatch` 及 `ShrapnelMinigameStartPatch`/`ShrapnelMinigameUpdatePatch`）。
- `ShrapnelNetwork.cs`：多人桥（主机权威/客机请求/广播/巡扫）。
- `Resources/Embedded/`：从旧 DLL 提取的两张内嵌贴图数据（不是普通 PNG 图片，是游戏自订 PGN/IHDR 数据块，不要用图片编辑器改写）。
- `ShrapnelVariants.csproj`、[README.md](README.md)、[CHANGE.md](CHANGE.md)。

## 不变量

1. 八个分布的数值与材质概率（GroundGlass 3–5 玻璃；Lightbulb 2–4 玻璃；Bullet 4–5 金属；MineExplosion 4–5 金属 .8/木 .2；DynamiteExplosion 4–5 木；TurretExplosion 4–5 金属 .9/木 .1；GenericExplosion 4–5 三材质各 1/3；Syringe 1 金属）。
2. 碎片累加（`limb.shrapnel += num`）；木材质保留原版碎片贴图，仅金属/玻璃替换成内嵌贴图。
3. 旧版转译器依赖的方法名（`AddGroundGlass` 等）与签名，以及 `[HarmonyPatch(typeof(X), "方法")]` 类属性不改；改这些会令补丁失效。
4. `ShrapnelNetwork` 的频道名 `shrapnelvariants.shard.sync.v1`、消息字节（1=请求、2=状态）、枚举 `ShardSource` 的值保持稳定，便于版本共存校验。
5. `bin/`、`obj/` 为生成物，不提交。

## 构建

仓库根目录下：

```powershell
dotnet build "src\外部mod\ShrapnelVariants\ShrapnelVariants.csproj" -c Release --nologo -m:1 -nodeReuse:false -p:GameDir="E:\Steam\steamapps\common\Casualties Unknown" -p:DeployOnBuild=false
```

## 检查要点

Release 编译 0 警告 0 错误；产物 `bin\Release\ShrapnelVariants.dll` 含两个 PGN/IHDR 图像块与 `metalSplinter.png` / `glassSplinter.png` 资源名；游戏内需逐项确认来源、累积 >5、拔出、中英无关、单机与主机/客机。中文字符的 C# 文件只能经 Python 读写；当前两份 `.cs` 为纯英文标识与注释。
