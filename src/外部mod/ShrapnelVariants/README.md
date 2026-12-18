# 更多破片 · ShrapnelVariants

《Casualties Unknown》的独立外部模组：新增玻璃 / 金属视觉碎片变体，并按伤害来源调整弹出的弹片数量与材质。

当前版本：**1.1.0**（程序集 / 插件名 `ShrapnelVariants`，GUID `local.casualtiesunknown.randomshrapnelpieces`）。

## 来源

重置自七个月前试用版时期的旧模组 DLL `更多破片-ShrapnelVariants.dll`（原程序集 `ShrapnelVariants` 1.0.0，同 GUID）。原作者在授权说明中写明该模组由 AI 制作、无需授权，可自由重置；本仓库版本为独立外部模组，重新搭了工程并补上多人同步。

## 功能

原版把不同程度来源都粗暴写成 `Limb.shrapnel = 5`（固定 5 片、无种类区别）。本模组把每次“弹片注入”改为按来源抽数量与材质，并**累加**到肢体已有的 `shrapnel` 上（多次踩到玻璃会粘得越来越多，不再被截成固定 5 片）。

| 来源 | 数量 | 材质分布 |
| --- | --- | --- |
| 踩到地面玻璃碎片（`GroundGlass.OnCollisionEnter2D`） | 3–5 | 100% 玻璃 |
| 灯泡在头部槽位爆裂（`lightbulb`，`CustomItemBehaviour.Update`） | 2–4 | 100% 玻璃 |
| 炮塔 / 陷阱弹击杀（`TurretScript.Shoot`） | 4–5 | 100% 金属 |
| 地雷爆炸（`MineScript.Update` / `OnDestroy` 引发的 `CreateExplosion`） | 4–5 | 80% 金属、20% 木头 |
| 炸药爆炸（`CustomItemBehaviour.DynamiteExplode` 引发的 `CreateExplosion`） | 4–5 | 100% 木头 |
| 受损炮塔自毁（`TurretScript.Update` 引发的 `CreateExplosion`） | 4–5 | 90% 金属、10% 木头 |
| 通用爆炸（其余 `CreateExplosion`，包括重力袋等；来源不归入上面三种爆炸时） | 4–5 | 木头 / 玻璃 / 金属各 1/3 |
| 注射器事故（`SyringeMinigame.Update` 拔针过深） | 1 | 100% 金属 |

分布与数量表在 `ShrapnelProfile` / `ShrapnelProfiles` 中（`GroundGlass`、`Lightbulb`、`Bullet`、`MineExplosion`、`DynamiteExplosion`、`TurretExplosion`、`GenericExplosion`、`Syringe`）。

**视觉**
- 每个受伤肢体记录一份材质列表（`ShrapnelState.CategoriesByLimb`，`Wood` / `Glass` / `Metal`），抽出弹片的迷你游戏（`ShrapnelMinigame`）按材质把碎片渲染为：
  - 金属 → `metalSplinter.png`（原 DLL 内嵌贴图，已提取并重新嵌入）
  - 玻璃 → `glassSplinter.png`（同上）
  - 木头 → 保持原版碎片贴图（`ResolveSprite` 返回原 `original`）
- `ShrapnelMinigame.Start` / `Update` 的后缀补丁会在碎片数超过原版 5 个对象时克隆出额外对象并重新分配位置（沿用旧模组做法），并把材质贴图套回。
- 抽走弹片时，`ShrapnelState.TrimToCount` / `Update` 后置会把记录的材质列表裁到剩余数量。

## 实现方式

- 核心逻辑（`ShrapnelProfile`、`ShrapnelProfiles`、`ShrapnelState`、`ShrapnelHooks`）来自对旧 DLL 的反编译还原；`ShrapnelHooks` 的五个注入点由旧版 HarmonyX 的 IL 转译器（`HarmonyPatch` + `Transpiler`）调用：
  - `GroundGlass.OnCollisionEnter2D` → `AddGroundGlass`
  - `CustomItemBehaviour.Update` → `AddLightbulb`（以及同方法/爆炸路径的 `AddExplosion`）
  - `TurretScript.Shoot` → `AddBullet`
  - `SyringeMinigame.Update` → `AddSyringe`
  - `WorldGeneration.CreateExplosion` → `AddExplosion`
