# Embedded Shrapnel Overhaul（原 ShrapnelVariants · 更多破片）

《Casualties Unknown》的独立外部模组：新增玻璃 / 金属 / 钟乳石视觉碎片变体，并按伤害来源调整弹出的弹片数量与材质。

当前版本：**1.2.6**（程序集 / 插件显示名 `Embedded Shrapnel Overhaul`，原名 `ShrapnelVariants`；GUID `local.casualtiesunknown.randomshrapnelpieces` 保持不变，配置文件名 / 网络频道不变）。

## 来源

重置自七个月前试用版时期的旧模组 DLL `更多破片-ShrapnelVariants.dll`（原程序集 `ShrapnelVariants` 1.0.0，同 GUID）。原作者在授权说明中写明该模组由 AI 制作、无需授权，可自由重置；本仓库版本为独立外部模组，重新搭了工程并补上多人同步。

## 功能

原版把不同程度来源都粗暴写成 `Limb.shrapnel = 5`（固定 5 片、无种类区别）。本模组把每次“弹片注入”改为按来源抽数量与材质，并**累加**到肢体已有的 `shrapnel` 上（多次踩到玻璃会粘得越来越多，不再被截成固定 5 片）。

| 来源 | 数量 | 材质分布 |
| --- | --- | --- |
| 踩到地面玻璃碎片（`GroundGlass.OnCollisionEnter2D`） | 3–5 | 100% 玻璃 |
| 灯泡在头部槽位爆裂（`lightbulb`，`CustomItemBehaviour.Update`） | 2–4 | 100% 玻璃 |
| 炮塔 / 枪地雷 / 陷阱弹击杀（`TurretScript.Shoot`，原版写 3–5） | 4–5 | 100% 金属 |
| 员工手枪等低伤害枪击（`GuardScript.Fire` → `TurretScript.Shoot`，原版写 1–2） | 1–2 | 100% 金属 |
| 地雷爆炸（`MineScript.Update` / `OnDestroy` 引发的 `CreateExplosion`） | 4–5 | 60% 金属、20% 木头、20% 玻璃 |
| 炸药爆炸（`CustomItemBehaviour.DynamiteExplode` 引发的 `CreateExplosion`） | 4–5 | 100% 木头 |
| 受损炮塔自毁（`TurretScript.Update` 引发的 `CreateExplosion`） | 4–5 | 80% 金属、10% 木头、10% 玻璃 |
| 通用爆炸（其余 `CreateExplosion`，包括重力袋等；来源不归入上面三种爆炸时） | 4–5 | 木头 / 金属 / 玻璃随机（各 1/3） |
| 注射器事故（`SyringeMinigame.Update` 拔针过深） | 1 | 100% 金属 |
| 被普通钟乳石（`stalactite`）坠落命中，且本次伤害扣除的肌肉健康度 ≥15 点（`DamagingCrate.OnCollisionEnter2D`） | 1–2（先过 15 点门槛再判定 70% 概率，否则 0 片） | 100% 钟乳石破片 |

分布与数量表在 `ShrapnelProfile` / `ShrapnelProfiles` 中（`GroundGlass`、`Lightbulb`、`Bullet`、`SmallBullet`、`MineExplosion`、`DynamiteExplosion`、`TurretExplosion`、`GenericExplosion`、`Syringe`、`Stalactite`）。`TurretScript.Shoot` 命中的数量由原版写下的值决定：≤2 走 `SmallBullet`，≥3 走 `Bullet`。**1.2.5 起每个肢体最多 15 片**（`ShrapnelState.MaxShrapnel = 15`）：达到上限后新的来源不再累加，材质表也不会超过 15；上限同时约束网络字段与拔出小游戏的对象数量。

**视觉**
- 每个受伤肢体记录一份材质列表（`ShrapnelState.CategoriesByLimb`，`Wood` / `Glass` / `Metal` / `Stalactite`），抽出弹片的迷你游戏（`ShrapnelMinigame`）按材质把碎片渲染为：
  - 金属 → `metalSplinter.png`（1.2.4 起为梦角新做的金属碎片贴图，26×138 RGBA PNG，由 `Resources/Embedded/metalSplinter.png` 内嵌；1.2.3 及以前是旧 DLL 的原版内嵌贴图）
  - 玻璃 → `glassSplinter.png`（1.2.4 起为梦角新做的玻璃碎片贴图，26×138 RGBA PNG，由 `Resources/Embedded/glassSplinter.png` 内嵌；1.2.3 及以前是旧 DLL 的原版内嵌贴图）
  - 钟乳石 → `stalactiteSplinter.png`（1.2.6 起为梦角新做的「钟乳石破片.png」，26×138 RGBA PNG，1769 B，由 `Resources/Embedded/stalactiteSplinter.png` 内嵌）
  - 木头 → 保持原版碎片贴图（`ResolveSprite` 返回原 `original`）
