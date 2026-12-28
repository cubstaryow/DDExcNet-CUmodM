# agent-lead · DSH 协作者记录

## 2026-11-21 · ET-HeatingCageFix → ET-Fix（dev）

**任务**：把 ET 无电池修复合并进 `src/外部mod/ET-HeatingCageFix`，目录/程序集/插件名统一为 `ET-Fix`，并同步编译脚本与文档。

**改动**：目录重命名为 `ET-Fix`；新增 `ETBattery.cs`（无电池可用 + 装电池点灯）；`Plugin.cs` 增加「EnhancedTools 无电池」配置并安装补丁；`CUmod.slnx`、`scripts/build.sh`、`tests/HeatingCageFixTests`、README/AGENTS/CHANGE/docs 同步；版本 1.7.0。

**验证**：`dotnet build src/外部mod/ET-Fix/ET-Fix.csproj -c Release -p:GameDir=...` 通过（0 警告 0 错误）。

**待办 / 交接**：推送由仓库主人用 GitHub Desktop 执行；真实游戏内仍需验收无电池攻击、装电池点灯、加热笼关闭停腐坏/热源、存档与多人开关。

## 2026-11-21 · JDI-DDEN 入库（dev）

- 在 `src/外部mod/JDI-DDEN/` 新建外部模组：`Plugin.cs`、`JDI-DDEN.csproj`（$(GameDir)/$(BepInExPluginsDir) 引用）、README/AGENTS/CHANGE/docs、LICENSE 等；
- 更新 `CUmod.slnx`、`scripts/build.sh`（OWNED + 部署 `JDI-DDEN.dll`）、`src/AGENTS.md`；
- 编译验证通过；GUID `com.dden.jdi`、版本 1.4.0 不变。

## 2026-11-23 · DS Tool Extension 入库（dev）

- 在 `src/外部mod/DS Tool Extension/` 新建外部模组：`Plugin.cs`、`DrillLoopSound.cs`、`DS Tool Extension.csproj`、`zh-CN.json`、`EN.json`、`images/`、README/AGENTS/CHANGE 与许可文件；
- 更新 `CUmod.slnx`、`scripts/build.sh`、`src/AGENTS.md`；
- 第一件装备：实验性钛合金钻机（CCL 物品，1.0.1）。

## 2026-12-19 · ShrapnelVariants 1.2.2

- 客机实机反馈：炮塔/枪地雷 7–10 片混材质、员工手枪变 5 金属、注射器偶发多一片其他材质、客机拔片提前判定结束。
- 根因：Together 5.5.9 自己也在 `Stolen_ShootApplyDamageLimb` / `ApplyBoomLimb` / `ApplyGlassLimb` 写 `Limb.shrapnel`，客机本地 `TurretScript.Shoot` 又触发本模组额外请求；`GetVisuals` 缺材质时随机回填；主机 `ShrapnelMinigameSession.shrapnel_locations` 只有 5 个位置。
- 改动：新增 `ShrapnelTogetherPatches.cs`（主机侧桥接 Together 三个写值方法）、`ShrapnelSessionInitPatch`（Init 前把位置扩到 `limb.shrapnel`）、`TurretShootPatch` 按原版写值选 `SmallBullet` 1–2 金属 / `Bullet` 4–5 金属并在联机客机跳过、`ShrapnelState.Reconcile` 去随机回填、BepInEx 配置 `General.DebugLog`（默认 true）；版本 1.2.2。
- 验证：Release 0 警告 0 错误；DLL 1.2.2.0 含新类型/字符串；已部署到客机与专服 `BepInEx/plugins/ShrapnelVariants.dll` 根目录（1.2.1 备份在 `E:\临时\临时文件\_backup_ShrapnelVariants_1.2.1.dll`）；未实机，待梦角测试日志。

## 2026-12-19 · ShrapnelVariants 1.2.3

