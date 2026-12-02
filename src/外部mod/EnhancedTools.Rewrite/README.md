# EnhancedTools.Rewrite（当前构建与配置）

工程已迁入 `src/外部mod/EnhancedTools.Rewrite`。工程文件、程序集及两种交付 DLL 均使用 `EnhancedTools.Rewrite`；原资源名、插件 GUID 和物品 ID 保持不变。来源与归属见 NOTICE.md。

在仓库根目录的 Git Bash 执行：

```bash
bash src/外部mod/EnhancedTools.Rewrite/build.sh all
# 可选：all / standard / single，第二参数为游戏目录
```

需要 .NET SDK 10、PowerShell 7（pwsh，可通过 PWSH 指定程序路径）、游戏及 CUCoreLib 依赖。原 ET 资源已保存在 Resources/Original，无需安装原 ET 才能构建。脚本执行离线检查，不部署游戏。

- 独立资源版：`dist/EnhancedTools.Rewrite/EnhancedTools.Rewrite/EnhancedTools.Rewrite.dll`，同目录保留 images、assets 与原语言文件。
- 单文件版：`dist/EnhancedTools.Rewrite-SingleFile/EnhancedTools.Rewrite.dll`，内嵌全部资源和语言文件。
- 两种版本任选其一，不与原 ET 同时安装。BepInEx 与 CUCoreLib 为依赖，DDEN 为可选配置入口。

深度模式中，当前两件实验性装备（材料袋、腰带）均要求 ET 精密组件 MKII，INT 至少 15。成品 INT 不低于原配方、组件和已核对材料的制作门槛；原始模式不改。

深度优化不再为原本没有“可改造”的成品添加该工具要求，跨级路线同样遵守；原有工具要求仍保留。新增 MKII 组件自身的工具门槛保持不变。重力袋 V2 仅将电路板与两束导线归并为基础电气组件，其余材料恢复原配方数量，不再使用 MKII。结构组件 MKII 改用基础结构组件＋废料块，不再需要大型虫尸，重量为 0.425u（材料总重的一半）。

联机配方模式由主机决定，配置页显示主机状态；客机先应用主机模式再导入配方及编号，本机 cfg 不被覆盖，退出回到主界面恢复本机选择。等待主机配置或协议不兼容时阻止客机制作 ET 物品。各端需要兼容的重写版本，不要求预先设置相同开关，也不强制安装 DDEN。

编译、资源字节检查及自有离线模拟已通过；真实 Unity 菜单、存档和多人连接仍需实测。以下为历史迭代记录，其中旧构建路径、配方数量和手动同步设置说明以本节及源码为准。

---
# MKII 分级与改造门槛（历史记录）

仅作用于 DDEN深度配方优化；原始配方和普通归并模式保持不变。四种基础组件保留，新增四种 MKII，仅深度模式提供 MKII 制作配方。关闭深度模式仍注册物品身份，已有组件可以正常读取。

| MKII 组件 | 制作材料 | INT | 重量 |
| --- | --- | --- | --- |
| 结构 | 基础结构组件＋废料块＋大型骨架 | 11 | 0.675u |
| 缝制 | 基础缝制组件＋大型骨架＋帆布 | 11 | 0.4725u |
| 电气 | 基础电气组件＋加工铜＋小电池 | 11 | 0.49u |
| 精密 | 基础精密组件＋电气 MKII＋钛锭 | 15 | 1.12u |