- `ShrapnelMinigame.Start` / `Update` 的后缀补丁会在碎片数超过原版 5 个对象时克隆出额外对象并重新分配位置（沿用旧模组做法），并把材质贴图套回。
- 抽走弹片时，`ShrapnelState.TrimToCount` / `Update` 后置会把记录的材质列表裁到剩余数量。

## 实现方式（1.2.1：现代 Prefix / Postfix 补丁）

1.1.0 曾试图原样沿用旧 DLL 的 IL 转译器（`Transpiler` + `CodeInstruction`）。实机在客机测试中发现：踩玻璃仍固定写回 5（不叠加）、材质随机混杂——旧转译器在当前 HarmonyX 下没有命中，只有视觉后置补丁在跑、种类表为空而随机回填。1.2.1 因此把注入点全部改写为现代 HarmonyX 补丁（`ShrapnelPatches.cs`），不再含任何转译器：

- **GroundGlass.OnCollisionEnter2D → `GroundGlassPatch`（`[HarmonyPrefix]` 整段接管）**：复刻原版玻璃渣逻辑（脚部磨损判定、假肢、伤害、临时贴图、音效、`TalkGlass`），仅把 `limb.shrapnel = 5` 换成 `ShrapnelNetwork.Gain(limb, ShardSource.GroundGlass)`。
- **CustomItemBehaviour.Update → `CustomItemBehaviourUpdatePatch`（Prefix/Postfix）**：只对 `lightbulb` 生效。前缀把其所在槽位肢体的 `shrapnel` 暂记为 -1 并保存原值；若本次 Update 把灯泡爆掉（原版写 5），后置检测到不再是 -1：还原旧值并 `Gain(Lightbulb)`。没爆则原样还原，不产生任何碎片。
- **TurretScript.Shoot → `TurretShootPatch`（Prefix/Postfix，静态方法）**：前缀收集所有玩家肢体的 `shrapnel` 并存为 -1；原版 Shoot 只对命中的肢体写 `Clamp(RoundToInt(playerDamageMultiplier * 5), 0, 5)` 且不读旧值；后置检查哪些肢体不再是 -1（即本次命中），逐个还原旧值并 `Gain(Bullet)`。其它枪械/炮塔/陷阱走同一 Shoot 的同样处理。
- **SyringeMinigame.Update → `SyringeMinigamePatch`（Prefix/Postfix）**：用 `AccessTools.Field(typeof(SyringeMinigame), "limb")` 取得当前小游戏的目标肢体；前缀暂存 -1 与原值，若原版注射器事故分支把它写回 1，则后置还原并 `Gain(Syringe)`。
- **WorldGeneration.CreateExplosion → `WorldGenerationCreateExplosionPatch`（Prefix/Postfix，静态方法）**：只做前后快照（不改值，保留原版 `!item.hasShrapnel` 的条件语义）。后置对 `shrapnel` 变了的肢体还原旧值，并按调用栈判定来源（`MineScript.Update/OnDestroy` → 地雷；`CustomItemBehaviour.DynamiteExplode` → 炸药；`TurretScript.Update` → 受损炮塔自毁；其余 → 通用爆炸），再 `Gain(对应来源)`。
- **`ShardPatchRecover`**：`ShrapnelNetwork.Tick` 每帧开头调用，若某个前缀暂存了哨兵值而后置因异常/提前返回没跑成，就还原原值，避免 `shrapnel = -1` 残留。
- 旧版的 `ShrapnelMinigameStartPatch` / `ShrapnelMinigameUpdatePatch` 两个视觉后置补丁保留（它们本来就是普通 `[HarmonyPatch]` 类 + `Postfix`，不依赖转译器）：按记录的种类套 `metalSplinter` / `glassSplinter` / 原版木贴图，并在数量超过 5 时克隆碎片对象。
- `Plugin.Awake` 仍扫整个程序集（`PatchAll(typeof(Plugin).Assembly)`），把以上所有带类级 `[HarmonyPatch]` 的类挂上。

## 多人适配（主办方权威）

`ShrapnelNetwork.cs` 为所有碎片注入加了一层统一入口 `Gain(limb, source)`：

