# Embedded Shrapnel Overhaul 变更记录（原 ShrapnelVariants）

## v1.2.6 · 2026-12-21

按梦角新调整的分布表与普通钟乳石破片需求：

**分布调整（`ShrapnelProfiles`）**
- 地雷爆炸 `MineExplosion`：4–5 片；80% 金属/20% 木头 → **60% 金属、20% 木头、20% 玻璃**。
- 受损炮塔自毁 `TurretExplosion`：4–5 片；90% 金属/10% 木头 → **80% 金属、10% 木头、10% 玻璃**。
- 通用爆炸 `GenericExplosion`：4–5 片，木头/金属/玻璃随机（各 1/3，分布项按此顺序排列，概率不变）。
- 其余保持不变：踩玻璃 3–5 玻璃；灯泡破碎 2–4 玻璃；炮塔/枪地雷/陷阱 4–5 金属；炸药爆炸 4–5 木头；注射器事故 1 金属；员工手枪命中 1–2 金属。

**普通钟乳石（stalactite）坠落命中破片**
- 先查实机：普通 `stalactite` 与冰 `icestalactite` 共用 `DamagingCrate.OnCollisionEnter2D`；prefab 中两者的该脚本组件均为 `type = 1`、`stalactiteHitSound = "stalactitehit"`（序列化字节除所属物件引用外完全一致），即命中扣血代码同一份。两者只在另一组件 `StalactiteDropper.behaviour`（普通 0 / 冰 1）、贴图/名称及 `BuildingEntity` 数据（普通血 200 / 冰 100）上有别。
- 新增 `ShrapnelPatches.cs` 的 `StalactiteHitPatch`：`[HarmonyPatch(typeof(DamagingCrate), "OnCollisionEnter2D")]` Prefix/Postfix。用同一 Gameobject 的 `BuildingEntity.id == "stalactite"` 只认普通钟乳石（冰 `icestalactite` 不触发）。
- Prefix 用与原方法相同的 `Body.LimbFromObject(collision.gameObject, collission.GetContact(0).point)` 记下目标肢体及 `muscleHealth` 快照；Postfix 计算本次肌肉健康度实际扣除量 `musleLoss = beforeMuscle - afterMuscle`，**只有 `musleLoss >= 15`（扣除 15 点以上）才进入判定**；原方法提前返回/未真正扣血时 `musleLoss` 为 0 不会触发。**不重复扣生命、不改变原伤害**。通过门槛后 `UnityEngine.Random.value < 0.7f`（70%）才 `ShrapnelNetwork.Gain(limb, ShardSource.Stalactite)`；未中则 0 片。
- 新档位 `ShrapnelProfiles.Stalactite = ShrapnelProfile(1, 2, (Stalactite, 1f))`：命中成功时 1–2 片，100% 钟乳石破片；仍受每肢 15 片上限与主机权威同步约束。
- 贴图：`Resources/Embedded/stalactiteSplinter.png` 来自 `E:\临时\Embedded Shrapnel Overhaul\贴图\钟乳石破片.png`（1769 B，26×138 RGBA 8-bit 标准 PNG，CRC 正常，SHA256 `A03F2572…A41B3275`）；`Plugin` 增加 `StalactiteSprite` 加载，`ResolveSprite` 对 `ShrapnelVisualCategory.Stalactite` 返回它。
- 枚举追加（旧值不动）：`ShrapnelVisualCategory.Stalactite = 3`；`ShardSource.Stalactite = 10`；`ProfileOf`、`IsClientSourceAllowed`、主机广播与客机 `HandleState` 的材质过滤（<= Stalactite）同步接受 3/10。
- 版本 1.2.6（程序集 / 文件 1.2.6.0）；csproj 加入第三个内嵌资源；GUID、频道名、消息字节布局不变。
- 验证：仓库与工作区清 `bin`/`obj` 全量 Release 重建 0 警告 0 错误；DLL 含三张内嵌 PNG；**尚未实机**。需测：普通钟乳石实际扣血命中且肌肉健康度扣除 ≥15 点时约 70% 留 1–2 片钟乳石破片、30% 不留、无额外扣血；肌肉扣除不足 15 点、未命中、慢速、冰钟乳石都不触发；新贴图在拔片界面显示且能拔出；联机单客机正常；地雷/炮塔自毁材质比例符合新表。