- MKII 制作需要可改造 2，精密 MKII 需要可改造 4 与工程化 1。重量均为当前制作材料总重量的一半；组件仍无 90% 材料门槛、无自然腐坏。名称跟随语言，暂沿用各自基础组件图标。
- 原来显式的 modification 要求并未被删除；本轮对其他深度装备补齐可改造门槛（基础 1／进阶 2／高阶 4），原来更高的要求保留。改装扳手自身和基础组件不增加 modification 前置，避免制作链自锁。
- 图纸提供 engineering 2，保留其操作条件及掉落行为，不把常见图纸当作高级装备的稀有成本，也不通过大量消耗图纸制造门槛。
- 军用收纳与防护使用加固型组件；实验、电动装备使用电气 MKII；高阶特殊工具与 A.R.U. 使用精密 MKII。恢复 A.R.U. 屏幕／医疗缝线、扳手弹壳／骨架，以及实验材料袋双钛杆等特色成本。关键电池、重力装置和医疗器械仍需实际提供。
- 这轮不再追求把每条高级配方压到个位数：实验材料袋 12 行、腰带 10 行、手术胸挂 9 行、离心机 11 行、A.R.U. 12 行（包括工具／液体），以材料难度匹配功能强度为主。
- 离线检查新增 MKII 无环依赖、改造门槛、工具自举、强装备分级、重量、无耐久门槛；原始恢复和开关锁定检查继续通过。真实平衡、多人和存档仍需实测。

---
# 深度配方优化（2026-12-02）

新增默认关闭的子开关「DDEN深度配方优化」，仅「DDEN覆写」开启时有效。仅未联机主界面可改，进入游戏、加载场景和联机后两项都锁定。配置写在 ET 自身 cfg，不自动同步客机；主客机须使用同一版本和相同设置。

- 总开关关闭：恢复 41 条原始配方。子开关可保留上次选择，但没有效果。
- 仅总开关开启：原有组件归并模式（36 条缩短）。
- 总开关与子开关同时开启：37 条逐条设计的深度配方；维修与浴巾配方保留原逻辑，组件仍为四种且直接使用基础材料制作。
- 额外五条路线：基础材料袋→军用材料袋、基础腰带→轻甲腰带、基础腿包→作战腿包、基础腰包→加固医疗包、基础绷带→硬质绷带。现有中间装备的升级路线仍保留；直达路线额外支付组件／特色材料，并合并跳过步骤的液体总量与工具最高要求，不返还材料。
- 电池、重力装置、特殊晶体、关键医疗器械仍作为前置。精密组件只进入原配方 INT 已达到 15 的装备，避免给普通收纳设备增加 INT 15 门槛。深度模式按装备功能重新平衡原料，不保证与原配方逐项等价。
- 材料与工具合计行数示例：军用材料袋 5、实验腰带 8、手术胸挂 7、实验材料袋 9、离心机 10、自动心脏泵 10。复杂医疗设备保留必要工具和功能前置，不强行删到 8 行。
- 实现在 Source/EnhancedTools/DeepRecipes.cs，原始配方定义不改写。跨级路线在全部配方采集后注册，避免原定义顺序不是升级顺序导致的缺失。
- 离线测试覆盖原始恢复、父子开关、多轮菜单切换、加载／游玩禁改、五条新路线、液体与工具保留以及组件 INT 门槛。真实游戏制作、多人和存档仍待实测。

---
# 当前组件与开关行为（2026-12-02 更新）

以下为最新实现，后文保留前几轮校对记录：

- 组件显示名跟随游戏语言，不再中英文并列。英文 EN、zh-CN 及当前两种维基中文名称的 overlay 内嵌于两种构建。
- 组件材料项 minimumCondition=0，不显示 90% 门槛；rotSpeed=0、decayMinutes=0、decayInfo=0，不自然腐坏。非消耗使用造成的损坏未额外拦截；正常合成仍整件消耗。
- 结构图标去掉管材，仅保留废料板与错位钉子。精密组件新增钛板与透明板叠图，保持源像素尺寸。
- 新增精密组件（钛板、钛杆、加工铜、透明板；INT 15），其余组件 INT 6／5／10。同类至少两项才归并，41 条 ET 配方中 36 条缩短。保留装备前置、工具、液体与原配方 INT；稀有材料也可通过精密组件归并，组件转换会改变材料配比。
- 结构／缝制／电气／精密组件重量分别为 0.35／0.265／0.08／0.75u，是当前原版制作材料总重量的一半。制作配方不会递归引用组件。
- DDEN覆写默认关闭，只能在未联机的 PreGen 主界面修改；最多 0.25 秒应用。无需重启。进入单人、加载场景或联机后面板禁改，手动 cfg 热改也会回到当前生效值。
- 切换经 CCL BeginOwnerRegistration/ClearOwnerEntries 清理并重建 ET 自身配方，重新编号实际列表，不清空其他模组配方。失败时尝试恢复上一个模式。各端开关仍须一致。
- 两种 dist 版本已更新；编译、原资源／组件／语言核验与配方模拟通过。模拟覆盖六次主界面开关、外部配方保留、索引连续、游戏／联机配置锁定；未启动游戏，实际菜单、语言切换、存档和多人仍需验证。