- 反编译源码为适配当前工具链做了少量修正：去掉反编译回写的 `[assembly:...]` 属性与非法伪语法（`..ctor`、`Vector2.op_Implicit`）；`Object` / `Random` 消歧义；`FieldRef<,>` 字段访问改用 `AccessTools.Field(...).GetValue`；移除当前程序集没有的 `Label` 复制行；日志中的 `Limb.GetIndex()` 去掉。`Plugin.Awake` 的 `PatchAll()` 改为 `PatchAll(typeof(Plugin).Assembly)`。

## 多人适配（主办方权威）

`ShrapnelNetwork.cs` 为所有碎片注入加了一层统一入口 `Gain(limb, source)`：

- **单机**（Together 未运行）：本地照旧逻辑直接抽数量与材质。
- **主机 / 专服**：本地 `ShrapnelState.ApplyProfile` 计算并写入 `limb.shrapnel`，随后把该肢体的 `{数量, 材质列表}` 广播给所有客机。
- **客机**：**不在本机随机抽取**。原版写入 `shrapnel` 的指令仍由本模组补丁重定向为 `Gain`；客机只把 `{来源, AnyObjectNetId(目标肢体)}` 作为请求发给主机，由主机校验/抽取并广播回来，客机收到后用 `ShrapnelState.SetRemote` 覆盖本机对应肢体的 `shrapnel` 与材质列表。这样主机与客机看到同一份数量与材质，不会两端各自抽一遍。
- **肢体的联网身份**：复用 Together 5.5.9 的 `AnyObjectNetId(new Limb)`（内容为主机/客机都可解析的 `NetBody` 网络编号 + 肢体下标）；不用自定义索引，避免新增/移除玩家后错位。
- **抽走弹片的同步**：主机的低频巡扫（`Tick`，每约 0.2 秒）会检查所有玩家肢体的 `shrapnel` 是否变化（例如在原版 `ShrapnelMinigame` 中拔出了碎片），变化时裁剪材质列表到新数量并再次广播；客机始终以主机广播为准。
- 频道名：`shrapnelvariants.shard.sync.v1`；消息类型：`1 = Request(来源, 肢体)`（客机→主机），`2 = State(肢体, 数量, 材质列表)`（主机→其余客户端，`Net.Server_SendToClients(..., ServerMain.AllClientIdsExceptHost)`）。
- 联机依赖 **Together / CasualtiesMP 5.5.9**（软依赖 `CasualtiesMP`）；未安装时不会注册任何频道，按单机运行。
- 本模组只负责“弹片数量/材质/视觉”的同步；生命值、出血、真正拔出后的原版小游戏网络交互仍走 Together 5.5.9 自己的 `ShrapnelMinigame` 补丁。

## 安装

把 `ShrapnelVariants.dll` 放到独立文件夹：

```
BepInEx/plugins/ShrapnelVariants/ShrapnelVariants.dll
```

可选前置：Together（仅联机需要）。图标已内嵌在 DLL 中，没有外部资源目录。

## 构建（仓库内）

```
dotnet build "src\外部mod\ShrapnelVariants\ShrapnelVariants.csproj" -c Release --nologo -p:GameDir="E:\Steam\steamapps\common\Casualties Unknown"
```

产物：`src\外部mod\ShrapnelVariants\bin\Release\ShrapnelVariants.dll`（`bin`/`obj` 不提交）。

## 验证边界（重要）

- 已做：Release 编译 **0 警告 0 错误**；已核实新 DLL 内含两张原版内嵌图像数据（PNG/IHDR 块）且资源名 `metalSplinter.png` / `glassSplinter.png` 可被清单读取路径找到。
- **尚未做游戏内实测**：旧版 IL 转译器在当前 HarmonyX 下是否逐点命中、旧贴图能否解码显示、每个来源是否按表出新数量/材质、累积到 10 片后拔出界面是否正常、客机请求/主机广播是否同步。首次实机若某来源仍只出固定 5 片，说明那条 `Transpiler` 未命中，需要改为现代前缀/后缀补丁逐条重写。
- 联机只做了静态设计核对（`AnyObjectNetId`、`RegisterCustomServerReceiver`、`RegisterCustomClientReceiver`、`Net.Client_Send`、`Net.Server_SendToClients`、`ServerMain.AllClientIdsExceptHost`、`ScavPlayer.AllPlayers` 均按 Together 5.5.9 源码/二进制编译通过），**未在真实多人房间跑过**。

## 维护

[CHANGE.md](CHANGE.md) · [AGENTS.md](AGENTS.md)