- 1.2.2 实机：炮塔/枪地雷 4–5 金属、员工手枪 1–2 金属等正常；注射器事故每次 2 金属（期望 1）。
- 日志：主机 `request source=Syringe ... before=1` → `broadcast count=2`。Together 的 `MinigameBase_EndMinigame_MultiplayerPatch.Server_SyringMinigame_BrokeNeedle` 先写 `shrapnel = Math.Max(shrapnel, 1)`（0→1），本模组请求再 +1。
- 修复：新增 `SyringeBrokePatch` 主机侧快照/还原 Together 断针处理器的 shrapnel 写值（保留 `pain += 20` 与音效），金属片只由本模组 Syringe 请求产生；版本 1.2.3。
- 验证：Release 0 警告 0 错误；DLL 1.2.3.0（36352 B，hash 27E9696F…05F480EC）；已部署客机 + 专服 + dist；1.2.2 备份在 `E:\临时\临时文件\_backup_ShrapnelVariants_1.2.2.dll`；未实机。

## 2026-12-19 · Embedded Shrapnel Overhaul（原 ShrapnelVariants）更名

- 梦角反馈 1.2.3 全部实机正常；要求改名 Embedded Shrapnel Overhaul、版本不变、提交并推送。
- 显示名 / 程序集名 / 项目目录 / csproj / 命名空间改为 Embedded Shrapnel Overhaul（EmbeddedShrapnelOverhaul）；日志前缀 `[Embedded Shrapnel Overhaul]`；版本保持 1.2.3（程序集 1.2.3.0）；GUID、配置、网络频道不变。
- 同步更新 `CUmod.slnx`、README/CHANGE/AGENTS、工作区镜像（`E:\临时\Embedded Shrapnel Overhaul`）与 dist。
- 验证：两工程 Release 0 警告 0 错误；新 DLL 37376 B，hash E29E93F5…A062DA307；已删客机/专服旧 `ShrapnelVariants.dll` 并部署新 `Embedded Shrapnel Overhaul.dll`；旧 1.2.3 备份 `E:\临时\临时文件\_backup_ShrapnelVariants_1.2.3.dll`；反编译临时目录已移入 `E:\临时\临时文件\`。已提交并推送 GitHub（dev）。

## 2026-12-19 · Embedded Shrapnel Overhaul 1.2.4

- 梦角在 `E:\临时\Embedded Shrapnel Overhaul\贴图\` 放了新金属/新玻璃贴图，要求替换模组内嵌贴图并升 1.2.4。
- 仓库与工作区 `Resources\Embedded\metalSplinter.png` ← 新金属碎片.png（1071 B，26×138 RGBA，SHA256 5E161EC2…83B124ECF）；`glassSplinter.png` ← 新玻璃碎片.png（1515 B，26×138 RGBA，SHA256 91A07A2E…CCDDE018）。
- 升版 1.2.4：`ShrapnelVariants.cs` 的 `[BepInPlugin]`/`PluginVersion`，两个 csproj 的 Version/AssemblyVersion/FileVersion=1.2.4.0；README/CHANGE/AGENTS 同步。玩法逻辑、补丁、GUID、频道均未动。
- 验证：仓库与工作区 Release 0 警告 0 错误；DLL 37888 B，FileVersion 1.2.4.0，哈希 D6A28FFE…360ECD54F；DLL 内直接匹配到新金属/新玻璃完整字节，旧两张字节不存在。已部署客机 + 专服 + dist；旧 1.2.3（更名后）DLL 备份 `E:\临时\临时文件\_backup_Embedded Shrapnel Overhaul_1.2.3.dll`，旧贴图备份 `_backup_ESO_1.2.3_metalSplinter.png` / `_backup_ESO_1.2.3_glassSplinter.png`。
- 尚未实机验证新外观；未推送（未要求）。

## 2026-12-20 · Embedded Shrapnel Overhaul 1.2.5

- 按梦角要求：Together 改为真正软依赖；每肢体上限 15；代码审计的高/中优先级全部修掉。
- 新增 `TogetherBridge.cs`（唯一引用 Together/LiteNetLib 类型的文件，全部 `[MethodImpl(MethodImplOptions.NoInlining)]`，仅 Available 后调用）；四个原文件去掉 Together/LiteNetLib 直接引用与 using；`ShrapnelSessionInitPatch` 去类级 Together typeof 属性，改由 `TogetherShrapnelPatches.Install` 在 Available 时反射查找并手动 Patch；`Install` 按名查找类型，分 `BulletInstalled/BoomInstalled/GlassInstalled/BrokeInstalled/SessionInitInstalled`。
- `ShrapnelState.MaxShrapnel = 15` 统一钳制；`Reconcile`/`GetVisuals` 重写（只读不写、-1 不动）；`ShrapnelMinigameStartPatch` 联机预备 15 对象/owner、保持原版可见顺序、假肢贴图不覆盖；`Update` 联机阈值 34；新增 `ShrapnelMinigameEndPatch`；`PruneStale` 清理字典。
- `ShrapnelNetwork`：令牌桶 30/s、来源白名单、距离 20、已满 15 忽略、状态钳 15；每 5 秒 FullSync 重发；爆炸来源 FIFO 256、只算主机/单机 StackTrace、只认 now>prev；`TurretShootPatch` 只哨兵射线候选肢体；PvP 用 `use_pvp_damage_model` 语义。
- 验证：清 bin/obj 全量重编仓库 + 工作区均 0 警告 0 错误；DLL 1.2.5.0，46592 B，hash 5B63BE55…4A40249FF6；已部署客机/专服 `破片大修-Embedded Shrapnel Overhaul.dll` 与 dist；旧 1.2.4 备份 `E:\临时\临时文件\_backup_破片大修-Embedded Shrapnel Overhaul_1.2.4.dll`。未实机，未推送。

## 2026-12-21 · 移除外部模组 ET-Fix

- 按用户要求删除 `src/外部mod/ET-Fix/`（18 个跟踪文件，含 `tests/HeatingCageFixTests/`）；工作区无独立副本。
- 清理 `CUmod.slnx`、`scripts/release.ps1`、`README.md`、README/docs/features/development/release-page/INSTALL/localization-plan/cucorelib-api/cumodm-integration/description-audit、`src/AGENTS.md`、`EMI-CCL-Fix/AGENTS.md`、`agent/agent-cubstaryow.md` 的现役引用；`交接文档.md` 同步；根 CHANGER 加 12-21 移除条目。
- `EnhancedTools.Rewrite` 自身内嵌加热笼修复及对旧独立 ET-Fix 的兼容检测保留未动；历史 CHANGER / agent-lead 旧条目 / Git 旧提交保留。
- 验证：`CUmod.slnx` 全部工程路径存在、`release.ps1` 无 ET-Fix 项、工作树仅预期修改；已推送 `origin/dev`。

## 2026-12-21 · Embedded Shrapnel Overhaul 1.2.6

- 梦角调整分布并新增普通钟乳石破片：MineExplosion 4–5 金属 .6/木 .2/玻璃 .2；TurretExplosion 4–5 金属 .8/木 .1/玻璃 .1；GenericExplosion 木/金属/玻璃各 1/3；其余不变。
- 新增 `StalactiteHitPatch` 挂 `DamagingCrate.OnCollisionEnter2D`：只识别 `BuildingEntity.id == "stalactite"`（普通），Prefix 快照将命中的 limb 的 musckle/skin，Postfix 仅在生命确实变化后 70% 概率 `Gain(limb, ShardSource.Stalactite)`（1–2 片钟乳石破片），不改原伤害。冰 `icestalactite` 暂不触发。
- 新内嵌资源 `Resources/Embedded/stalactiteSplinter.png`（取自 `贴图\钟乳石破片.png`，1769 B，26×138 RGBA，SHA256 A03F2572…A41B3275）；新枚举 `ShrapnelVisualCategory.Stalactite = 3`、`ShardSource.Stalactite = 10`；白名单、材质过滤同步。
- 清 bin/obj 全量重编仓库+工作区 0 警告 0 错误；DLL 1.2.6.0，50176 B，hash 7DBDAE75…9B935912，DLL 内验证三张 PNG 完整字节。已部署客机/专服 `破片大修-Embedded Shrapnel Overhaul.dll` 与 dist；旧 1.2.5 备份 `_backup_破片大修-Embedded Shrapnel Overhaul_1.2.5.dll`。未实机，未推送。

## 2026-12-21 · ESO 1.2.6 补充：钟乳石破片肌肉扣除 ≥15 门槛（版本不变）

- 梦角追加条件：本次普通钟乳石命中实际扣除肌肉健康度 ≥15 点才进入 70% 判定；版本保持 1.2.6。
- `StalactiteHitPatch`：`musleLoss = _beforeMuscle - limb.muscleHealth; if (musleLoss < 15f) return;` 后再 `Random.value < 0.7f`；移除不再需要的 `_beforeSkin`。README/CHANGE/AGENTS 同步。按“15 点以上”取 ≥15f。
- 清 bin/obj 全量重编仓库 + 工作区 0 警告 0 错误；DLL 仍 1.2.6.0，50176 B，新 hash E7FAE3C6…504485762，含 `musleLoss=`/`MinMuscleLoss`。已部署客机/专服/dist；替换前 1.2.6 备份 `_backup_破片大修-Embedded Shrapnel Overhaul_1.2.6_before15.dll`。未实机，未推送。

## 2026-12-22 · DS Tool Extension 1.9.10：修龙域武库版黎明重构钻机回退普通版

- 实机日志：加载 DDEN LoongNova 1.2.8 后，DS 1.9.9 输出「龙域武库版配方依赖的物品不完整，黎明重构钻机配方回退普通版」。
- 根因：龙域武库通过 CUCoreLib `ItemRegistry.Register` 注册四组件（写入 CCL `RegisteredItems`，只有 `Item.GlobalItems` 非空时才立即注入）；BepInEx 逐插件 Awake 时游戏 `Item.GlobalItems` 可能尚未存在/未注入。DS `AllItemsRegistered` 直接查 `Item.GlobalItems.TryGetValue`，于是错误回退。属于加载时序问题，不是龙域武库没注册。
- 修复：DS `AllItemsRegistered` 改用 CCL 公开 `ItemRegistry.TryGetItemInfo(id, out ItemInfo)`（查 vanilla 表再查 RegisteredItems 并可按需补注入）；缺失时额外打印具体 id。未改 DDEN.LoongNova。
- 版本 DS 1.9.10（1.9.10.0）；README/CHANGE/AGENTS、工作区源码与 csproj 同步。清 bin/obj 重编仓库+工作区均 0 警告 0 错误；DLL 72192 B hash 28B562D0…3292C916；工作区 dist 已更新。
- 部署：游戏客机（PID 8160）与专服（PID 13184）仍在运行，两个 `DS Tool Extension.dll`（1.9.9）被映射锁定无法覆盖，已备份 `E:\临时\临时文件\_backup_DS_Tool_Extension_1.9.9.dll`；待关闭后再覆盖安装。未实机，未推送。

## 2026-12-22 · DS Tool Extension 1.9.11：联机卸下龙源心量卡弹回钻机（Together 服务端处理器只认 Resources 电池）

- 实机：DS 1.9.10 + LoongNova 1.2.8 联机，拆黎明重构钻机里的龙源心量卡，客机物品栏闪一下又弹回钻机；单机正常。专服日志反复：`SUS: caused error in Server receiver SERVER_ItemBatteryManipulation (159)` → `System.ArgumentException: The Object you want to instantiate is null.` 堆栈 `Together.PlayerCamera_TryPerformInventoryAction_MultiplayerPatch.Server_ItemBatteryManipulation`。
- 根因：Together 5.5.9 服务端拆电池处理器 `Object.Instantiate(Resources.Load(item2.battery.batteryType), ...)`；龙源心量卡是 CCL 自定义物品无 Resources 预制体 → null → 异常中断，服务端未执行 `UnloadBattery(true)`，仍认为钻机有电池；状态同步回来把客机刚卸下的卡回滚。DS 本地 `DawnDrillUnloadBatteryPatch` 正常（先用 CCL 生成心量卡，所以会闪一下）。
- 修复（仅 DS，未改 Together / 龙域武库）：新增 `DawnDrillBatteryServerFix.cs`，Together 存在时反射找上述 private static 接收器并加 Priority.First 前缀（`object[] __args` 注入，`(knetid)__args[0]`、`NetDataReader`）。在 reader 克隆上预读（`new NetDataReader(reader.RawData, reader.Position, reader.RawDataSize)`，注意 maxSize 是绝对末尾）；只接管 `isLoad=false` + 黎明钻机 + `batteryType==dden.loongnova.dragon-breath-cell` + `hasBattery`；其余 return true 原样放行（装载走服务端已有 `DawnDrillLoadBatteryPatch`）。
- 接管流程复刻原处理器：`ScavPlayer.TryGetPlayerAndNetBodyFromClientId` → `ItemSync.TryGetItemSyncInfo`（internal，反射，重载 knetid/out SyncInfo）→ `ItemSync.CheckIfBodyReachThisItem(SyncInfo, Body, 20f, false)`（反射）→ 工具 tag → CCL `CustomInstantiate` 生成心量卡（继承耐久、收藏）→ `pb.body.AutoPickUpItem(cell)` → `battery.UnloadBattery(true)`。失败保留钻机电池并写警告。`Plugin.Update` 在 `BeltShotgunNetwork.Available` 时调用 `DawnDrillBatteryServerFix.Tick()`（5s 重试安装）；成功日志 `patched: Together server battery manipulation (custom dragon cell unload).`。
- 版本 1.9.11（1.9.11.0）；README/CHANGE/AGENTS、工作区源码与 `交接文档.md` 同步。工作区 csproj 之前被误用仓库版覆盖，已按 sync-ds.ps1 规则重建工作区专用版（绝对路径 + ..\figure\*.png 等资源），工作区与仓库清 bin/obj 重编均 0 警告 0 错误。最终仓库 DLL 75776 B hash 03AB6664C973227C82A0F5CD79F01F1F4261E77E7E77D2EF1879EFE1911D4592。
- 部署：游戏已退出（无 CasualtiesUnknown 进程），已覆盖客机 `BepInEx\plugins\DS Tool Extension\DS Tool Extension.dll`、专服 `server\BepInEx\plugins\DS Tool Extension\DS Tool Extension.dll`、工作区 dist 同名 DLL，三者版本 1.9.11.0 / 同 hash。旧 1.9.10 备份 `E:\临时\临时文件\_backup_DS_Tool_Extension_1.9.10.dll`。未实机，未推送。
- 另查第 1 问（制作黎明钻机掉地后拾取，另一客机仍见在地上，重进才好）：无 DS 侧同步代码参与。掉地源于 DS 物品 `onlyHoldInHands=true`（同旧实验性钻机），原版 `Body.AutoPickUpItem` 只尝试 `FirstEmptySlot()`，非手槽时 `PickUpItem` 条件失败留在原地；制作由 Together `CraftCommit.Commit` 在服务端 `Utils.Create`（CCL 补丁回退到 `CustomInstantiate`）并 `AutoPickUpItem`；拾取由 Together `Body_PickUpItem_MultiplayerPatch` Postfix 调 `MoveCommit.SubmitLive` 同步。专服日志该时段没有 `[inv] move refused ...` 记录，也没有其它相关异常；疑似 Together 的 MoveCommit 同步竞态/丢失（例如 `SubmitLive` 在 `Busy()` 或 `_fromNet > 0` 时静默不提交，或新制作物品的增量库存同步未送达），需开 Together verbose 日志复现确认，非 DS 可改。

## 2026-12-22 · EnhancedTools.Rewrite 1.0.3：升级材料袋恢复 material+bullet、设计图加 material 标签

- 用户要求：小电池/弹壳能进原版材料袋却进不了 ETR 改良/高级/军用材料袋；设计图加 material 标签；版本 1.0.3。先 fetch GitHub origin/dev（到 76da2ef，ETR 在 HEAD..origin/dev 无差异），本地 dev 仍 ahead 4 behind 8，未合并未推送。
- 核对游戏 resources.assets 原版 materialpouch 预制体 Container MonoBehaviour：tagRestriction 原始字符串为 ['material','bullet']。1.1.0 只是自动拾取跳过 bullet，手动仍可放；1.0.2 把三个 ETR 袋限制为只 material 是收窄过度。
- `Source/EnhancedTools/CustomItems.cs`：improvedmaterialpouch / materialpouchadvanced / militarymaterialpouch 的 TagRestriction 改回 `{ "material", "bullet" }`（容量/单件上限/减重不动）；schematic 的 tags 由 `cangetwet` → `cangetwet,material`。物品 id/名称/描述/配方/数值未改。
- `Checks/original-contract.json`：schematic 的标签字符串基线同步为 `cangetwet,material`（Verify.ps1 过滤 material/bullet 的既有规则仍适用）。
- 版本 1.0.3：Plugin.cs BepInPlugin/ModVersion；AssemblyInfo.cs File/Assembly 1.0.3.0、Informational 1.0.3+fixed-recipe-slots；Template/MyPluginInfo.cs PLUGIN_VERSION。README 顶部加 1.0.3 节并更正 1.0.2 的说明；CHANGE.md 顶部加 2026-12-22 节；交接文档 ETR 版本行改 1.0.3。
- 环境无 pwsh：用 `dotnet tool install --tool-path E:\临时\临时文件\pwsh_tool PowerShell --version 7.5.2` 安装便携 pwsh 7.5.2，再在 Git Bash 运行 `PWSH=E:/临时/临时文件/pwsh_tool/pwsh.exe ./build.sh all 'E:/Steam/steamapps/common/Casualties Unknown'`。结果：24,744 项配方断言 PASS、65 项实际 HarmonyX 激活检查 PASS、标准版/单文件版均 0 警告 0 错误，Verify.ps1（含组件 material 标签与升级袋单件上限）/ VerifyDden.ps1 / VerifySingleFile.ps1 均 PASS。输出 dist/EnhancedTools.Rewrite/EnhancedTools.Rewrite（标准）与 dist/EnhancedTools.Rewrite-SingleFile。
- 反编译 1.0.3 标准 DLL 核对：3 处 `TagRestriction = new string[2] { "material", "bullet" }`；`tags = "cangetwet,material"`；标准 DLL 214016 B hash 0BCC7C9549D4E35D7062BA69FB15D1C4B3C8B7849F130DC1441E3F3D13EA1670，单文件 288256 B hash B2A0BAC05734533E0A8012C0576064ED12A8155278405304E25C2D9CADA0600F。
- 部署：游戏已退出；已备份旧 1.0.2 `E:\临时\临时文件\_backup_EnhancedTools.Rewrite_1.0.2.dll`，并把标准版 1.0.3 DLL 覆盖到客机 `BepInEx\plugins\EnhancedTools.Rewrite\EnhancedTools.Rewrite.dll` 与专服 `server\BepInEx\plugins\EnhancedTools.Rewrite\EnhancedTools.Rewrite.dll`（两边都原为标准版 214016 B；版本 1.0.3.0 / 同 hash）。未实机，未推送。

## 2026-12-26 · EMI-CCL-Fix 1.0.2：软依赖守卫、开关后已打开界面重绘、固体产出条件边界

- 代码审查（对照当前 EMI 1.2.0 反编译与 CCL 1.2.1 API）确认并修复：
  - CCL 未安装但 EMI 存在时，旧版仍挂载引用 CCL 类型的两个 Postfix，JIT 抛 FileNotFoundException 打断 EMI 原生逻辑；新增 `CclAvailable()` 反射校验 `CustomItemInfo.Icon/ID/capacity` 与 `ItemRegistry.TryGetCustomInfo(string, out CustomItemInfo)`，不可用时不挂这两个 Postfix，只保留不引用 CCL 的目录重建；重试日志区分未检测到 EMI/CCL 与部分挂载。
  - `Enabled` 切换与 `SetUpRecipes` 后只清缓存/重建索引，已打开的图鉴/合成树不重绘；新增 `RefreshEmiUi()` 反射调用 `EMI.CraftingTreeHud.Active.HandleRecipesRebuilt()`（新挂补丁后也调用）。
  - `capacity<=0` 的固体 CCL 物品 `defaultContents` 非空时 EMI 算出 `+Infinity`，旧 `if (__result > 0f) return;` 漏判；现固体 CCL 一律用 `resultCondition`，液体容器（capacity>0）和普通 ItemInfo 不动。
  - 图标 Postfix 跳过 `ResourceKey.IsLiquid` 的液体资源；Sprite 字段缺失时不再只改颜色；异常留痕不再依赖 DebugLog（每类首次无条件警告，DebugLog 才附堆栈）。
  - 复用 Harmony 实例；部分挂载成功重置重试预算；仅状态变化时打印“已挂载”；DdenDocs 幂等且 DdenSummary 补登记；csproj 移除失效的 `$(BepInExPluginsDir)\CUCoreLib.dll` 重复引用，改用 Directory.Build.props 的 `$(CoreLibDll)`（CCL 1.2.1 现在 plugins/Together）。
- 版本 1.0.2（1.0.2.0）；README/CHANGE/AGENTS、工作区 dist 简介/Nexus 文案同步。
- 验证：清 bin/obj Release 重编 0 警告 0 错误；新 DLL 16384 B hash 0F6D1BDC994E947AAC12F2612629EA281996CC8CA86142E42CAFDFAE8DEA5C54；反编译确认改动；离线探针：1.0.1 无 CCL 调用 Postfix 抛 FileNotFoundException，1.0.2 CclAvailable=False 且不挂载；1.0.2 固体 ∞→0.5，液体 0.5→0.5，vanilla 0.25→0.25。
- 部署：游戏与专服 plugins\EMI-CCL-Fix.dll、工作区 dist 均为 1.0.2.0 同 hash；旧 1.0.1 备份 `E:\临时\临时文件\_backup_EMI-CCL-Fix_1.0.1.dll`。未实机，未提交/未推送。

## 2026-12-27 · ESO 1.0.2：修复拔片后碎片立刻消失、松手后音效不停

- 梦角实机反馈（1.0.1）：碎片拔出来后直接消失，松手后拔片音效仍一直播放。服务端日志同一肢体反复 `WoundSpecialAction` / `session layout ready`（如 wanted=2 连续 6 次），像是小游戏被立刻关掉后重开。
- 根因：1.0.0 布局同步修复里的 `HideMissingPieces` 在线分支每帧把布局内 `0xFF`（含已拔出片）以及布局外对象压到 `y=9000`，与 Together 每 0.065 秒写回的 `shrapnel_locations` 互搏。位置包每次有变化 → Together `last_packet_was_a_change` 保持真 → Postfix 在未手持时把拔片音效音量推向 1；迟到客机本地回退可见下标与主机存活下标不同时，活片可能被藏光，原版 Update 数到 0 直接 EndMinigame。
- 修复：`HideMissingPieces` 改为 `HideOutsideLayout(pool, layout)`，只隐藏 `i >= layout.Length` 的多余克隆对象；布局内已拔出片不再写 9000，位置交给 Together。布局字节扩展（仍 TagLayout=3）：0..3 存活材质、4..7 已拔出保留材质、255 无槽位；`ExtractLayoutBook.TryKind` 统一解码，`HostBridges.RefreshLayouts` 对已拔出片写 `kind+4`，`ApplyLayoutSprites`/在线 `ExtractionTickHook` 对 4..7 只套贴图不计存活。版本 1.0.2（1.0.2.0），GUID/频道/配置/分布不变。
- 验证：清 bin/obj Release 重编 0 警告 0 错误；最终 DLL 55296 B，SHA256 `CF8599522614C12598187B8884CE06D3E567158F3715086CF34D26FDDC137511`；反编译确认 `HideOutsideLayout` 从 layout.Length 起循环、DLL 内无 `HideMissingPieces`；Cecil 核对版本 1.0.2.0、三张内嵌 PNG 哈希不变、9 个类级钩子、只有 `TogetherGateway` 引用 Together/LiteNetLib。梦角日志显示 Together 5.5.9 下 `[ESO] 1.0.2 ready` 且桥接挂载正常。
- 部署：客机、专服、工作区 dist 均已为 1.0.2 同 hash（专服原先进程锁定，关闭后更新并核对）。旧 1.0.1 备份 `E:\临时\临时文件\_backup_ESO_1.0.1.dll`。
- 2026-12-28 梦角确认要测的都测完了；本轮按授权把工作区重写版同步入仓库 `src/外部mod/Embedded Shrapnel Overhaul/`（替换旧 1.2.6 的源码/工程/贴图/文档，`CUmod.slnx` 改指 `src/EmbeddedShrapnelOverhaul.csproj`；仓库版 csproj 改用 Directory.Build.props 路径变量并关闭 InformationalVersion 源码修订后缀）。仓库版重编 0 警告 0 错误；本地源码路径/引用版本不同会得到不同 hash，属正常构建元数据差异。
