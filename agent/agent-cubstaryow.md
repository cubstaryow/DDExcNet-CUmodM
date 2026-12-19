# cubstaryow 协作者维护说明

本文件属于cubstaryow协作者使用的agent维护说明。公共协作入口见 [根目录agent.md](../agent.md)，其他协作者使用自己的说明，不将本文件自动视为所有人的个人工作约定。文中未作链接的源码路径以仓库根目录为基准。

先读 [玩家入口](../README.md)、[文档索引](../docs/README.md)、[当前功能](../docs/features.md) 与 [构建检查](../docs/development.md)。描述与代码冲突时先核对源码，记录证据，不沿用历史结论。

## 角色分工（2026-11-22 用户定）

cubstaryow 名下有两位 agent 在同一个仓库工作，分工如下（同一身份，不同执行者）：

| 执行者 | 只做什么 | 不做什么 |
| --- | --- | --- |
| **DeepSeek（cubstaryow）** | 上传（`git push` / Release 附件）、打包（`scripts/release.ps1`、产物与校验、发布说明成稿）、文案编辑（README / docs / 发布说明 / 变更记录）、工作目录整理（构建产物、过时反编译与废弃工具，不含删源码） | 代码修改与功能实现（用户当次明确允许时才可动代码） |
| **ChatGPT（cubstaryow）** | **代码修改与功能修复**、必要编译测试及**文档校对** | 默认不做上传、打包与文案编辑；当次用户明确指定的任务按当次授权执行 |

要点：

1. 一位执行者不要替另一位改其负责范围内的产物：DeepSeek 不擅自改代码逻辑，ChatGPT 的代码改动由 DeepSeek 负责打包与文案同步是允许的。
2. 两边的改动都以 **用户当次指令** 为准；本文件是默认分工，不是禁止事项清单。
3. 交接时在 `CHANGE.md` 记录改了什么、验证到什么程度，另一方可据此打包或校对。
4. 无论哪一方：不动游戏进程、不碰他人模组文件、不 force push、不擅自改 remote 或合并 master。

请求归属速查：

| 请求 | 归属 |
| --- | --- |
| 修 bug / 加开关 / 改逻辑 / 功能实现 | **ChatGPT**（DeepSeek 仅在用户点名时参与） |
| 打包 / 出 1.x 发布包 / 同步发布说明 | DeepSeek／其他负责发布的agent |
| 改 README / 文档整理 / 措辞统一 | DeepSeek |
| 文档校对（对照代码检查文档是否准确） | **ChatGPT** |
| 清理目录 / 删过时反编译与工具 | DeepSeek |
| git push / 上传 Release | DeepSeek／其他负责上传的agent；本次文档校对后的push已获用户明确授权 |

## 目录约定

- 项目根目录：L:\github\game\CUmod。
- decomp为只读反编译参考，docs为文档，agent为多agent协作说明；我们使用agent/agent-cubstaryow.md。
- 最终编译交付统一放dist/<版本>/；bin/obj仅为编译中间产物，不作为最终交付位置。打包、上传和文案默认由其他agent负责。

## 工作边界

- DDEN组件独立版本：Shared 2.0.1（API v1）、管理器2.1.0、MPfix 1.8.0、性能跟踪器2.3.1、增强0.2.1-alpha、存档编辑器2.0.1-alpha、UnitListMgr 0.1.2-alpha、LoongNova 1.1.0；各csproj独立维护，不再统一升号，见[版本契约](../docs/component-versions.md)。DDExcNet发布包仅六个DDEN产物（含Shared）；ET-Fix／JDI-DDEN独立版本，不随包发布，不把Unity引擎版本当游戏版本。
- Git操作以用户授权及仓库工作流程为准；在 `dev`提交经过检查的相关文件，获准后普通推送 `origin/dev`。不force push、不改remote、不替用户合并master、打tag或创建Release。不要把一次任务的授权推广到无关任务。
- 写入L盘需依照工具权限申请执行；不要把工具权限失败误判为仓库bare或擅自修改git配置。保护用户已有改动，不用reset/clean丢弃内容，不用无差别add把无关文件带入提交。
- 不提交 `bin/obj/dist/artifacts/decomp/backup`或商业游戏／第三方依赖。反编译仅阅读结论，不复制他人实现。
- **发布包只含 DDEN 六个组件**（公共层 / 管理器 / 多人修复 / 性能跟踪器 / 存档编辑器 / 物品工具）；独立外部模组「ET-Fix（ET 加热笼修复）」不随包发布，本机部署仍会带上它供联调，但不进 dist。
- **外部模组冻结（2026-11-22 用户定）**：`src/外部mod/` 下的 ET-Fix、JDI-DDEN 版本号、代码、文档一律不主动变更；只有用户当次明确点名某个外部模组时才动，且不动另一个。DDEN 及其子模块的版本号自身独立维护。
- **不跑 UITEST（2026-11-22 用户定）**：不默认启动游戏做 UITEST / SELFTEST 冒烟；只做编译与离线检查，用户明确要求验证界面时才启动，跑完确认 `BepInEx/config/cumod.uitest` 已删除。
- 不停止用户游戏。部署前确认已退出；只处理列明的自有文件，不创建插件备份，不碰其他模组，不通配删除plugins目录。不在未授权时改真实存档／配置。
- 源码及脚本MPL-2.0，资源／名称／世界观按LICENSE-ASSETS；保留归属。世界观文案放资源文件，不放源码字符串。

