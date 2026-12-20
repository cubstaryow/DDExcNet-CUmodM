# CUCharacterLib（实验性）

面向《Casualties: Unknown》模组作者的**自定义角色库**，基于 CUCoreLib 1.2.1。角色模组只需在 `Awake` 里注册一个 `CharacterDefinition`，即可获得角色图鉴选角、原版预览文本/属性、角色身份存档、联机同步与读档恢复；**不改写游戏原生 `charType`**。

> 版本 **0.4.4**，API v1（向后兼容增量），插件 GUID `net.cucharacterlib`。当前仍是实验性组件，不随 DDEN 套件默认构建/打包；接口与行为变动以 [API 文档](../../../docs/cucharacterlib-api.md) 为准。

## 依赖

- BepInEx 5（`netstandard2.1`）。
- **CUCoreLib 1.2.1**（`net.cucorelib`，硬依赖）：存档 provider、本地化/资源与联机桥。
- Together 5.5.9 与 QoL 1.1.9 为**可选**：库通过反射兼容多槽位存档与联机选角；不硬引用这两个程序集。
- 没有 DDEN 时照常工作；有 DDEN 管理器时通过 L1 反射桥（`CUCharacterLib.DdenBridge`）交出配置页。

## 安装

把构建出的 `CUCharacterLib.dll` 放到 `BepInEx/plugins/`（可放子目录），并安装角色模组。所有联机端与专服都需要安装库和对应角色模组；缺少角色模组的一端会回落到模板物种。

测试夹具 `ExText` 只用于本地验收，放在 `decomp/ExText`（不纳入仓库、不对外发布），不要把它当正式内容安装。

## 功能范围

- 角色注册：`CharacterRegistry.Register(CharacterDefinition)`；ID 唯一、启动期注册、重复/非法定义记录日志并跳过。
- 活跃身份索引：`CharacterIdentity` 启停时维护 `Body -> CharacterIdentity` 与按角色 ID 分组的 O(1) 查表；`CharacterRuntime` 新增公开查询 `TryGetId` / `Is` / `GetActiveBodies` / `IsLocalBody` / `IsAuthoritative`；`CharacterDefinition` 新增 `OnClear` 与 `BodySpriteResolver`（原生外观管线，本地与远端身体通用，跳过 `Item` 子树）。
- 模板物种叠加：`Template` 取 `experiment` / `milky` / `dune`，游戏本体与 Together 始终只看到模板 `charType`(0..2)；自定义身份用字符串 ID 挂在 `CharacterIdentity` 上。
- 选角界面：角色选择界面右侧的入口按钮 + 独立角色图鉴（可滚动立绘卡网格、详情、成长倍率、完成/使用原版，Esc/右键关闭）；原版名称/描述/属性预览同步覆盖。
- 外观：`Tint` 只给角色本体 `SpriteRenderer` 着色（跳过穿戴/手持 `Item` 子树，并在清除时还原原色）；`BodySpriteResolver` 可按原版 Sprite 名替换 Limb / TailScript / FacialExpression；图鉴立绘支持 `Portrait`，没设时用模板物种立绘按 `Tint` 着色。
- 台词：`Dialogue` 覆盖 `Locale.GetCharacter(string)` 的本地玩家台词键。
- 存档：CCL body provider（`net.cucharacterlib.character.v1`）+ Together/QoL 扁平滑槽兼容（`WriteBodyFile` 写回、`TryLoadGame` 恢复）；没有身份键的旧存档可按唯一匹配的技能值推断。
- 联机（尝试实现，已在本地专服 + QoL 槽位实机验证）：CCL `MultiplayerBridge` 频道 `cucharacterlib.select/state/hello`，主机按 clientId 维护并广播角色身份，客机套用到对应身体；身体被 Together 重建后 0.25 秒内自动重套。

## 配置

`BepInEx/config/net.cucharacterlib.cfg`（也可在 DDEN F11 管理器的 CUCharacterLib 配置页修改）：

| 配置项 | 默认 | 说明 |
| --- | --- | --- |
| `Menu/ShowPanel` | true | 是否显示选角界面的“自定义角色”入口按钮 |
| `Menu/PanelAnchorX` | 0.665 | 入口按钮水平锚点（0=最左，1=最右），下次进选角界面生效 |
| `Menu/PanelAnchorY` | 0.72 | 入口按钮垂直锚点（0=最下，1=最上），下次进选角界面生效 |
| `Debug/LogMenuLayout` | false | 把 CharSelect 层级写进 BepInEx 日志，便于调 UI 位置（0.1.5 起默认关闭） |

0.1.4 已移除自动测试用的 `Debug/AutoSelectFirst` 与 `Debug/AutoStartRun`。

## 0.1.5 优化摘要

