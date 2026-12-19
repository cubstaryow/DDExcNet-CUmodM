# CUCharacterLib 维护说明

本目录是独立外部库（不属于 DDEN 内部模块），继承仓库操作与授权边界；不强制引用 `DDEN.Shared`。保持程序集/插件名 `CUCharacterLib`、GUID **`net.cucharacterlib`**、版本 **0.3.2**、公开 API 代际 `CharacterRegistry.ApiVersion = 1`；兼容性要求见 [API 文档](../../../docs/cucharacterlib-api.md)。

## 文件入口

- `Plugin.cs`：生命周期、配置绑定、Harmony 安装、CCL body provider 注册、`CharacterSaveCompat` / `CharacterNetwork` 初始化。
- `CharacterDefinition.cs`：公开数据模型（`CharacterStats`、`LocalizedText`、`CharacterDialogueLine`、`CharacterDefinition`）。
- `CharacterRegistry.cs`：公开注册入口（`Register` / `TryGet` / `All` / `Registered`）。
- `CharacterMenu.cs`：选角入口按钮与角色图鉴页、预览文本覆盖、选择状态；`CharacterGalleryHotkeys.cs` 处理 Esc/右键关闭。
- `CharacterPatches.cs`：`PreRunScript`、`PlayerCamera.SpawnCharacter`、`Locale.GetCharacter(string)` 的补丁入口。
- `CharacterRuntime.cs` / `CharacterSession.cs` / `CharacterIdentity.cs`：身份组件、属性/外观应用、身体重建后的本地重套（`CharacterSession.LocalId`）。
- `CharacterSaveProvider.cs`：CCL `IBodySaveProvider`（key `net.cucharacterlib.character.v1`）。
- `CharacterSaveCompat.cs`：Together/QoL 扁平滑槽兼容（反射 `WriteBodyFile` / `TryLoadGame`），含旧档按技能值唯一匹配的兜底。
- `CharacterNetwork.cs`：CCL 网络桥同步（`cucharacterlib.select/state/hello`）与主机扫描/广播；唯一允许反射 CCL 内部 player/body mapper 的地方。
- `CharacterAuthority.cs`：角色级权威 RPC（`cucharacterlib.authority.v1`），扩展通过它注册/请求角色操作。
- `CharacterBoundItems.cs`：角色绑定真实 CCL 物品的发放、归属守卫、丢弃回收与面板检查。
- `CharacterStates.cs`：角色级键值状态，随角色存档保存并经 CCL 推送/快照同步。
- `CharacterCapabilities.cs`：所有自定义角色的声明能力/操作/状态键/绑定物品总览。
- `CharacterDefinitionSync.cs`：通过 CCL `MultiplayerSyncRegistry` 同步静态角色定义占位。
- `CharacterProfile.cs` / `CharacterLoadout.cs` / `CharacterModifiers.cs` / `CharacterTalkerStyle.cs` / `CharacterAbilities.cs` / `CharacterUnlock.cs`：0.3.x 种族开发 API（初始物品、修正档、气泡样式、能力生命周期、解锁/计数）。`CharacterModifiers` 自动应用移速/跳跃，并按 `HeatResistance/ColdResistance`（0..1）缩减 `HandleBodyTemperature` 中 37°C 以上升温/以下降温；**不做 37°C 死锁/温度免疫**，恒定体温等专属规则归角色扩展；其余字段供扩展读取。
- `DdenBridge.cs`：DDEN L1 反射桥（无 Shared 引用）。
- `bin/`、`obj/` 为本地生成文件，不提交。

## 不变量

1. **模板物种 + 身份叠加**：`Body.charType` 永远保持模板值 0/1/2，自定义身份只放在 `CharacterIdentity.CharacterId`；不要改成 `charType=3+`。
2. **稳定身份**：`CharacterRegistry` 重复/空/非法模板只记日志并跳过；ID 发布后不改。存档键 `net.cucharacterlib.character.v1`、网络频道名、cfg 键保持稳定。
3. **依赖**：CUCoreLib 硬依赖；Together/QoL 只允许反射或 `#if` 外的软依赖方式，不硬引用其程序集；`DdenBridge` 不引用 `DDEN.Shared`。
4. **注册时机**：内容模组在 `Awake` 注册；库不支持热重载/注销。选角 UI 在 `PreRunScript.Start` 读取当时注册表。
5. **存档**：原版 `character` 字段保持模板；自定义 ID 只进 CCL payload 与 Together 平滑槽 `CUCoreLib.body`；缺角色时回落模板并告警，不崩溃。
6. **UI**：图鉴用嵌套 Canvas `overrideSorting/sortingOrder=5000`，入口/面板默认锚点在右侧，避免被联机左侧菜单挡住；修改配置键名或默认锚点需同步 API 文档。
7. **联机**：客户端通过 CCL 桥发选择，主机校验已注册 ID 并按 clientId 广播；缺失角色回落模板。`CharacterSaveProvider.IsLocalBody` 用于避开专服逐玩家读档时 `PlayerCamera.main.body` 的临时切换。
8. **本地化**：公开数据模型用 `LocalizedText`（中/英）按 `Locale.currentLangName` 解析；配置页双语由 `DdenBridge` 提供，不改逻辑身份。
9. **角色能力边界**：库只管理自定义角色/种族机制；物品/配方注册直接走 CCL 公开 API。扩展不得自行反射 CCL 内部 mapper、不得自建重复的角色网络频道；角色权威操作走 `CharacterAuthority`，绑定物品走 `CharacterBoundItems`，角色状态走 `CharacterStates`，静态定义走 CCL `MultiplayerSyncRegistry`。
10. **无每帧检查**：绑定物品检查只在打开玩家面板/丢弃/身份清除等事件触发；不得恢复逐帧 `Maintain`。

## 已验证范围

龙主在游戏 1.1.0 / CCL 1.2.1 / Together 5.5.9 / QoL 1.1.9 环境实机确认：图鉴选角、ExText 属性/着色/台词、本地专服联机身份套用、QoL 多人槽位存读档（0.1.3 起）与图鉴 UI（0.1.4 起）可用。改动涉及 Together/QoL 内部方法或 UI 时仍要重新实机验证；不要只凭编译通过下结论。