- **单机**（Together 未运行）：本地照旧逻辑直接抽数量与材质。
- **主机 / 专服**：本地 `ShrapnelState.ApplyProfile` 计算并写入 `limb.shrapnel`，随后把该肢体的 `{数量, 材质列表}` 广播给所有客机。
- **客机**：**不在本机随机抽取**。原版写入 `shrapnel` 的指令仍由本模组补丁重定向为 `Gain`；客机只把 `{来源, AnyObjectNetId(目标肢体)}` 作为请求发给主机，由主机校验/抽取并广播回来，客机收到后用 `ShrapnelState.SetRemote` 覆盖本机对应肢体的 `shrapnel` 与材质列表。这样主机与客机看到同一份数量与材质，不会两端各自抽一遍。
- **肢体的联网身份**：复用 Together 5.5.9 的 `AnyObjectNetId(new Limb)`（内容为主机/客机都可解析的 `NetBody` 网络编号 + 肢体下标）；不用自定义索引，避免新增/移除玩家后错位。
- **抽走弹片的同步**：主机的低频巡扫（`Tick`，每约 0.2 秒）会检查所有玩家肢体的 `shrapnel` 是否变化（例如在原版 `ShrapnelMinigame` 中拔出了碎片），变化时裁剪材质列表到新数量并再次广播；客机始终以主机广播为准。
- 频道名：`shrapnelvariants.shard.sync.v1`；消息类型：`1 = Request(来源, 肢体)`（客机→主机），`2 = State(肢体, 数量, 材质列表)`（主机→其余客户端，`Net.Server_SendToClients(..., ServerMain.AllClientIdsExceptHost)`）。
- **真正软依赖**（1.2.5）：联机依赖 **Together / CasualtiesMP 5.5.9**，但本程序集只有 `TogetherBridge.cs` 引用 Together / LiteNetLib 类型，并且这些方法只在 `ShrapnelNetwork.Available`（CasualtiesMP 已加载）后才会被调用；未安装 Together 时不 patch 任何 Together 类型、不注册频道、不触碰 Together 程序集，按单机本地 profile 运行。
- 本模组只负责“弹片数量/材质/视觉”的同步；生命值、出血、真正拔出后的原版小游戏网络交互仍走 Together 5.5.9 自己的 `ShrapnelMinigame` 补丁。

## 1.2.6：普通钟乳石破片与材质概率调整

- **分布调整**（`ShrapnelProfiles`）：`MineExplosion` 4–5 → 60% 金属 / 20% 木头 / 20% 玻璃；`TurretExplosion` 4–5 → 80% 金属 / 10% 木头 / 10% 玻璃；`GenericExplosion` 4–5 保持木头 / 金属 / 玻璃各 1/3；其余（踩玻璃 3–5 玻璃、灯泡 2–4 玻璃、炮塔/枪地雷/陷阱 4–5 金属、员工手枪 1–2 金属、炸药 4–5 木头、注射器 1 金属）不变。
- **普通钟乳石命中**：新挂 `DamagingCrate.OnCollisionEnter2D`（`StalactiteHitPatch`）。游戏里普通 `stalactite` 与冰 `icestalactite` 的击中代码共用这一方法（都是 `type = 1`、命中音都是 `stalactitehit`）；本补丁用同一物件上的 `BuildingEntity.id == "stalactite"` 只识别**普通钟乳石**，冰钟乳石暂不产生破片。
- **只在实际扣血 ≥15 点肌肉健康度时判定**：Prefix 在呼叫原方法前记下目标肢体（与游戏相同的 `Body.LimbFromObject(collision.gameObject, collision.GetContact(0).point)`）及 `muscleHealth`；Postfix 算出 `musleLoss = beforeMuscle - afterMuscle`，只有 `musleLoss >= 15f`（本次伤害扣除 15 点以上肌肉健康度）才继续；原方法提前返回、未真正扣血或只是轻微扣血（<15）都不触发。**不重复扣任何生命值**，只做破碎片判定。
- **概率与数量**：过了 15 点肌肉扣除门槛后，`UnityEngine.Random.value < 0.7f`（70%）才留下碎片；成功后 `Gain(limb, ShardSource.Stalactite)` 走 `Stalactite` 档位：`ShrapnelProfile(1, 2)`（1–2 片，100% `ShrapnelVisualCategory.Stalactite`）。未中 30% 不加任何东西；仍受每肢 15 片上限和主机权威同步约束。
- **新贴图与网络**：`Resources/Embedded/stalactiteSplinter.png`（1769 B，26×138 RGBA 标准 PNG，SHA256 `A03F2572…A41B3275`）内嵌进 DLL；`ShrapnelVisualCategory.Stalactite = 3`（追加，旧值 0–2 不变）；`ShardSource.Stalactite = 10`（追加）；客机请求白名单、主机广播与客机接收的材质值过滤都接受到 3 / 10。
- **验证边界**：清 `bin`/`obj` 全量 Release 重建 0 警告 0 错误；尚未实机验证。需测：普通钟乳石落到玩家身上且实际扣血时约 70% 出现 1–2 片钟乳石破片、30% 不出现、无额外扣血；冰钟乳石命中暂不出新破片；慢速/未命中不误出；拔出时能用新贴图显示并正常移除；联机两端一致；以及调整后的地雷/炮塔自毁材质比例。