- P0：免染穿戴物 + 原色还原；O(1) 活跃身份索引与公开查询 API；`OnClear`；`BodySpriteResolver` 原生皮肤管线；修复联机客机以隐式空选择覆写主机读档角色（`explicitClear` 协议字段，旧客机隐式空值也不会覆盖已有分配）。
- P1：`CharacterNetwork` 强类型委托缓存、复用分配快照缓冲、清理离线 clientId；`CharacterSaveCompat` 优先复用 CCL 已恢复身份、复用静态 provider；`RefreshLocalBody` 仅在身体/身份/WoundView 变化时刷新物种名；台词字典 O(1) 查表并复用缓存列表。
- P2：图鉴详情区（描述 + 癖好）可滚动；卡片按注册版本与语言缓存复用；`Debug/LogMenuLayout` 默认改为 `false`。`AlwaysUnlocked` 过滤与面板分辨率自适应仍未实现。

## 0.2.0：自定义角色能力管理与同步

本库只负责**自定义角色/种族**边界内的机制；物品注册、配方、内容定义直接使用 CCL 公开 API。新增文件：

- `CharacterAuthority.cs`：角色级权威 RPC（`cucharacterlib.authority.v1`）。按 `(characterId, operation)` 注册 handler；`Request` 单机/主机本地同步执行，客机走 CCL 请求-回包；主机以 sender→Body 校验角色身份；包含协议版本、payload 上限、按 sender 限流与统一 `ok/reason` 回包。内置 `@bound.ensure`。
- `CharacterBoundItems.cs`：绑定真实 CCL 物品的生命周期（生成/佩戴/仅归属角色可用/丢弃即时回收重发/玩家面板检查/身份清除清理）。扩展只调 `Register(characterId, itemId, slotId, ...)` 申报；`BreathTool` 等不再自己写网络请求、丢弃守卫或每帧检查。
- `CharacterStates.cs`：角色级 JSON 键值状态，`Set` 仅权威端并推送给所属客机，客机在角色应用后请求一次快照；状态随 `CharacterSaveProvider` payload 的 `"states"` 保存/恢复（旧档无此字段照常读取）。
- `CharacterCapabilities.cs`：角色能力总览，汇总声明能力、权威操作、状态键、绑定物品；`GetAll/Get` 供 UI/诊断查询。
- `CharacterDefinitionSync.cs`：通过 CCL `MultiplayerSyncRegistry.RegisterModule("cucharacterlib.characters.v1", ...)` 同步静态角色定义；客户端缺角色模组时得到 `IsNetworkPlaceholder` 占位定义，本地真正注册会替换占位。
- `CharacterRuntime` 新增公开 `IsMultiplayerActive`、`TryGetBodyForClientId`、`TryGetClientIdForBody`、`GetPlayerBodies`、`TryGetLocalBody`；CCL 内部 mapper 反射只保留在 `CharacterNetwork.cs` 一处。
- 修正 `CharacterRuntime.RefreshWoundView` 只改本地自己面板（前文）；0.2.0 未变。

## 0.3.0：种族开发通用扩展面

> **0.4.0 自定义模板槽位**：`CharacterDefinition.SlotId` 默认等于角色 Id；`CharacterTemplateSlots.Register(slotId, "experiment"|"milky"|"dune")` 可声明逻辑槽位的物理底模，`Template` 留空即按槽位解析（默认 experiment）。角色逻辑/存档/联机身份一律用 CharacterId/SlotId，不再用 `Body.charType` 识别种族；不把 charType 改成 3+（Together `ClampChar`/存档会夹回 0..2）。

> **0.3.3 绑定物品发放时机**：`CharacterBoundItems.QueueEnsure` 在 `CharacterRuntime.Apply` / `ApplyRestored`（角色进图、换角色、读档恢复身份）时调度；权威端等身体槽位就绪后直接 `EnsureOnAuthority` 创建并佩戴，失败每 0.35s 重试至 20s；客机只对自己的本地身体每隔 1s 发权威请求，看到已佩戴即停止。`Plugin.Update` 调 `CharacterBoundItems.Tick`，无待发放队列时零开销；打开玩家面板仍保留兜底检查。