## v1.2.5 · 2026-12-20

按梦角要求：模组**改为真正的软依赖**（不装 Together 单机也能用），并把上轮代码审计列出的高 / 中优先级问题全部修掉；**每肢体碎片上限 = 15**。

**软依赖隔离**
- 新增 `TogetherBridge.cs`：所有 `Together` / `LiteNetLib` 的直接引用（`Net`、`ScavPlayer`、`AnyObjectNetId`、`NetDataReader`、`NetDataWriter`、`Multiplayer.CreateNamedWriter`、`RegisterCustomServer/ClientReceiver`、`MinigameMPManager.ShrapnelMinigameSession.client_shrapnel_owners` 等）只出现在这个类的 `[MethodImpl(MethodImplOptions.NoInlining)]` 方法里，只有 `ShrapnelNetwork.Available`（CasualtiesMP 已加载）后才被调用。
- `ShrapnelVariants.cs` / `ShrapnelPatches.cs` / `ShrapnelNetwork.cs` 不再 `using Together`；`ShrapnelVariants.cs` 的类级 `[HarmonyPatch]` 只引用游戏类型。`ShrapnelSessionInitPatch` 去掉 `[HarmonyPatch(typeof(MinigameMPManager.ShrapnelMinigameSession), ...)]`，改由 `TogetherShrapnelPatches.Install` 在 Together 存在时用反射找到类型并手动挂载（前缀参数为 `object`，经 `PropertyInfo`/`FieldInfo` 取 `limb` / `shrapnel_locations`）。
- `TogetherShrapnelPatches.Install` 第一行改为 `if (!ShrapnelNetwork.Available) return;`；桥内其它类型（炮塔 / 断针 / 会话）都按名字 `AccessTools.TypeByName` + 程序集扫描查找；任何一个查不到只记警告，不再影响加载。
- 未安装 Together 时的实际行为：`Available == false` → 不 patch Together 类型、不调任何桥方法、不注册频道；`Gain` 全程走单机本地 profile。`Plugin.Awake` 的 `PatchAll` 与 `Install` 各自 try/catch，一个失败不会中断另一个。

**数量上限 15**
- `ShrapnelState.MaxShrapnel = 15`：`ApplyProfile`（只加 `min(15, before + roll)`，材质也只加实际增加的片数）、`Reconcile`（把外部写入的 `shrapnel` 钳到 15；遇到 -1 哨兵值保持不动）、`GetVisuals`（参数钳 0..15）、`SetRemote`（0..15）、`TrimToCount`、`BroadcastState`、`HandleRequest`、`ShrapnelSessionInitPatch` 的位置扩展全部使用同一上限。达到 15 后不再累加也不再发请求。
- 线上 `count` 字段仍是 1 字节（≤15），不会再出现 255 抖动或主机 300 / 客机 255 不一致。