## 1.2.5：上限 15 与健壮性加固

- **每肢体上限 15**：`ShrapnelState.MaxShrapnel = 15`，`ApplyProfile` / `Reconcile` / `GetVisuals` / `SetRemote` / `TrimToCount` / 广播 / 主机请求处理 / 主机小游戏位置扩展统一钳制；达到 15 不再累加也不再发请求。
- **请求校验**：主机只接受 `GroundGlass`、`Lightbulb`、`Bullet`、`SmallBullet`、`Syringe` 这几类客户端来源；发送者 Body 与目标肢体距离不超过 20；每个发送者 30 次/秒令牌桶限流；当前已达 15 的肢体忽略请求。客户端收状态时也钳到 15 并过滤非法材质值。爆炸 / 无来源不从客户端请求进入（由主机自己判定）。
- **迟到 / 重连同步**：主机每 5 秒把所有带片（或带材质记录）的肢体重发一次 State，新加入 / 重连客机不再缺材质表。
- **拔片竞态**：联机时 `ShrapnelMinigameStartPatch` 总是把碎片对象准备到 15 个、`client_shrapnel_owners` 也扩到 15；主机 `ShrapnelMinigameSession.Init` 把 `shrapnel_locations` 扩到 `min(shrapnel, 15)`。主机位置包与本地状态早/晚一帧都不再越界或拔不动。可见对象与贴图保持原版顺序（≤5 片可见尾部 `[5-n, 5)`，>5 片可见 `[0, n)`）。
- **分桥标志**：`BulletInstalled` / `BoomInstalled` / `GlassInstalled` / `BrokeInstalled` / `SessionInitInstalled` 各自独立；客机炮塔只在子弹桥装上时跳过本地 `Gain`；踩玻璃在玻璃桥没装时退回旧的启发式处理，不会双倍伤害。
- **清理**：`PruneStale` 每 5 秒清掉已销毁肢体 / 会话 / 过期预算的字典项；新增 `ShrapnelMinigameEndPatch` 在 `MinigameBase.EndMinigame` 时立刻移除该会话的 `SessionVisuals`。爆炸来源表改 FIFO（上限 256，只丢最旧，不再整表 Clear）。`GetVisuals` 改为只读不写。
- **其它行为修正**：联机时本模组 `Update` 后置按与 Together 主机相同的 `y < 34` 计剩余片；爆炸后置只认 `now > prev`；炮塔补丁只哨兵本次射线真正可能命中的最近肢体（不再把全部玩家肢体置 -1）；PvP 枪击遵循 Together 原来 `Math.Max(prev, roll)` 语义（roll 不超过旧值时不叠加）；假肢保留原版 `shrapnelprosthesis` 贴图；`Plugin.Awake` 两段各自 try/catch。

## 1.2.2：与 Together 5.5.9 写值点的协作

- `ShrapnelTogetherPatches.cs`（`Plugin.Awake` 里经 `AccessTools` + Harmony 手动挂载，主机侧生效）：`Together.TrapClaim.ApplyBoomLimb`、`Together.TrapClaim.ApplyGlassLimb`、`Together.TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb` 这三处 Together 自己直接写 `limb.shrapnel` 的方法，先由本模组哨兵暂存原值，再把固定写值换成对应 profile 的随机（`SmallBullet` / `Bullet` / 各爆炸 profile / `GroundGlass`）。客机侧不动 Together 的本地预测，等主机广播覆盖。
- 1.2.3 追加：`Together.MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle`（注射器断针）的 `limb.shrapnel = Math.Max(limb.shrapnel, 1)` 由 `SyringeBrokePatch` 在主机侧还原（保留 `pain += 20` 与音效），金属破片只由本模组的 `Syringe` 请求产生——修 1.2.2 注射器事故每次 2 个金属的问题。
- `TurretShootPatch` 在联机客机不再额外发 `Gain(Bullet)` 请求：Together 的炮塔/枪地雷 claim 已经由主机 `Stolen_ShootApplyDamageLimb` 桥接，否则会 5 + 4–5 叠加成 9–10。
- 踩玻璃：`TrapClaimGlassPatch` 抑制主机上远端肢体的 `AcceptGlass → ApplyGlassLimb`，由有序的 `HandleGroundGlass` 调 `AllowApplyOnce` 跑一次 Together 原版伤害后叠 `GroundGlass` profile——Together claim（ReliableUnordered）与本模组请求（ReliableOrdered）无论谁先到都只扣一次伤。
- `ShrapnelState.Reconcile` 在每次 `ApplyProfile` / `GetVisuals` 前对齐材质列表；缺项固定补金属（不再随机补木/玻璃），删除 `ChooseFallbackCategory`。
- `ShrapnelSessionInitPatch`：在 Together 主机 `ShrapnelMinigameSession.Init` 之前把 `shrapnel_locations` 从 5 扩到 `limb.shrapnel`，让 >5 片时主机的移动索引、计数与结束条件都按实际数量走。
- BepInEx 配置 `General.DebugLog`（默认 true）：`[Embedded Shrapnel Overhaul]` 前缀记录 gain / 广播 / 状态接收 / 玻璃请求 / Together 桥 / 位置扩展等日志，便于下一次实机核对。

