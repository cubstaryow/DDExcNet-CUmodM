# ShrapnelVariants 变更记录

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