## 目录与契约

`src/AGENTS.md`规定DDEN模块约束；独立外部模组在 `src/外部mod/<名称>/`，ET修复读 [专属AGENTS](../src/外部mod/ET-Fix/AGENTS.md)。DDEN内部模块通过Shared `IDdenModule/DdenHub`接入，外部L1通过public static桥，不强制引用公共层。

管理器入口必须先识别 `config:`、`ext:`、`extconfig:`再找内部模块。外部“配置”始终显示配置项，自定义功能页另有入口。列表高度按实际内容计算，滚动成对结束并在异常时清理。

## 描述必须准确

1. 无芯片核心问题是“主机开无芯片，客机仍有芯片”；同步实际规则与本地玩家，不是仅改HUD／名牌。30秒watchdog核对缓存值；客机另有20秒主动请求。
2. 伤害修复只补主机漏乘的世界伤害倍率（方块/单位/角色肢体三条分支）。主机重跑使用攻击客机的远端角色状态，不使用主机自己的种族／力量，不保证状态副本相同。
3. **激进上报与穿戴兜底已于 v1.7.1 后剔除**（备份 `decomp/backup-aggressive-wear/`），不要再加回来或写成现有能力；不能写“所有敌人／所有伤害已修好”。
4. 区分构建、离线模拟、菜单绘制与真实多人验收。未测项明确写出，不承诺零开销或必定恢复。
5. README与界面面向玩家；技术细节进入docs。旧结论归入history并标过时，不与当前手册并列；当前状态见CHANGE与description-audit。

## 实现不变量

- 无芯片：主机真值来自 `Mp.HostUnchipped`；客机一起更新world、RunUnchippedLock与本地ScavPlayer。
- 伤害：`BlockDamageRelax`仅补hostOwnDamage后交回原判定；不要恢复已删除的BlockDamageRatio或工具耐久同步。单位AttackInfo复制后改字段，不把世界倍率乘到击退。
- 合成：CCL正常结果优先；作用域内主机结果为空才兜底一次，不抢前缀生成、不克隆现存物品。娱乐赠品独立。
- 穿戴兜底已剔除（见上）；物理保险只管实际丢弃，不全场扫描、不挪位置。
- 离场卡顿：**已剔除，不再尝试**（该广播清理方案实测无效，v1.7.1不再尝试此项修复）。`GhostItemRelay` 与 `RelayGhostItems` 已从 MPfix 移除，源码备份在 `decomp/backup-ghostitems/`；不要用按坐标猜副本、冻结/抬升/全场搜索等旧思路重做。
- Together：当前核对5.5.5；客机FixInvSync重试补丁已按用户要求移除，不再恢复。
- 面板：只经管理器打开，默认F11，冲突向F10～F1查找，F12留给Steam；物品轮盘快捷键保留。
- 名称：只改显示，不改SteamID／逻辑名／存档身份；只用游戏字库，缺字 `?`，不加系统字体兜底。
- 主机权威配置：临时生效层，不覆盖本机cfg；仅主客机均采用才锁客机，退出恢复。缺依赖限制本机和主机临时值。
- 编辑器：只改用户字段，未知节点原样保留；items/itemComponents成对处理；保存检查外部修改及QoL忙，原子写＋备份。cheatedSave仅显式修改，不能宣称保证平台成就。
- 性能：基础跟踪器零Harmony补丁；用户于2026-11-24明确要求的独立增强模块可安装纯计时Harmony钩子，默认关闭，不改逻辑／参数／异常／网络；步／帧只反映调度，准确计时缺失显示不可用；详细统计默认关，手动导出日志，等待／数量是线索而非根因证明。

详细原理、构建命令和验收清单分别在features、development、各工具中，不在本文件重复存旧文档。管理器、MPfix与性能跟踪器已实现双语，后续范围见 [localization-plan](../docs/localization-plan.md)。

## 物品与工具描述规范（2026-11-25 用户定）