## 安装

本模组只有单个 DLL（贴图已内嵌在 DLL 里，没有外部资源目录），直接放进 `BepInEx/plugins/` 根目录即可，不必另建子文件夹：

```
BepInEx/plugins/Embedded Shrapnel Overhaul.dll
```

（打包时 `dist\Embedded Shrapnel Overhaul\Embedded Shrapnel Overhaul.dll` 是分发副本，内容相同。若之前装过旧名 `ShrapnelVariants.dll`，请先删掉它再放新文件，避免同一 GUID 被加载两份。）

可选前置：Together（仅联机需要）。图标已内嵌在 DLL 中，没有外部资源目录。

## 构建（仓库内）

```
dotnet build "src\外部mod\Embedded Shrapnel Overhaul\Embedded Shrapnel Overhaul.csproj" -c Release --nologo -p:GameDir="E:\Steam\steamapps\common\Casualties Unknown"
```

产物：`src\外部mod\Embedded Shrapnel Overhaul\bin\Release\Embedded Shrapnel Overhaul.dll`（`bin`/`obj` 不提交）。

## 验证边界（重要）

- 1.2.1 已做：Release 编译 0 警告 0 错误；DLL 内含两张原版内嵌图像数据；类型表确认现代补丁类（GroundGlassPatch / CustomItemBehaviourUpdatePatch / TurretShootPatch / SyringeMinigamePatch / WorldGenerationCreateExplosionPatch / ShardPatchRecover）均在，旧转译器类（ShrapnelTranspilers）已不存在。
- 1.2.3 已由梦角实机验证全项正常（炮塔/枪地雷、员工手枪、注射器事故 1 金属、>5 片客机拔片等）；更名后版本与逻辑未变。1.2.4 只换了内嵌的金属/玻璃两张贴图（26×138 RGBA）并升版，玩法逻辑未改。
- **1.2.5 尚未在游戏内实测**：仓库与工作区清 `bin`/`obj` 后全量 Release 重建 0 警告 0 错误；需验证 ① 不装 Together 单机能加载并正常出片、拔片；② 联机炮塔/枪地雷 4–5 金属、员工手枪 1–2 金属、注射器 1 金属、踩玻璃 3–5 玻璃、爆炸各档与拔片（含 6–15 片）；③ 累计到 15 片后不再增加；④ 日志 `patched:` 出现 `MinigameBase.EndMinigame` 与四条 `Together.*` 桥（`Together.MinigameMPManager+ShrapnelMinigameSession.Init` 手动挂载日志）、`shard sync channel registered.`。
- **1.2.6 尚未在游戏内实测**：新增普通钟乳石破片（本次肌肉健康度扣除 ≥15 点才进 70% 判定 → 1–2 片，不额外扣血）及三档材质概率调整；编译与内嵌资源已核对，等待梦角实机确认。日志应列出 `patched: DamagingCrate.OnCollisionEnter2D`，通过 15 点门槛并命中判定时调试日志会出现 `ordinary stalactite hit: ... musleLoss=...` 行。
- 日志 `patched:` 应出现原有挂点，以及 `Together.TrapClaim.ApplyBoomLimb`、`Together.TrapClaim.ApplyGlassLimb`、`Together.TurretScript_Shoot_MultiplayerPatch.Stolen_ShootApplyDamageLimb`、`Together.MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle`。

## 维护

[CHANGE.md](CHANGE.md) · [AGENTS.md](AGENTS.md)