---
# EnhancedTools 临时修复工程

本地反编译恢复 + 小范围修复，不是全新原创实现；原作者代码与资源归属不变。仅供本地核验，暂存 decomp，不加入正式发布或提交。

- 保留原 EnhancedTools 程序集、GUID、物品 ID、注册配方及资源名称。
- 原 ET-Fix 的加热笼修复与无电池修复已直接内嵌到 ET 自身代码（Source/EnhancedTools/Fixes/ 与 HeatingCageFire、CustomLightControl），不再链接 ET-Fix 源码，也不再在本 DLL 中带独立 ET-Fix 插件。
- 实验性材料袋的 batteryWeightMultiplier 改为 float 字面量，保留 0 倍率；减重需同时满足实际装有电池与有电。
- 灯光、充电提示补齐组件缺失检查。修复离心机反编译变量冲突。
- ET 初始化只注册自身补丁；每个补丁类单独应用，某个目标缺失只停用该补丁。

构建：dotnet build decomp/EnhancedTools.Rewrite/EnhancedTools.csproj -c Release -p:DeployOnBuild=false -p:NuGetAudit=false

输出：bin/Release/EnhancedTools.dll。若之后手动试用，只替换 EnhancedTools.dll，原 images、assets、翻译仍需保留；不要同时保留独立 ET-Fix.dll（若检测到它，内嵌修复会自动让位并在日志中提示）。不要将整个 bin 目录复制到游戏。

当前验证：Release 编译；尚未游戏实测，不宣称解决 LES、多人掉帧或所有 ET 缺陷。未修改游戏目录。LES 专服修复仍属于独立 ServerManager.Support。

## 2026-12-02 运行与联机整理

- Source/：原物品与配方及行为源码；Runtime/Integration/：可选 MP 权限接口；Resources/Embedded/：保持原清单名称的内嵌图片；Checks/：资源和注册字符串检查。
- 外部 images/、assets/ 和 JSON 优先从 ../EnhancedTools 引用；该原件目录已移除时从游戏 plugins/EnhancedTools 只读引用，也可通过 OriginalToolsDir 指定。输出保留原路径和文件名；没有重命名资源。
- 自动心脏泵按实际父级穿戴者工作，主机负责模拟；父级变化即时失效，穿戴资格至多每 0.25 秒检查。切换穿戴者或断电取消旧除颤流程。
- 电量耗尽爆炸仅由单机／联机主机执行，避免客机重复创造伤害。通过可选反射委托读取 MP 运行角色，未硬引用 MP。
- 离心机仅在图标变化时调用 CCL 的 SetItemSprite，空闲时不再每帧重复刷新图标。
- 加热笼联机确认沿用原 ET-Fix 的变化触发、批量查询、有界重试与频道/消息格式，不新增逐帧网络消息。

验证：针对本机游戏 1.0.2、CUCoreLib 与 Together 5.5.6 接口编译；Checks/Verify.ps1 校验内嵌资源名称和字节、外部资源路径与字节、物品注册字符串未变。

限制：这是继续重写中的本地实验工程，并非已完成全功能 MP 验收。扳手维修、止血带、离心机使用与存档冷却已改为主机确认（见文末），仍待游戏内实测；本轮不保证解决持续掉帧。原插件的版本身份暂保留，不应以此认定所有端文件一致。不要与原 EnhancedTools DLL 或独立 ET-Fix DLL 同时安装。

## 2026-12-02 内嵌 ET-Fix