- 玩家物品描述保持简洁：先写装备位置／工具类别，再写核心用途、容量、专用耗材限制及必要的伤害、速度、消耗。示例：腰部装备，可飞行，提供缓降，提供6u的工具挂载。仅接受龙域-龙源心量卡。缓降：每秒消耗0.5单位能源；飞行：每秒消耗8单位能源。
- 不在描述堆叠存档、网络认证、实现原理、测试状态与重复操作解释；技术细节进入维护文档，操作放独立提示。保留现有简洁描述的语气，不为统一格式改写无关物品。
- 安装提示简短、随实际状态更新：空槽“可安装电池：龙域-龙源心量卡”，已装“龙源心量卡就绪：1000/1000（100%）”（数值动态变化）。物品名称与说明只改显示，不改ID、存档键、配方身份及网络字段。
- 基础伤害与间隔明确是基础值；最终伤害及挥速仍受原版角色、世界规则等影响。文案与实际代码同步更新，不保留过时消耗或容量。

## 协作者记录

### 2026-12-19 · loongnovaCharacter 扩展角色原型（decomp）

- 新增 `decomp/loongnovaCharacter/` 实验工程（不纳入仓库/`CUmod.slnx`）：依赖 CUCharacterLib 0.1.4 + DDEN.LoongNova（运行时反射，无编译期 LoongNova 引用）；角色 ID `dden.loongnova.character`，GUID `com.dden.loongnovacharacter`，0.1.0。
- 实现/近似实现：12/12/12 属性与 1.5 成长、图鉴文案/29 条中英台词；嗜血（LateUpdate 心情护栏，只放行生食、LoongNova 营养恢复、长老击杀 +40）；龙之体质（食物回调前后快照回滚伤害）；龙之心智（销毁 MindwipeScript）；龙化原液半量饮用效果；吐息（RecipeItem 品质匹配虚拟木块 + UseItem 跳过，供应 dragonization/smelting/heatsource）；龙之爪（unarmed 伤害/结构伤害 ×1.5、冷却 ×0.75、clawHealth 不磨损）；无芯片（仅单机强制 WorldGeneration.unchipped）；适应之龙躯（RES>22：禁断肢/失明/缺颚、原生护甲减伤 ×2、强恢复）。
- 验证：`dotnet build decomp\loongnovaCharacter\loongnovaCharacter.csproj -c Release` 0 警告 0 错误；**未部署到游戏、未启动游戏**，需实机验收。限制与折算见 `decomp/loongnovaCharacter/README.md`。
- 后续补充（0.1.0 内）：图鉴立绘改用龙主提供的「疑惑」图（`assets/portrait.png` RGBA 透明底 + 原始 webp 备份，内嵌资源 `LoongNovaCharacter.assets.portrait.png`，`CharacterDefinition.Portrait` 加载）；`Tint` 改为白色；`AppearanceTicks` 通过反射调用 `SkinSyncMod.SkinApplier.ApplySkinToPlayer(parentRoot, "幼龙云", -1)`，每 0.5s 检查 `GetAssignedSkin`，被覆盖时重套本地玩家「幼龙云」皮肤（不改皮肤模组 CurrentSkin；联机远端同步未验证）。重新构建 0 警告 0 错误，DLL 已含内嵌立绘资源；未部署、未启动。
- 修正（按龙主指示，不做 SkinSync 联动）：移除对 SkinSyncMod 的反射调用；`AppearanceTicks` 改为直接扫描 `BepInEx/plugins/CustomSprites/幼龙云` 的 Body/Head PNG，按原版贴图文件名匹配并替换本地玩家 Limb/TailScript/FacialExpression 的 Sprite（PPU 8、中心轴、`LNC:` 前缀标识，0.5s 重套；未实现配件/翅膀/血液/菜单/伤口面板替换）。重新构建 0 警告 0 错误；未部署、未启动，联机与全肢体匹配需实测。
- 修复实机“角色面板不显示”：日志 `Failed to patch bool Body::Attack(AttackInfo atk, int slot): Parameter __claw does not contain a valid index`。`DragonClawAttackPatch` 的跨 prefix/postfix 状态参数改为 `__state`；`Plugin.Awake` 拆开补丁安装与角色注册的 try/catch，补丁失败不再阻断注册/隐藏 CUCharacterLib 入口。构建 0/0，已把修复版 DLL（hash `347D78EB0146`）复制到客户端与专服 `BepInEx/plugins/CUCharacterLib/loongnovaCharacter.dll`；未启动游戏。
- 追加隐藏/新效果：龙胃（`Vomiter.Update` 前后置清零 `vomitTime`）；龙躯隐性（权威端 `internalBleeding -= 8/s` 不论 RES；`Body.Update` 前后置与 Tick 清零 `strokeAmount`）；`[变温物种]` 体温恒定 37°C（并写入图鉴 Quirks）；自动解锁 LoongNova 全部配方（`RecipeKnowledge` 强制 Stage=2/SupplyCrate=true/Smelter=true；postfix `RecipeUnlocks.Allows` 为本角色恒 true；prefix `Recipe.get_visible` 对本角色 LoongNova 配方恒 true）。构建 0/0；DLL hash `53273A59F4CB` 已复制到客户端与专服 `BepInEx/plugins/CUCharacterLib/loongnovaCharacter.dll`（游戏未运行）；未启动游戏，需实测。