**高优先级其余四项**
- 迟到 / 重连同步：主机 `Tick` 每 5 秒把全部 `shrapnel > 0`（或仍有材质记录）的肢体重发一次 State，新客机/重连客机不再缺材质表（`FullSync`）。原有 0.2 秒巡扫继续负责数量变化。
- 开小游戏竞态：`ShrapnelMinigameStartPatch.Postfix` 在线时总是把碎片对象 `EnsureAllPiecesExist` 到 **15**，`client_shrapnel_owners` 也扩到 15；主机 `ShrapnelMinigameSession.Init` 的 `shrapnel_locations` 扩到 `min(shrapnel, 15)`。无论主机位置包比本地状态早/晚多少，`objects[i]` / `owners[i]` 都不会越界（先前会越界导致拔片中断）。可见对象/贴图/`SessionVisuals` 按原版顺序：≤5 片时可见的是尾部索引 `[5 - n, 5)`，>5 片时是 `[0, n)`（与 Together 主机位置顺序一致）。
- 桥标志：拆成 `BulletInstalled` / `BoomInstalled` / `GlassInstalled` / `BrokeInstalled` / `SessionInitInstalled`。`TurretShootPatch` 只有 `BulletInstalled` 才在客机跳过本地 `Gain`（否则退回本模组请求）；`HandleGroundGlass` 只有 `GlassInstalled` 才抑制 Together claim 再 `AllowApplyOnce`，否则走旧启发式（按记录数归一 + Together 跳过的后续命中由主机补扣伤害），不会再双倍伤害。
- **中优先级 6–15 全修**
  - 6 请求校验：`TogetherBridge.OnServerMessage` 只收 `MsgRequest`，`ShrapnelNetwork.HandleRequest` 校验来源白名单（GroundGlass / Lightbulb / Bullet / SmallBullet / Syringe；爆炸 / 无来源不接客户端请求）、发送者 Body 与目标肢体距离 ≤ 20、每发送者 30 次/秒令牌桶、当前 count < 15；State 接收端也钳到 15 并过滤非法材质值。
  - 7 泄漏：`ShrapnelNetwork.PruneStale` 每 5 秒清理 `CategoriesByLimb` / `LastBroadcast` / `SessionVisuals` / `RequestBudgets` 中的已销毁对象；新增 `[HarmonyPatch(typeof(MinigameBase), nameof(MinigameBase.EndMinigame))] ShrapnelMinigameEndPatch` 在任意小游戏结束时立刻移除该 `ShrapnelMinigame` 的 `SessionVisuals`，Prune 再按当前小游戏兜底。
  - 8 阈值：联机时 `ShrapnelMinigameUpdatePatch` 按 Together 主机的 `y < 34f` 计数并写回 `limb.shrapnel`（单机保持原版 `< 35f`）。
  - 9 `GetVisuals` 改为**只读不写**（不再裁剪 / 回写材质表，不足项在返回副本里补金属）；`Reconcile` 不再把 -1 当 0 清表。
  - 10 `WorldGenerationCreateExplosionPatch.Sources` 改为普通字典 + FIFO 顺序表，上限 256，超出只丢最旧的，不再整表 `Clear()`；仅单机 / 主机需要时才算 `StackTrace`（客机不再白算）。
  - 11 爆炸后置只认 `now > prev`（被外部改小不算命中）。
  - 12 `TurretShootPatch.Prefix` 不再把全部玩家肢体写成 -1：用与 `TurretScript.Shoot` 相同的射线参数 `Physics2D.RaycastAll(info.pos, info.dir, 200f, LayerMask.GetMask("Ground","Body","Limb","Descriptor"))` 找出本次实际可能命中的最近肢体（仅去重候选，`forceHead` 取头），只对这些肢体做哨兵。未命中的肢体仍保持真实 `shrapnel`。
  - 13 PvP 枪击：`TrapClaimBulletPatch` 前缀/后置加上原方法的 `use_pvp_damage_model` 参数；`true` 分支遵循 Together 原来的 `Math.Max(shrapnel, Random.Range(0, N))` 语义——`now`（释放哨兵后即 Together 的随机 roll）≤ 旧值时不再叠加，只在 roll 胜过旧值时才加。
  - 14 假肢：`ShrapnelMinigameStartPatch` 对 `hasProsthetic` 的肢体不再覆盖贴图（保留原版 `Sprites/shrapnelprosthesis`）。
  - 15 `Plugin.Awake` 两段各自 try/catch（记完整 `ex`）；`CollectLimbs`、owners 扩槽的 `catch {}` 改为可诊断（仅 DebugLog 时记 warning），`CollectLimbs` 在无 Together 时只收本地 camera body。
- 其它清理：删除 `ShrapnelPatches.cs` / `ShrapnelNetwork.cs` 对 Together / LiteNetLib 的无用 using。
- 版本 1.2.5（程序集 / 文件 1.2.5.0）；1.2.4 的贴图保留不变，GUID / 频道 / 配置键 / 分布表 / 消息字节不变。
- **验证边界**：仓库与工作区清 `bin`/`obj` 全量 Release 重建，0 警告 0 错误；**尚未实机验证**。需要梦角测：① 不装 Together 的单机进游戏能加载、踩玻璃/中弹/开拔片正常；② 联机各来源（炮塔/枪地雷、员工手枪、爆炸、注射器、踩玻璃）与拔片（尤其 >5 片到 15 上限）；③ 日志 `patched:` 应列出 `MinigameBase.EndMinigame` 以及四条 `Together.*` 桥（`Together.MinigameMPManager+ShrapnelMinigameSession.Init` 为手动挂载日志）。

## v1.2.4 · 2026-12-19