- 加热笼：按实例写 decayMultiplier（开 1 / 关 0，不回填耐久）；关闭时不作为通用合成热源；存档沿用 `cagefix` 字段（旧存档的开关状态可直接读取）；联机由客机向主机查询最终状态（频道 `cagefix.state.get.v1` / `cagefix.state.notice.v1`）。状态直接保存在 HeatingCageFire 组件上，不再额外挂 CageState。
- 无电池：增强钛砍刀/钛镐无电池可用（见下节，改为修正 Together 的耗尽判定）；装电池后由 CustomLightControl 自身的短窗口协程补点灯，各端都点亮。
- 加热笼、无电池与装电池点灯修复常驻，不再绑定旧 ET-Fix 开关、额外物品列表或详细日志开关。仅保留 `com.a4kk.enhancedtools.cfg` 的 `DDEN / DDEN覆写`，默认关闭；旧修复配置不再参与判断。
- CUCoreLib 网络与存档上下文直接调用；Together 仍为软依赖，SyncInfo 相关成员用反射获取，缺失时只停用联机确认。
- 已通过无 DDEN 硬依赖的 DdenBridge 接入管理器：仅显示「DDEN覆写」，支持中英文、重启提示；不自动同步其他玩家。
- 成员名 `HeatingCageFire.active` / `SetActive(bool)`、`CustomLightControl.LightOn` / `SetLightState` / `EnableLight` 保持不变。

## 2026-12-02 适配 游戏 1.0.2 / Together 5.5.6

依据：反编译核对 Assembly-CSharp（1.0.2）、CasualtiesMP 5.5.6、CUCoreLib 1.1、HarmonyX 2.9.0。
Together 5.5.6 的机制要点：身体/肢体/耐久由主机模拟并下发；非攻击物品的 useAction 会在使用者（预测）、主机、其他客机各执行一次；
伤口物品 useLimbAction 在使用者（预测）与主机执行；Sound.Play 与 TalkElectronic 只在本机生效；HarmonyX 会执行全部前缀（返回值相与）。

修复的问题：
- 扳手维修：联机时 Together 接管 Body.CombineItems，原补丁与其前缀同时执行，导致“原版耐久转移 + 维修”叠加且主机再转移一次。
  现在单机走 CombineItems 前缀（读取 __runOriginal，Together 接管时不重复）；联机拦截 Together 的 Body_CombineItems：客机只检查并由 Together 发请求（沿用其距离/意识/可合并校验），主机维修后广播结果，发起者看到提示、附近玩家听到音效。
- 渐进式止血带：客机摘下只删本地副本并在客机生成物品，主机上的止血带一直存在（持续阻断出血、12 分钟后缺血伤害与感染）；其他玩家/晚加入者看不到。
  现在主机真实绑上/摘下（补丁 Together 的 OG_WoundSpecialAction，物品交给操作者），客机只放镜像；主机在增减时广播全部止血带，客机据此维护镜像（图标与“摘下”按钮）。
- 离心机：分离液体、生成瓶子只在主机/单机执行（客机生成的瓶子会被 Together 删除）；冷却随物品存档保存（CustomData `centrifugeCooldown`），主机开始冷却时广播给客机。
- A.R.U.：模拟仍只在主机，但原来 2D 提示音在主机播放、佩戴者听不到也看不到语音；现在作为事件广播，佩戴者听 2D 音，其他人在装置位置听到。
- 无电池修复：原版 UseItemInHand 不检查电池，拦住 0 耐久工具的是 Together 的 ItemSync.TooSpentToUse；改为只把目标工具排除出“耗尽”判定，不再抢先调用 useAction（原做法绕过 Together 的攻击往返设置）。装电池点灯不再把空电池的 0 改成 0.001，各端都点亮（耗电由主机按其 lightOn 结算，原先只点亮本地玩家物品会导致客机装电池后主机不耗电）。
- 联机卡顿来源之一：CUCoreLib 1.1 的 ItemRegistry.SetCustomData 每次调用都会让主机排队广播整份 CCL 注册表快照（且快照不含物品 CustomData）。灯光状态等改为 QuietCustomData 静默写入（仍随存档保存），且只在变化时写。