### 2026-12-19 · CUCharacterLib 与 ExText 入库、API 文档

- 把 `decomp/CUCharacterLib` 迁入 `src/外部mod/CUCharacterLib/`，补齐 README/AGENTS 并登记到 `CUmod.slnx` 与 `src/AGENTS.md`；删除 `decomp/characterlib-dist` 残留。`ExText` 仅为测试夹具，保留在本地 `decomp/ExText`，不纳入 src/解决方案/仓库。
- 新增 `docs/cucharacterlib-api.md` 并登记到 `docs/README.md`、`docs/character-lib-plan.md`；覆盖公开 API、图鉴 UI、配置/DDEN L1 桥、运行时、CCL body provider + Together/QoL 扁平滑槽存档兼容、联机频道与限制。
- 验证：`CUCharacterLib` 从 `src` 新位置 Release 构建 0 警告 0 错误；`CUmod.slnx` 全解决方案构建成功（0 警告 0 错误）；本地测试夹具 `decomp/ExText` 以新项目引用构建成功；新文档相对链接无缺失；未改代码逻辑、未启动游戏、未重新部署。

### 2026-12-19 · 自建角色库 CUCharacterLib 调研（仅文档）

- 新增 `docs/character-lib-plan.md` 并登记到 `docs/README.md`，在 `docs/custom-character-plan.md` 建立互链；核对 CCL 插件结构/注册表/存档/本地化/网络能力，以及本机已装插件与公开生态先例（ScavLib、ScavSetLib、GSR 通用框架、Gunsaw Genetics、Sawian Constructor、CasUnkGetSomePersonality 等）。
- 结论：库可行；推荐“模板物种 + 身份叠加”（charType 保持 0..2，自定义身份用字符串 ID 由库维护），避免硬编码数组/switch、Together 0..2 夹紧、卸载变 Dune 和多模组抢补丁；待龙主定 UI 方案、CCL 依赖、联机范围与命名。未改源码、未构建、未启动游戏。

### 2026-12-19 · 自定义角色可行性调研（仅文档）

### 2026-12-19 · loongnovaCharacter 与 CUCharacterLib 按优化方案适配（0.1.1 / 0.1.5）