- 更换金属 / 玻璃碎片贴图：按梦角放在 `E:\临时\Embedded Shrapnel Overhaul\贴图\` 的新图替换内嵌资源。
  - `Resources/Embedded/metalSplinter.png` ← `新金属碎片.png`（1071 B，26×138 RGBA 8-bit PNG，SHA256 `5E161EC2…83B124ECF`）
  - `Resources/Embedded/glassSplinter.png` ← `新玻璃碎片.png`（1515 B，26×138 RGBA 8-bit PNG，SHA256 `91A07A2E…CCDDE018`）
- 三张旧贴图备份在 `E:\临时\临时文件\_backup_ESO_1.2.3_metalSplinter.png` / `_backup_ESO_1.2.3_glassSplinter.png`；原版破片 `shrapnelPiece` 与说明留在 `贴图\`。
- 只是换资源 + 升版：玩法逻辑、补丁、分布表、GUID、配置、网络频道均未改。版本 1.2.4（程序集 / 文件 1.2.4.0）。
- 验证边界：Release 编译 0 警告 0 错误；DLL 内嵌块字节与新图一致；尚未实机验证新外观。

## 更名 · 2026-12-19（版本仍为 1.2.3）

- 模组显示名 / 程序集名 / 项目目录 / csproj 文件名改为 **Embedded Shrapnel Overhaul**（原 `ShrapnelVariants`）；C# 命名空间 `EmbeddedShrapnelOverhaul`，日志前缀 `[Embedded Shrapnel Overhaul]`。
- **版本保持 1.2.3**；GUID `local.casualtiesunknown.randomshrapnelpieces`、BepInEx 配置文件名 / 配置键、网络频道 `shrapnelvariants.shard.sync.v1`、消息字节、枚举值与玩法逻辑均未改。
- 部署文件改为 `BepInEx/plugins/Embedded Shrapnel Overhaul.dll`；旧的 `ShrapnelVariants.dll` 必须删除，避免同 GUID 双份加载。
- 1.2.3 实机验收：梦角反馈炮塔/枪地雷、员工手枪、注射器事故 1 金属、>5 片客机拔片等全部正常。

## v1.2.3 · 2026-12-19

**1.2.2 实机反馈**：炮塔/枪地雷 4–5 金属、员工手枪 1–2 金属等已验证正常；客机拔片尚未测。**注射器事故连续触发很多次，每次都是 2 个金属破片**（期望 1 个）。

**日志证据**（主机 `BepInEx/LogOutput.log` 的 `[ShrapnelVariants]` 行）：
```
request source=Syringe limb=Body_DeSedro_M#1 before=1
broadcast limb=Body_DeSedro_M#1 count=2 cats=2
```
即主机的 `limb.shrapnel` 在收到本模组请求之前已经被写成 1，本模组再 `+1` → 2。

**根因：Together 5.5.9 自己还有一条注射器断针的服务端写值**
- 客户端事故时 `SyringeMinigame.Update` 先写 `shrapnel = 1`、`pain += 20` 并调用 `EndMinigame()`；Together 的 `MinigameBase_EndMinigame_MultiplayerPatch.Prefix` 在 `EndMinigame` 里检测 `listen_to_limb.shrapnel == 1 && pain > 20`，发 `SERVER_SyringMinigame_BrokeNeedle` 给主机。
- 主机 `MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle` 在 `!healersci.IsLocal` 时执行 `limb.shrapnel = Math.Max(limb.shrapnel, 1)`（另有 `pain += 20`、音效）。
- 这条断针消息比本模组的 `Gain(Syringe)` 请求先到：主机 0 → 1（Together）→ 本模组 `+1` → **2**。所以“每次都是两个”，不是第一次定了数量。

**修复**
- `ShrapnelTogetherPatches` 新增主机侧桥 `SyringeBrokePatch`：在 `Together.MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle` 前后快照所有肢体 `shrapnel`，后置把该处理器写出的 `shrapnel = Max(shrapnel, 1)` 还原（不额外 `Gain`）；`pain += 20` 与音效保持 Together 原样。金属破片只由本模组的 `Syringe` 请求（1 金属）产生，谁先到都只有 1 个。
- `ShardPatchRecover` 增加 `SyringeBrokePatch.RecoverPending()` 兜底。
- 版本 1.2.3（程序集 / 文件 1.2.3.0）。
- 验证边界：Release 编译 0 警告 0 错误；DLL 1.2.3.0 含新桥；已部署客机 + 专服；**尚未实机**，待验证：干净肢体注射器事故 = 1 金属；肢体原有别的材质仍按累加保留。

## v1.2.2 · 2026-12-19

**1.2.1 实机反馈（客机）**：炮塔 / 枪地雷命中出 7–10 片且混材质；注射器事故有时 1 金属 + 1 其他；正式版员工手枪命中变 5 金属（原版 1–2）；其他客机拔片没拔完就判定拔完、剩下的自己消失。主机日志（`E:\DDEN\DDEN-Server\server\BepInEx\LogOutput.log`）与客机日志只有 1.2.1 的全部 `patched:` 与频道注册，没有异常——问题在补丁叠加与 Together 5.5.9 的内部写值，不是加载失败。

**根因（对照 Together 5.5.9 源码）**
- 炮塔 / 枪地雷（`TurretScript.Shoot`）：受害客机本地原版 `Shoot` 写 `shrapnel = 5` → 本模组 1.2.1 的 `TurretShootPatch` 后置又发一次 `Gain(Bullet)` 请求给主机；同时 Together 自己也有 claim（`TrapClaim.NoteTurret` → `EndShot` → 主机 `AcceptTurret` / `AcceptGun`）→ 主机 `Stolen_ShootApplyDamageLimb` 再写 `shrapnel = 5`。两笔叠加成 9–10；Together 写的那 5 片没有材质记录，`GetVisuals` 的 `ChooseFallbackCategory` 随机回填木/玻璃/金属 → 混材质。
- 员工手枪：`GuardScript.Fire` 也走 `TurretScript.Shoot`，`playerDamageMultiplier = 0.35` → 原版写 `RoundToInt(0.35 * 5) = 2`。1.2.1 的 `TurretShootPatch` 不看原值，一律 `Gain(Bullet)` 4–5 金属。
- 注射器：1.2.1 的 `GetVisuals` / `SetRemote` 在材质记录数少于 `shrapnel` 时用 `ChooseFallbackCategory` 随机补材质 → 多出来的“其他破片”。
- 拔片：Together 的主机 `ShrapnelMinigameSession.shrapnel_locations` 只有 5 个位置，`Init` 用 `5 - limb.shrapnel` 隐藏；>5 时仍只有 5 个位置可拖。主机 `ServerReceiver_ShrapnelMinigame_MovingShrapnel` 只数这 5 个，`num == 0` 就 `Server_EndMinigame` → 客机端小游戏被强制结束、剩余碎片消失。1.2.1 只扩了 `client_shrapnel_owners`，没扩主机的 `shrapnel_locations`。

**修复**
- 新增 `ShrapnelTogetherPatches.cs`：在 `Plugin.Awake` 里 `AccessTools` 取 `Together.TrapClaim`，用 Harmony 手动挂三个主机侧桥：
  - `Stolen_ShootApplyDamageLimb`（炮塔/枪地雷 claim 与 PvP 枪击）：主机上 prefix 哨兵 `-1`，postfix 还原旧值；原值 ≤2 → 新 `SmallBullet`（1–2 金属），≥3 → `Bullet`（4–5 金属）；0 则不加。
  - `ApplyBoomLimb`（爆炸 claim / 主机本地爆炸）：同上，按 `ExplosionParams` 找回 `WorldGeneration.CreateExplosion` 当时判定的来源（`SourceFor`；新增 `TrapClaim.ConsumeMine` → 地雷）；客机本地预测不动。
  - `ApplyGlassLimb`（踩玻璃 claim）：主机上对远端肢体的 claim 直接抑制（不扣伤也不写 5），由有序的 `HandleGroundGlass` 调 `AllowApplyOnce` 跑一次 Together 原版 ApplyGlassLimb（伤害/贴图/音效）后叠 `GroundGlass` 3–5 玻璃；主机本地玩家踩玻璃仍由原 `GroundGlassPatch.Postfix` 处理。这样 Together claim（ReliableUnordered）与本模组请求（ReliableOrdered）谁先到都只扣一次伤。
- `TurretShootPatch.Postfix`：按原版写下的数量选 profile（≤2 → `SmallBullet` 1–2 金属；≥3 → `Bullet` 4–5 金属；0 不加）。联机客机不再发 `Gain(Bullet)` 请求（Together 的 claim 会走主机 `Stolen_ShootApplyDamageLimb` 桥，避免双份）。
- `ShrapnelProfiles` 新增 `SmallBullet`（1–2 金属）；`ShardSource.SmallBullet = 9`（旧值未改）；`ShrapnelNetwork.ServerLoad` 校验上限同步到 `SmallBullet`。
- `ShrapnelState.Reconcile`：每次 `ApplyProfile` / `GetVisuals` 前把材质列表对齐 `limb.shrapnel`（多则从尾部裁、少则用金属补齐）；删除 `ChooseFallbackCategory` 随机回填，`SetRemote` 缺项也固定补金属——不再凭空出现玻璃/木头。
- 新增 `ShrapnelSessionInitPatch`：`[HarmonyPriority(Priority.First)]` 挂在 Together 的 `MinigameMPManager.ShrapnelMinigameSession.Init`，主机侧把 `shrapnel_locations` 从 5 扩到 `limb.shrapnel`（在 `Init` 计算 `5 - shrapnel` 之前），位置按原 5 个基准点抖动复制；`last_shrapnel_movement` 由 `Init` 自己按新长度补齐。这样主机 `FixedUpdate` 广播、`MovingShrapnel` 索引/计数、`ClientReceiver` 的 5 片限制都按实际数量走。
- `ShrapnelNetwork.HandleGroundGlass` 重写为上面的“Together 原版伤害 + profile 叠加”，不再依赖 `recorded == 0 && actual == 5` 启发式。
- `ShrapnelNetwork.CheckBody`：首次见到某肢体时若材质记录数与 `shrapnel` 不符也补一次广播；调试日志。
- `Plugin` 新增 BepInEx 配置 `General.DebugLog`（默认 **true**，本次排查用）：打印每个 gain 的来源/前后数量、广播、客户端收到状态、踩玻璃请求、Together 桥的原值、小游戏位置扩展、巡扫变化等；日志标签 `[ShrapnelVariants]`。
- 版本 1.2.2（程序集 / 文件 1.2.2.0）。
- 验证边界：Release 编译 0 警告 0 错误；DLL 内可见新类型/字符串；**尚未实机**，需验证：炮塔/枪地雷 4–5 金属、员工手枪 1–2 金属、注射器事故 1 金属（若肢体原有别的材质仍按累加保留）、>5 片客机拔片完整、踩玻璃仍扣伤。

## v1.2.1 · 2026-12-19

**1.2.0 客机实机反馈**：只有第一次踩玻璃渣扣肢体的生命与疼痛，之后只出碎片不扣；玻璃渣拔不出来。日志确认六个现代补丁全部挂上（`patched:` 齐全）。

**根因：Together 5.5.9 自己也有一份 GroundGlass 多人补丁（`TrapClaim.GlassHitLocal` 等，位于 `Extras/TrapClaim.cs`），原版 1.1/1.2.0 未纳入考量。**
- 客机每次踩玻璃：Together 本地 `ApplyGlassLimb` 都扣生命/痛并写 `limb.shrapnel = 5`；它同时发 claim 给主机。主机 `AcceptGlass` 只在肢体 `!hasShrapnel` 时再次 `ApplyGlassLimb`，之后每次都跳过加伤却仍 `Publish(netbody)` → 客机的第二次本地扣伤被主机的“只扣一次”状态覆盖回去。这就是“只有第一次扣生命/痛”。
- 拔玻璃：Together 的 `ShrapnelMinigame` 联机补丁假设恰好 5 个碎片对象（`client_shrapnel_owners` 只有 5 个槽、`objects.IndexOf(currentlyHeld)` 作下标）；本模组累积后 `ShrapnelMinigameStartPatch` 会克隆超过 5 个对象，抓第 6 个起下标越界 → `Update` 的 Together 前缀抛异常，拔不出来。

**修复（改与 Together 协作，不再抢它的 GroundGlass）**
- `GroundGlassPatch` 从“整段接管”改为 **快照 Prefix + 调整 Postfix**：`[HarmonyPriority(Priority.First)] Prefix` 只记下 collider 所属 Body 各肢体的 `{shrapnel, pain}` 并返回 true，让 Together（联机）或原版（单机）照常执行。Postfix 对本地 Body 中 `pain` 确实升高（=被玻璃扎中、非靴子/假肢）的肢体，恢复旧 `shrapnel` 再 `Gain(limb, GroundGlass)` → 走本模组的主机权威/客机请求，累积且只记玻璃。
- `ShrapnelNetwork.ServerLoad`：`GroundGlass` 专属 `HandleGroundGlass(plr, limb)`：
  - 主机首次命中：Together 的 `AcceptGlass` 已在主机副本上扣伤并写 5 → 以本模组记录数（0）为底再 `ApplyProfile` 出血/痛由 Together 的首次负责。
  - 主机后续命中：Together 因 `hasShrapnel` 跳过加伤 → 主机副本补扣同款裸足玻璃伤（`skinHealth -= 25..40; muscleHealth -= 20; bleedAmount += 5..20; pain += 80`），把 `limb.shrapnel` 归一为本模组记录数后 `ApplyProfile` 并广播；主机定期健康同步（Together MedicalSync）会带上累计后的 health/pain，使每次踩玻璃都实际扣血并持久。
- `ShrapnelMinigameStartPatch.Postfix`：联机时在克隆额外碎片对象前，把 Together 的 `MinigameMPManager.ShrapnelMinigameSession.client_shrapnel_owners` 动态扩到 `max(list.Count, val.shrapnel)` 个 null 槽，避免抓第 6–N 片时 `Pref​ix` 越界。Together 的联机位置同步只覆盖前 5 个；多出来的碎片由本机照旧模组方式拖动，最终数量/材质由主机巡扫广播统辖。
- `ShardPatchRecover` 登记 `GroundGlassPatch.RecoverPending()`，异常时安全还原快照。
- 版本 1.2.1。
- 部署说明：本模组是单 DLL（贴图内嵌），直接放 `BepInEx/plugins/ShrapnelVariants.dll` 根目录，与游戏内实际布局一致；不再使用 `plugins\ShrapnelVariants\` 子文件夹，避免同 GUID 双份加载。验证边界：Release 编译 0 警告 0 错误；**尚未实机**，需再验客机每次踩玻璃均扣生命/疼痛、碎片仍只玻璃且累加、超过 5 片能拔出、主机与客机数值一致。

## v1.2.0 · 2026-12-19

**实机反馈（客机）**：踩玻璃渣出现混合材质、无法叠加。根因：1.1.0 沿用的旧版 IL 转译器（`Transpiler`/`CodeInstruction`）在当前 HarmonyX 下没有命中——原版仍执行 `limb.shrapnel = 5`（不叠加），而空种类表经 `ShrapnelState.GetVisuals` 的 `ChooseFallbackCategory` 随机回填（混扎）。旧的两个 `ShrapnelMinigameStart/UpdatePatch` 普通 Postfix 能跑。

**重置：弃用旧转译器，全部注入点改为现代 HarmonyX Prefix/Postfix（新文件 `ShrapnelPatches.cs`）**
- `GroundGlassPatch` Prefix 整段接管 `GroundGlass.OnCollisionEnter2D`，唯一改动：`shrapnel = 5` → `ShrapnelNetwork.Gain(limb, GroundGlass)`。
- `CustomItemBehaviourUpdatePatch` Prefix/Postfix：只针对 `lightbulb`，哨兵检测灯泡爆裂 → `Gain(Lightbulb)`。
- `TurretShootPatch` Prefix/Postfix：所有肢体哨兵 → 命中的还原后 `Gain(Bullet)`。
- `SyringeMinigamePatch` Prefix/Postfix：目标肢体哨兵 → 注射事故还原后 `Gain(Syringe)`。
- `WorldGenerationCreateExplosionPatch` Prefix/Postfix：快照比较 → 变值肢体还原并按调用栈判来源 → `Gain(该来源)`。
- `ShardPatchRecover.RecoverPending`：每帧由 `ShrapnelNetwork.Tick` 兜底还原未配对的前缀哨兵。
- 删除旧 `ShrapnelTranspilers`（含旧 `FieldRef`/Label 适配）与旧五个 transpiler 补丁类，以及不再使用的 `ShrapnelHooks`。`ShrapnelVariants.cs` 现保留 `Plugin`、Profile(s)、State 与两个 Minigame 视觉 Postfix 类。
- 版本 1.2.0（程序集 1.2.0 / Assembly 1.2.0.0 / File 1.2.0.0）。
- 验证边界：Release 编译 0 警告 0 错误；类型表确认现代补丁类齐全、旧转译器类消失；未实机（见 README）。

## v1.1.0 · 2026-12-18

从七个月前的试用版 DLL `E:\临时\更多破片-ShrapnelVariants.dll`（程序集 `ShrapnelVariants` 1.0.0，GUID `local.casualtiesunknown.randomshrapnelpieces`）重置为可维护的独立外部模组，并增加多人同步。原作者授权说明：由 AI 制作，无需授权。

**重置**
- 反编译恢复 14 个类（约 700 行）到 `ShrapnelVariants.cs`，修正反编译残渣以适应当前工具链：删除回写的 `[assembly:...]` 属性；`..ctor` 改 `new Rect(...)`；`Object`/`Random` 歧义改用 `UnityEngine.Object` / `UnityEngine.Random`；`Object.op_Implicit(x)` 改为空值比较；`Vector2.op_Implicit` 改 `(Vector3)` 转换；`FieldRef<,>` 改用 `AccessTools.Field(...).GetValue(__instance)`；删当前程序集不存在的 `Label` 复制行；`GetManifestResourceStream` 读取保持原样。
- 内嵌贴图从旧 DLL 按其长度前缀原样提取到 `Resources/Embedded/metalSplinter.png`（1017 字节）与 `glassSplinter.png`（1099 字节），以 `<EmbeddedResource ... LogicalName="..." />` 重构进新程序集。
- 新建 `ShrapnelVariants.csproj`（仓库 `Directory.Build.props` 的 GameDir 等路径，引用 BepInEx / 0Harmony / mscorlib / 游戏程序集 / Together / LiteNetLib / Lumi / CUCoreLib），并入 `CUmod.slnx`。
- `Plugin` 元数据：显示名改 `ShrapnelVariants`，版本 1.1.0；保留原 GUID；`PatchAll()` 改为 `PatchAll(typeof(Plugin).Assembly)`；加软依赖 `CasualtiesMP`；增加 `Instance`、`LogInfo/LogWarning`、空 `Update`（驱动网络层）。
- `ShrapnelHooks` 五个入口统一改走 `ShrapnelNetwork.Gain(limb, 来源枚举)`（单机行为仍是原来的 `ApplyProfile`，但现在按“主机权威/客机请求”分流）。

**新增多人同步（`ShrapnelNetwork.cs`）**
- 单机：本地应用分布。
- 主机/专服：本地 `ApplyProfile` + `BroadcastState` 广播 `{AnyObjectNetId(limb), 数量, 材质列表}` 给 `ServerMain.AllClientIdsExceptHost`。
- 客机：不本地抽随机数；发 `Request{来源, AnyObjectNetId(limb)}` 给主机；收到 `State` 后 `ShrapnelState.SetRemote` 覆盖本地 `limb.shrapnel` 与材质列表。
- `Tick()`：首次可用时（`Chainloader` 有 CasualtiesMP）注册 `Multiplayer.RegisterCustomServerReceiver` / `RegisterCustomClientReceiver`（频道 `shrapnelvariants.shard.sync.v1`，失败 5 秒重试，两个注册各自独立标记）；主机每约 0.2 秒巡扫 `ScavPlayer.AllPlayers` 与本地玩家的肢体的 `shrapnel` 变化，裁剪材质列表并广播（覆盖原版 `ShrapnelMinigame` 抽片导致的减少）。
- 新增 `ShrapnelState.SetRemote(limb, count, categories)`。

**已知验证边界**
- Release 编译通过（0 警告 0 错误）。DLL 含两张内嵌图像数据。
- 尚未游戏内实测：旧版 IL 转译器（`Transpiler` 方法名约定）在当前 0Harmony 下是否全部命中、旧贴图能否被 `ImageConversion.LoadImage` 解码、各来源出新分布、累积超过 5 后的小游戏克隆、客机请求/主机广播实际往返。首次实机日志若某来源仍固定 5 片即该 transpiler 未命中，需要逐个改写为现代前缀/后缀补丁。
- 未实测多人房间；`DebugLog` 目前恒为 false（未接 BepInEx 配置）。