- `CharacterProfile.cs`：新增 `CharacterStartItem`、`CharacterModifierProfile`、`CharacterTalkerStyle`，`CharacterDefinition` 增加 `StartingItems`、`Modifiers`、`TalkerStyle`；`CharacterRuntime.TryGetDefinition` 公开。
- `CharacterLoadout.cs`：新档首次套用角色时由权威端发放 `StartingItems`（等背包槽就绪；读档/重复应用不重发，最多 50 个/项，失败记日志）。
- `CharacterModifiers.cs`：`Get(body)` 返回修正档；库自动应用移速/跳跃倍率到 `actualMaxSpeed`/`actualJumpSpeed`；`HeatResistance/ColdResistance`（0..1）作为角色耐受度，在 `HandleBodyTemperature` 后置按比例缩减 37°C 以上升温 / 以下降温（100% 表示对应方向的该来源变化全部抵消，不是 37°C 硬锁，也不修改其他直接温度来源或全部体温判定）；其余字段作为统一数据契约供扩展规则读取。0.3.2 修正边界。
- `CharacterTalkerStyle.cs`：气泡颜色、字体/字号应用到本地与远端身份；`Talker.Start` 后置与身份套用后刷新。
- `CharacterAbilities.cs`：`CharacterAbility` 生命周期（Attached/Detached/TickAuthority/TickLocal），`Register(characterId, abilityId, factory)`；只在激活实例上调度，无注册时零开销，并汇总进能力目录。
- `CharacterUnlock.cs`：解锁规则/已解锁标记/事件计数（PlayerPrefs 持久化）；`Record/GetCount` 目前需扩展或后续事件桥调用，选角 UI 尚未按解锁过滤。
- 边界：不含完整自定义技能系统、额外肢体、自定义骨架/prefab、随机 Loadout/UsedOnSpawn；这些仍由角色扩展或后续 API 负责。
- 0.1.5 后续修正：`CharacterRuntime.RefreshWoundView` 现在只在该 `WoundView.view.body` 就是本地玩家 `Body` 时覆盖 `speciesText`；查看其他玩家（即使对方也是龙裔）的健康面板时不再改写对方名字/种族标签。切换查看目标后会重新应用本地面板标签。

## 0.4.3：通用规则下沉与稳定性修正

- **通用规则由修正档自动消费**：新增 `CharacterModifierProfile` 字段 `HungerRateMultiplier` / `ThirstRateMultiplier` / `StaminaDrainMultiplier` / `MoodFloor` / `NegativeMoodLossMultiplier` / `OrdinaryMoodGainMultiplier` / `NauseaImmunity`，库自动补丁 `BaseHungerRate`、`BaseThirstRate`、`HandleBody`/`Jump`/`Attack` 体力净消耗、`HandleBody` 反胃清零；`HungerThirstRateMultiplier` 也正式接入饥渴两轴。全部默认中性，不影响非自定义角色。
- **`CharacterMood`**：通用心情护栏（`Track` / `AllowGain`），权威端按修正档缩放普通正向与负向变化并执行下限，双端 `LateUpdate` 钳下限；只跟踪声明非中性心情参数的身体。扩展不再各自实现 `MoodGuard`。
- **身份生命周期修正**：切换/清除时恢复 `Tint` 颜色与 `BodySpriteResolver` 替换的 Sprite，调用旧定义 `OnClear`；空闲 `CharacterIdentity` 原地复用（不再依赖延迟到帧尾的 `Destroy`）。`RefreshLocalBody` 使用 CCL 本地身体解析器。
- **联机与绑定物品**：`CharacterStates` 快照请求标记先登记后发送，应答校验角色 ID 与会话标记，过期回包丢弃；会话结束重置标记。修复 `CharacterBoundItems.CleanupDropped` 的重复移除越界，并要求绑定槽位内确为该绑定物品。`CharacterNetwork` 待广播读档身体 60 秒过期。`CharacterCalculations.EvaluateAndPublish` 返回真实发布结果。

## 0.4.4：尸体惩罚免疫自搓守卫

- 新增 `CharacterModifierProfile.CorpsePenaltyImmunity`（默认 false）与 `CharacterCorpseGuard`：原版 `CorpseScript.OnDestroy/OnWillRenderObject` 与可选 Together `CorpseScriptMultiplayerRewrite.OnDestroy/SlowUpdate/OnWillRenderObject` 执行前快照 `happiness/sicknessAmount/eyeScareTime`，执行后与 Finalizer 只恢复惩罚字段。**全程不修改 `Body.charType`**；龙裔 0.1.20 已删除原先借用 Dune `charType=2` 的三个补丁类与扩展侧 Together 反射安装。
- 保留原方法里的音效、掉落、评论、去敏与注视行为；原版/扩展的 Dune 分支不再被“借用”，破坏尸体台词按原版条件恢复播放。生肉（黄色肉块 `experimentflesh` 等）心情惩罚仍由扩展 `FoodTraits` 的角色快照事务回滚 + 肉食加成处理，不涉及 `charType`。

## 构建

从仓库根目录执行（继承 `Directory.Build.props`；换游戏路径用 `-p:GameDir=...`）：

```powershell
dotnet build src\外部mod\CUCharacterLib\CUCharacterLib.csproj -c Release -p:DeployOnBuild=false -p:UseSharedCompilation=false -p:NuGetAudit=false -nodeReuse:false
```

本工程已加入 `CUmod.slnx`（`/src/外部mod/`），但不在 `DDExcNet.slnf` / `DDEN.Build.slnf` 默认构建范围内，也不随 DDEN 套件发布。

## 相关文档

- [CUCharacterLib API 文档](../../../docs/cucharacterlib-api.md)
- [自定义角色 Mod 交接状态单](../../../docs/character-mod-handoff.md)

## 授权

代码遵循仓库根目录 [LICENSE](../../../LICENSE)（MPL-2.0）；如引入美术/文本资源，按根目录 [LICENSE-ASSETS](../../../LICENSE-ASSETS) 与 [NOTICE](../../../NOTICE) 保留归属与授权。