- 按 `docs/loongnova-character-optimization-plan.md` 实施：CUCharacterLib 0.1.5（API v1）新增 `CharacterIdentity` O(1) 活跃索引与 `CharacterRuntime.TryGetId/Is/GetActiveBodies/IsLocalBody/IsAuthoritative`、`OnClear`、`BodySpriteResolver`；Tint 跳过 `Item` 子树并记录原色还原；联机 `select` 增加 `explicitClear`、客机不再隐式空覆写；网络委托缓存/分配缓冲/离线清理；存档 early-return 与静态 provider；台词字典与缓存列表；图鉴详情滚动、卡片缓存、`LogMenuLayout` 默认 false。
- loongnovaCharacter 0.1.1：QualityToken 改世界作用域禁用态哑元并清理（不再 `Utils.Create`/`DontDestroyOnLoad`），`RecipeAccess` 缓存与 Together CraftCommit 上下文；反射/FieldRef 缓存、Body.Update 三合一；MoodGuard 仅权威端、长老仅死亡且世界存在时对 45u 内龙裔发放/放行；原液按 Body 队列隔离并按 100mL 基准按量折算、权威端应用并 PushHealth（注射路径有意不改）；食物接入 LoongNova `SolidFoodNutrition.TryValue`、静态快照复用、补 bloodVolume/stamina/energy；34 张幼龙云皮肤贴图内嵌 DLL + `BodySpriteResolver` 原生管线（本机/远端）与外部目录覆盖配置；单机 unchipped 退出/销毁恢复；配置项 `Appearance/SkinDirectory`、`Rules/AutoUnlockRecipes`、`Rules/UnchippedInSinglePlayer`、`Rules/ExtraRawFoodIds`；删除 4 条冲突台词（剩 25 条）。
- 验证：`CUCharacterLib` 0.1.5 与 `loongnovaCharacter` 0.1.1 Release 构建均 0 警告 0 错误；DLL 内嵌 35 个资源（34 皮肤 + 1 立绘）。**未实机验证**；DdenBridge L1 配置页、纯规则单元测试、AlwaysUnlocked 过滤与面板分辨率自适应未完成。游戏运行中时不覆盖 DLL，部署状态见最终回复。
- 全台词替换补充：审计游戏单参数 `Locale.GetCharacter(string)` 全部 86 个键（原版 84 个字面键 + `bleeding`/`bleedingheavy`），另补 `Locale.GetPauseQuote` 8 类与玩家 `Talker.Talk(string)` 的 4 个硬编码气泡。CUCharacterLib 0.1.5 增量新增 `CharacterDefinition.DefaultDialogue`（缺键兜底，不再回落原版）、`PauseQuotes`、`TalkReplacements` 与 `LocaleGetPauseQuotePatch`、`TalkerRawTokenPatch`；`loongnovaCharacter/Content.cs` 为全部 86 键 + 8 暂停 + 4 气泡写入龙裔专属中英台词（键集合脚本核对无缺失）。两端重新构建 0/0，尚未覆盖运行中的游戏目录，未实机验证。
- 部署：游戏退出后已将 CUCharacterLib 0.1.5（hash `FF74DE8FB737`）与 loongnovaCharacter 0.1.1（hash `1E035409F010`）复制到客户端与专服 `BepInEx/plugins/CUCharacterLib/`；四份文件哈希各自一致。未启动游戏。
- 后续反馈修正（loongnovaCharacter 0.1.1，CUCharacterLib 不变）：① `CorpseScript.OnDestroy`/`OnWillRenderObject` 快照回滚龙裔的尸体挖掘/目击惩罚（与原版沙丘同效）；② 生食反胃：`FoodTraits` 进食标记 + `Vomiter.Vomit()/VomitBlood()` 前置拦截，阻止生食回调内直接呕吐（配合既有 `sicknessAmount`/`vomitTime` 清理）；③ 体力消耗 20%：`Body.HandleBody`、`Body.Jump`、`Body.Attack` 以净减少量缩放（drain ×0.2，regain 不变；未覆盖离散道具/小游戏/锻炼扣体力）；④ `weightVisualOffset=5f` 使显示基准 50→55kg（机制仍按 weightOffset）；⑤ 修正 `exhausted` 台词不再声称需要睡眠（该键由 stamina 触发，tired/verytired 才由 energy 疲劳触发）。构建 0/0；部署状态见本轮回复。
- 吐息品质合成修复（0.1.1 内）：放弃隐藏虚拟木块（QoL `ReachableItems` 重新按真实可达池匹配、Together `CraftCommit.BuildClaims` 要求 `ItemSync`，虚拟哑元两者都过不了）。新增 `BreathTool.cs`：用 CCL `ItemRegistry.Register` 注册真实零重量不可交易物品 `dden.loongnova.character-breath`（龙裔吐息，qualities dragonization 100000 / smelting 500 / heatsource 500，DropPool.None），用 `CustomInstantiate.InstantiateReturn` 创建并由 `AutoPickUpItem` 随身携带，每帧把 condition 回满 1（制作扣除后立即恢复），`OnClear` 时销毁；移除 `QualityTokenMatchPatch`/`QualityTokenUsePatch` 与 `CraftCommit` 上下文 hook。构建 0/0，待实测 QoL+Together 下 UI、主机自造与客机代造。
- 吐息改为自定义槽位装备（0.1.1 内）：BreathTool 改为 `wearable=true, desiredWearLimb="UpTorso", wearSlotId="dragonkin_breath", wearableVisualOffset=-1000`，`category="tool", tags="tool", ToolProperties`（伤害12/结构12/冷却0.4/耗体力0.3），`EnsureEquipped` 用 `Body.WearWearable` 佩戴（旧背包物品自动迁移，躯干缺失回落背包重试），不占普通背包槽；图标/`WornSprite` 用 LoongNova「龙」物品的 `dden.loongnova.dragon` 缓存贴图（`dragon_cloud.png`，内置同图兜底）；`Body.DropItem(Item/int)` 与 `DropWearable` 前置拦截龙裔持有时的丢弃，`OnClear` 销毁并释放槽位。构建 0/0；部署状态见本轮回复。
- 反馈再修正（0.1.1 内，hash `F901A1534830`）：① 饮用/食物反胃对齐沙丘：`Body.HandleBody` 后置 `sicknessAmount = 0f`（既有 `vomitTime=0` + 进食直接呕吐拦截保留）；不复制沙丘 `Eat` 的 `charType==2 && foodType==2` 禁食分支，模板 charType=0，果实/叶片/餐食仍可食。② 移除 DropItem/DropWearable 拦截；吐息改为临时容器式归属回收：`BreathTool` 以 `Item -> 所属龙裔 Body` 绑定，Maintain 每帧保留身上（装备/背包）物品并回满 condition，离身到地面/他人则销毁并由 EnsureEquipped 补发新的；`DoPickupCheck/AutoPickUpItem/PickUpItem/WearWearable/UseItem` 前置仅所属龙裔可用；每 0.25s 扫 `Item.allItems` 清理未跟踪地面旧件；OnClear 仍销毁所属物品。③ 物品显示名「龙裔特质 / Dragonkin Trait」，内部 id 不变；品质新增 `hammering 100000`、`cutting 100000`（连同 dragonization/smelting/heatsource 共五项）；图标仍 LoongNova `dden.loongnova.dragon` 的 `dragon_cloud.png`。④ 图鉴 Quirks 温度描述最终改为 `[恒温物种] 不受任何温度影响。`（英文 `[Homeotherm] Unaffected by any temperature.`）；用户确认保留恒温 37°C 机制，仅不写进描述。构建 0/0 并已复制到客户端/专服；未实机验证。
- 文案更新（hash `5F817798379F`）：`[龙裔特质]` 描述改为「吾为龙族，为何需要使用效率低下的工具？」，英文 `[Dragonkin Trait] I am a dragon; why would I need to use inefficient tools?`；仅文案，构建 0/0 并同步两端。
- 日志排错与事件驱动（0.1.1 内）：客户端日志 77 条 Together 报错栈指向 `BreathTool.EnsureEquipped → Maintain → Plugin.Update`：生成早期无 SyncBody 时每帧 `WearWearable` 触发 `ItemGetContainerInfo: NetBody has no SyncBody`、KrokV5 `ChangeSync`/`BagPlace` 异常。已删除 `BreathTool.Maintain()` 逐帧调用及每帧 `Item.allItems` 扫描，新增 `PlayerPanelOpenPatch`（`PlayerCamera.ToggleWoundView` 后置，关闭→打开时）→ `BreathTool.OnPlayerPanelOpened()`：仅权威端执行一次 `CleanupDropped`（保留所属龙裔身上的件，销毁地面/离身旧件）+ 本地龙裔 `EnsureEquipped` 补发/佩戴 + `UpdateWearables`。生成/读档/战斗/合成都不再检查发放；构建 0/0，部署状态见回复。
- 丢弃即时回收：新增 `Body.DropItem(Item)` 后置（覆盖 `DropItem(int)` 内部转发）与 `Body.DropWearable(Item)` 后置；不拦截丢弃，原版落完地后由 `BreathTool.OnItemDropped` 在权威端本地龙裔上立即销毁地面那份并 `EnsureEquipped` 补发/佩戴新的、刷新 `UpdateWearables`；打开面板检查保留兜底。构建 0/0；游戏运行中（PID 16580）尚未覆盖部署。
- MP 两人看不到龙裔特质排错（0.1.1 内，hash `C97A2FA1D231`）：客户端日志 `network state: running=True, server=False, client=True`，`applied character ... client 1`，无任何 `breath-equipped`/`breath-tool-carried`；确认客机因 `Traits.Authority()==false` 不发放，主机面板又只查本地 `PlayerCamera.main.body`，远端龙裔无人生成。修复：新增 CCL 频道 `dden.loongnova.breath.v1`；主机 `RegisterNetwork()` 注册 `MultiplayerBridge.RegisterServerHandler(Channel, (uint sender, JToken packet)=>...)`，用反射 `MultiplayerApi.TryGetBodyFromClientId` 找 sender 对应 Body，`CleanupDropped()+EnsureEquipped(body)` 并刷新；客机开面板/丢弃时 `MultiplayerApi.RequestServer(... callback)` 触发，回包后 `UpdateWearables()`；主机本地仍走面板权威检查，主机对远端身体丢弃直接回收重发。构建 0/0；客户端当前已部署旧事件版 `3EE6CFE6E794`、专服目录旧 `5F817798379F`，游戏运行中（PID 18096）新 DLL 未部署；需主机与客机两端都更新。
- 面板范围与撬锁爪甲（部署 hash：CUCharacterLib `AE76C497B7F2`、loongnovaCharacter `B2B6D1A9FFE5`）：① CUCharacterLib `CharacterRuntime.RefreshWoundView` 增加 `view.body` 必须等于传入本地 `Body` 的门槛，并缓存 `_lastWoundTarget` 以在从他人面板切回自己面板时重新套用本地标签；他人（含其他龙裔）健康面板不再显示「龙裔」。② 新增 `LockpickClawWearPatch` 后置 `LockpingMinigame.Update(List<RaycastResult>)`：对龙裔只回滚 `clawHealth` 的撬锁磨损（原版 `clawHealth -= 15f`），保留 `limb.pain += 20f` 与其它疼痛/失败反馈；`Body.Attack` 爪甲无损逻辑保持。两端构建 0/0，已同步客户端与专服目录；未启动实机验证。
- 部署约定（用户明确）：以后不再每次自动复制到专服（及游戏插件目录），构建产物只输出到 `dist/`；当前 CUCharacterLib `AE76C497B7F2` 与 loongnovaCharacter `B2B6D1A9FFE5` 已归档到 `dist/CUCharacterLib/`。
- 角色能力收口（CUCharacterLib 0.2.0 / loongnovaCharacter 0.1.2，dist hash：CUCharacterLib `00472963B74A`、loongnovaCharacter `78C272FCCE7C`；只归档 dist，未部署游戏/专服）：新增 `CharacterAuthority`（角色级权威 RPC `cucharacterlib.authority.v1`，按 characterId+op 注册，单机/主机同步执行、客机 RequestServer，sender→Body 由库内 CCL mapper 解析，protocol v1/限流/payload 上限/统一 ok/reason，内置 `@bound.ensure`）；`CharacterBoundItems`（绑定真实 CCL 物品生命周期：权威生成佩戴、仅归属角色可用、丢弃即时回收重发、玩家面板检查、身份清除清理，无常驻每帧，取代扩展 BreathTool 的网络/守卫/面板/丢弃代码）；`CharacterStates`（角色级 JToken 键值状态，随 CharacterSaveProvider payload 可选 `"states"` 保存/恢复，权威 Set 推送给所属客机、客机应用角色后请求快照，频道 `cucharacterlib.states.v1`）；`CharacterCapabilities`（RegisterAbility/Get/GetAll 汇总所有自定角色的声明能力、权威操作、状态键、绑定物品）；`CharacterDefinitionSync`（CCL `MultiplayerSyncRegistry.RegisterModule("cucharacterlib.characters.v1")` 静态角色定义占位同步，本地真实注册可替换 placeholder）；`CharacterRuntime` 公开 `IsMultiplayerActive/TryGetBodyForClientId/TryGetClientIdForBody/GetPlayerBodies/TryGetLocalBody`，CCL 内部 mapper 反射只保留在 `CharacterNetwork`。扩展 BreathTool 仅保留 CCL 物品注册（品质/工具/图标）并 `CharacterBoundItems.Register` 申报，Content 不再挂 OnClear，Plugin 移除 RegisterNetwork，扩展内已无 CCL 内部反射；Plugin 注册龙裔能力目录。参考了 DDEN.Shared/Mp、LoongNova WeaponService/NetworkAccess、MPfix MpChannels 的请求-回包/限流/发送者映射写法，但未新增对它们的依赖，也未把游戏通用框架纳入库。两端 Release 构建 0 警告 0 错误；未实机验证。
- 龙裔不用凡俗工具/枪械（loongnovaCharacter 0.1.3）：仅新增 `DragonkinRefusesMundaneToolsPatch` 前置 `Body.UseItemInHand`；龙裔当前手牌为非 LoongNova 工具/枪械（tags gun/tool、category tool 或 autoAttack=true；排除 dden.loongnova. 前缀/CCL owner 为 com.dden.loongnova 或本扩展、排除原版天然 claws）时跳过其 useAction 并反射调用 `Body.DoUnarmedAttack` 回落龙爪；不碰 Body.UseItem、useLimbAction、Body.Attack、Pickup/Wearable/Drop/存档。能力目录登记 mundane-tool-refusal。构建 0/0；只归档 dist，未实机验证。
- 种族开发 API（CUCharacterLib 0.3.0；dist：CUCharacterLib `DE8C4D6C0E60`、loongnovaCharacter `4852E42A92A5`，只输出 dist，未实机）：参考 GunsawGenetics（SpeciesData/CustomSpeciesData/GGBodyBase/GGApply/BodyStartPatch/物种能力清单）与 SawianConstructor（CustomCharacter 字段/character.json 解锁、初始物品、自定义属性/效果分层）的做法，新增 ① `CharacterProfile.cs`：`CharacterStartItem`、`CharacterModifierProfile`、`CharacterTalkerStyle`，CharacterDefinition.StartingItems/Modifiers/TalkerStyle，公开 `CharacterRuntime.TryGetDefinition`；② `CharacterLoadout`：新档首次应用仅权威端排队，等 Body.slots 就绪后 CustomInstantiate+AutoPickUpItem 发放（读档不重发，Count≤50，失败/超时记日志）；③ `CharacterModifiers`：公开 Get，移速/跳跃倍率通过 Harmony 后置自动乘到 Body.actualMaxSpeed/actualJumpSpeed；其余字段为扩展规则读取的数据契约；④ `CharacterTalkerStyles`：颜色/字体/字号在身份套用与 Talker.Start 后自动应用；⑤ `CharacterAbilities`：CharacterAbility.OnAttached/OnDetached/TickAuthority/TickLocal + Register(characterId, abilityId, factory)，只遍历激活实例，异常按能力记一次，并汇总进 CharacterCapabilities；⑥ `CharacterUnlock`：RegisterRule/IsUnlocked/MarkUnlocked/ResetUnlocked/Record/GetCount（PlayerPrefs 全局键；未自动挂游戏事件、图鉴尚未按解锁过滤）。Plugin.Update 增加 CharacterLoadout.Tick/CharacterAbilities.Tick。两端 Release 构建 0 警告 0 错误；未做实机/自动化测试；不含完整自定义技能系统/额外肢体/自定义骨架/Loadout 随机池。
- 温度免疫接入通用修正（CUCharacterLib 0.3.1 / loongnovaCharacter 0.1.5；dist：CUCharacterLib `DFA4185B382F`、loongnovaCharacter `1F4A4C0E0200`，只输出 dist，未实机）：核对游戏 `HandleBodyTemperature` 发现 `GetTotalInsulation` 只缩放环境 Lerp，不能靠 100% 耐热/耐寒本身免疫代谢/出汗/直接温度改动；给 `CharacterModifierProfile` 增加 `TemperatureImmunity`，`CharacterModifiers.IsTemperatureImmune` 在显式 true 或 HeatResistance≥1 且 ColdResistance≥1 时成立；新增 `CharacterTemperatureImmunityPatch` 在 `Body.Update` 前后置将 `temperature=37f`、`tempDiffFromNormal=0`。龙裔 `Content.Modifiers` 设 `TemperatureImmunity=true, HeatResistance=1, ColdResistance=1`；删除 HiddenTraits.Tick 与 BodyUpdateUnifiedPatch 中裸 `temperature=37f` 赋值（恒温机制改由库统一处理，扩展保留体重/反胃等专属规则）。构建 0/0。
- 温度边界修正（用户明确 lib 不做 37°C 死锁，只做角色耐受；CUCharacterLib 0.3.2 / loongnovaCharacter 0.1.6；dist：CUCharacterLib `4A05BC71C4C7`、loongnovaCharacter `541127DA6E8E`，只输出 dist，未实机）：移除 `CharacterModifierProfile.TemperatureImmunity`、`IsTemperatureImmune` 与 `CharacterTemperatureImmunityPatch`；改为 `CharacterTemperatureResistancePatch` 后置 `Body.HandleBodyTemperature`：按前后净变化，37°C 以上升温部分乘 `1-HeatResistance`、以下降温部分乘 `1-ColdResistance`（0..1 clamp）；不是 37 锁，不碰其它直接体温写入与后续判定。龙裔恢复自身扩展的恒温 37°C 规则（HiddenTraits.Tick 与 BodyUpdateUnifiedPatch 前后置），Content.Modifiers 不再声明温度免疫/耐性。构建 0/0。
- 傲然拒绝与标点规范（loongnovaCharacter 0.1.4）：`DragonkinRefusesMundaneToolsPatch` 改为取消整个 `UseItemInHand`（不再调用 `DoUnarmedAttack`，不进入攻击/冷却），并通过 `Body.talker.Talk` 说 `吾不屑于使用人类的小玩意`（英文 `I disdain these little human trinkets`，同 body 2 秒节流）；仍只拦非 LoongNova 的 held tool/gun 的 UseItemInHand，其他路径不变。Quirks 新增 `[龙之傲慢] 不屑于使用人类工具，即使祂的力量被世界压制。`，能力目录加 `draconic-pride` 并更新 `mundane-tool-refusal`。标点规则按用户澄清：游戏内所有台词（BuildDialogue/DefaultDialogue/PauseQuotes/TalkReplacements/拒绝气泡）不加双引号，且 `SpeechZh/SpeechEn` 去掉末尾 `。`/单个 `.`（问号、感叹号、省略号保留）；图鉴描述中幼龙云直述（`[龙裔特质] “吾为龙族，为何需要使用效率低下的工具？”`）加双引号；Description 与 `[龙之傲慢]` 等第三人称描述不加且句号照常。构建 0/0；只更新 dist，未实机验证。

- 新增 `docs/custom-character-plan.md` 并登记到 `docs/README.md`；核对 `decomp/game-20261215`、`decomp/together-559`、`decomp/ccl-121`、`decomp/SkinSyncMod` 与 `src/DDEN.LoongNova`。
- 结论：无现成角色注册接口，LoongNova 无角色实现；单机可用 Harmony 补丁做原生第四角色或皮肤式角色，联机需另适配 Together 的 0..2 夹紧。未开工、未改源码、未构建、未启动游戏。