未改动但已核对：潜水绳（与原版攀爬绳相同，攀爬物各端本地生成）、截肢（Together 只在主机执行 Item.DoAmputate）、爆炸（客机被拦截、主机广播）、电池减重、充电提示。
新增联机频道：`enhancedtools.wrench.result.v1`、`enhancedtools.tourniquet.list.v1` / `.get.v1`、`enhancedtools.centrifuge.cooldown.v1`、`enhancedtools.aru.event.v1`（各端需安装同一版本）。

本轮验证：Release 编译 0 警告 0 错误；13 个 Harmony 补丁的目标方法与参数名逐一核对通过（含 Together/CCL 内部方法）；配方引用的物品/液体/品质 id 在 1.0.2 中均存在（engineering/modification 由本模组物品提供）；51 个内嵌资源与外部资源路径/字节一致。
尚未游戏实测，尤其是联机双机流程（维修提示、止血带镜像、离心机冷却、A.R.U. 提示音、加热笼确认）。Sounds/ 与 Resources 路径因缺少资源包未核对。

## 2026-12-02 DDEN 覆写（默认关闭）

用户明确需要减少材料页的零散材料，最终实现为统一中间件，已撤回先前临时的直达配方方案。

- 结构组件：1 面板 + 1 管材 + 1 钉子 + 1 塑料。
- 缝制组件：1 帆布 + 1 细绳 + 1 绳索。
- 电气组件：1 电路板 + 2 导线。
- 开启后，ET 非维修配方中同组零散材料至少 3 件时归并，组件件数为原件数除以该组件基础材料数、向上取整。装备前置、钛材等稀有材料、生化液体、工具与智力要求不改。这是基础材料配比调整，不是逐种材料成本完全等价替换。
- 41 条原配方中 28 条缩短；例如离心机材料／工具行 20→13，探索背包 15→9。只增加 3 条组件制作配方，无递归组件制作链，不增加直达最终装备的配方。
- 默认关闭时保留原配方；开关重启生效，联机各端必须一致。组件身份始终注册以读取已保存组件，但关闭后不提供组件制作配方，也不在原版配方中消耗这些组件。原资源名称不变，新增组件使用 Resources/Components 下的 ET-*.png 错位叠加图标（20×20 透明画布，原素材不缩放），内嵌进 DLL，不加入自然掉落。
- Release 编译、资源核验、DDEN 桥接与配方离线检查通过。尚未实测游戏内材料页、多人制作或新组件存读档。关闭覆写不是卸载原 ET；仍需安装相同重写版本读取新增物品。

校对还包括：获取角色 netId 前检查 SyncBody；止血带查询隔离换层旧回复、最多 3 次失败／超时尝试。
组件显示名为 ET-结构组件、ET-缝制组件、ET-电气组件（同时保留英文名）；存档 ID 保持 dden.et.*。制作与识别 INT 分别为 6／5／10，按游戏 1.0.2 前置链取值：废料立方体 6→板／管／钉 5，绳索 1→细绳 5、帆布 2，加工铜与导线 10（电路板维修 9）。图标来源是原版 resources.assets；结构用 scrapsheet（scrappanel 预制体实际 sprite）+scraptube+nails，缝制用 canvas+string，电气用 circuitboard+bundleofwires，未改原材质资源。

## 单文件构建

额外构建命令：dotnet build decomp/EnhancedTools.Rewrite/EnhancedTools.csproj -c Release -p:SingleFile=true -p:DeployOnBuild=false。输出 bin/SingleFile/EnhancedTools.Rewrite.dll，交付 dist/EnhancedTools-Rewrite-SingleFile/EnhancedTools.Rewrite.dll。默认构建仍输出原目录版。

单文件版把原 55 个外部图片、音效和 JSON 文件原字节内嵌；PluginResources 在此构建中调用 CCL 内嵌图片／音效加载器，语言由当前 CCL 的内嵌 JSON overlay 扫描加载。新增 3 张组件图标也在 DLL 内。无须外置 images、assets 或语言文件，但仍依赖 BepInEx 与 CUCoreLib，不能与原版或分文件版同时安装（GUID 相同）。Checks/VerifySingleFile.ps1 检查原文件哈希、资源引用与内嵌加载调用；未实机验证。
