# `loongnovaCharacter` 与 `CUCharacterLib` 优化适配方案

> 本文档为只读调研成果，汇总对 `decomp/loongnovaCharacter`（v0.1.0）与 `src/外部mod/CUCharacterLib`（v0.1.4，API v1）的源码审计结论，并结合 `src/DDEN.LoongNova` 与 `decomp/game-20261215/Assembly-CSharp.decompiled.cs` 核对接口与游戏原生行为。
>
> **约束前提**：
> 1. 本文档仅提出方案，**不修改任何源码**。
> 2. `CUCharacterLib` 的所有改动必须严格遵守其架构不变量：`Body.charType` 始终保持模板物种 `0/1/2`、GUID 保持 `net.cucharacterlib`、保持 `ApiVersion = 1` 向后兼容、不引入对 `Together` / `QoL` / `DDEN.Shared` 的编译期硬引用。

---

## 一、`decomp/loongnovaCharacter` 优化与适配方案

### P0-1：`QualityToken` 的 `DontDestroyOnLoad` 实体 `woodcube` 隐患
- **现状与问题**（`Traits.cs:358-400`、`Patches.cs:343-356`）：
  1. `QualityToken.Ensure()` 通过 `Utils.Create("woodcube", new Vector2(0f, 12000f))` 创建真实世界物品，并调用 `UnityEngine.Object.DontDestroyOnLoad`，但未禁用 `Item` 组件（`_token.enabled` 仍为 `true`）。
  2. 返回主菜单（`PreGen`）或切换世界时，`WorldGeneration.world` 为 `null`，残留的 `DontDestroyOnLoad` `Item.Update()` 会每帧抛出 `NullReferenceException`；同时该实体永久滞留在 `Item.allItems` 中，在 Together 多人模式下还会向网络层注册一个位于 `y = 12000` 的游离物品。
  3. `QualityTokenMatchPatch` 仅检查 `PlayerCamera.main.body` 是否为龙裔，在联机主机侧为远端龙裔玩家判定制作配方时无法提供吐息品质；同时仅补丁了 `RecipeItem.GetMatchingItem`，未覆盖部分配方批量扫描路径。
  4. `HiddenTraits.cs:65` 中同时检查了 `"loongnova.dragonization"` 与不存在的冗余 ID `"dden.loongnova.dragonization"`（`DDEN.LoongNova` 实际常量为 `Registration.DragonQuality = "loongnova.dragonization"` 与 `SmelterRegistration.SmeltingQuality = "loongnova.smelting"`）。
- **优化方案**：
  - 放弃 `Utils.Create` + `DontDestroyOnLoad`，改为按当前世界生命周期创建的**禁用态哑元 `Item`**（`enabled = false`、`HideFlags.HideAndDontSave`，确保不进入 `Item.allItems` 也不参与物理/网络同步），在世界卸载或主菜单切换时销毁清理。
  - 在 `RecipeItem.GetMatchingItem` / `RecipeItem.UseItem`（以及必要时的 `Recipe.GetItemsForRecipe`）中改为按当前制作发起者的 `Body` 判断身份，兼容联机主机代判与客机预览。
  - 清理 `HiddenTraits.cs:65` 中冗余的 `"dden.loongnova.dragonization"`，统一对齐 `DDEN.LoongNova` 实际品质常量。

### P0-2：热路径每帧全局程序集反射与重复组件查询
- **现状与问题**：
  1. `Body.Update` 挂载了 3 个独立补丁（`BodyUpdateTrackingPatch`、`HiddenBodyBeforePatch`、`HiddenBodyAfterPatch`，位于 `Patches.cs:28-36, 390-412`），每个补丁对场景中每一个 `Body` 每帧调用 `Traits.IsOurs` -> `GetComponent<CharacterIdentity>()`。
  2. `HiddenTraits.Tick()`（`HiddenTraits.cs:18-50`）每帧调用 `UnlockLoongNovaRecipes(body)` -> `Traits.LoongType("RecipeKnowledge")` -> `AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == ...)`，每帧枚举全部已加载程序集、分配 `AssemblyName`、执行 3 次 `GetField` 与 3 次装箱 `SetValue`。
  3. `DragonStomachPatch`（`Patches.cs:370-388`）在 `Vomiter.Update` 的 Prefix 与 Postfix 上每帧两次调用 `GetComponent<Body>()` + `GetComponent<CharacterIdentity>()` + `FieldInfo.SetValue(0f)`（float 装箱）。
  4. `Traits.BodyStatus` / `Traits.LimbStatus`（`Traits.cs:73-107`）每次饮用或处理状态时都重新扫描 `AppDomain` 并执行 `MakeGenericMethod`。
  5. `LoongRecipeVisibilityPatch`（`Patches.cs:414-425`）在高频调用的 `Recipe.get_visible` 上重复执行 `GetComponent<CharacterIdentity>()` 并线性遍历 `recipe.items`。
- **优化方案**：
  - **一次性反射缓存 / 强类型委托**：在启动期或首次命中时缓存 `DDEN.LoongNova` 程序集、`Type`、`FieldInfo` 与 `MethodInfo`（通过 `Delegate.CreateDelegate` 或 `AccessTools` 静态缓存），彻底消灭运行期 `AppDomain.GetAssemblies()` 扫描。
  - **零装箱字段读写**：`Vomiter.vomitTime` 改用 `AccessTools.FieldRefAccess<Vomiter, float>("vomitTime")` 直接读写，避免每帧装箱。
  - **合并 `Body.Update` 补丁**：将 3 个补丁合并为 1 对 Prefix/Postfix，并接入 `CUCharacterLib` 新增的 O(1) 活跃身体/身份查表，非龙裔 `Body` 单次字典查找立即早退。
  - **事件驱动配方解锁**：`RecipeKnowledge` 改为在 `OnApply`、切层/身体重建或首次触发 `RecipeUnlocks.Allows` 时一次性写入（并在联机时同步写入 `ScavPlayer` 侧或调用 `RecipeUnlocks.Grant`），移除每帧反射轮询。
  - **配方判定缓存**：对 `RecipeAccess.IsLoongNovaRecipe(Recipe)` 建立静态 `Dictionary<Recipe, bool>` 缓存，使 `Recipe.get_visible` 命中路径降至 O(1)。

### P0-3：联机权威性、远端同步与并发竞态
- **外观不同步**（`AppearanceTicks.cs`）：目前每 0.5s 仅扫描并替换 `PlayerCamera.main.body` 的子节点贴图，远端联机玩家在别人视角中仍是纯白 `Experiment`。应迁入 `CUCharacterLib` 原生外观管线，按 `Body` 实例事件驱动对本机与远端龙裔玩家同步换肤。
- **心情护栏权威性冲突**（`Traits.cs:143-191`）：`MoodGuard.Enforce()` 在客机 `LateUpdate` 也会执行，会与主机同步过来的合法正向 `happiness` 增量冲突，导致客机数值来回拉扯。应限制为仅权威端（单机或 `IsServer`）执行钳制。
- **长老击杀误触发**（`Patches.cs:54-76`）：`ElderMoodAllowedPatch` 挂在 `ElderThornbackBehaviour.OnDestroy()` 上，切层或退回主菜单销毁场景对象时也会触发，且只检测 `PlayerCamera.main.body` 的距离。应改挂在长老死亡/生命归零逻辑（排除场景卸载），并在权威端对范围内所有龙裔玩家发放心情奖励。
- **原液处理缺陷**（`FluidDrinker`，`Patches.cs:189-339`）：
  1. 使用单一静态 `Queue<string> Pending`，主机上多个玩家并发饮用时会相互串台 -> 改为按 `Body` 隔离状态（`Dictionary<Body, ...>` 或调用栈上下文）。
  2. `ApplyHalf` 完全忽略 `amount`，导致喝 1mL 即可白嫖完整 60s/30s/90s 半量 buff -> 应按实际饮用量线性或分段折算（例如以 100mL 为标准满量基准）。
  3. 缺少 `Traits.Authority()` 守卫与 `MedicalEffects.PushHealth(body)` 调用，主机端应用效果后可能无法即时推送到客机。
  4. 仅拦截了 `RawDragonPlasmaEffects.ApplyDrink(float, Body)`，未拦截 `RawDragonPlasmaEffects.ApplyInject(float, Limb)`，导致龙裔使用注射器注射原液仍会触发完整致死后效；需确认设计意图后同步覆盖 `ApplyInject`。

### P1-4：食物系统与 `DDEN.LoongNova` 深度适配
- **现状与问题**：`Traits.cs:208-224` 硬编码 43 个原版固体食物 ID 与 23 个生食 ID，遗漏原版 `nondescriptcan` 以及所有外部模组食物（如 `MFS_MedicalExpand` 的 `baozi`、CCL 自定义食物）。此外，`FoodTraits.Capture` 每次进食分配 7 个数组，且未完整保护 `bloodVolume`、`stamina`、`energy`、`opiateAmount`、`vomitTime` 等连带负面修改。
- **优化方案**：
  - 对接 `DDEN.LoongNova` 新升级的 `SolidFoodNutrition`（基于 IL 数据流解析的全食物营养识别）来判定固体食物；生食判定在原版白名单基础上增加规则兜底与可扩展配置白名单。
  - 复用 `FoodTraits` 静态快照缓冲消除每次进食的 7 数组 GC 分配，并补齐全身状态回滚字段。
  - **推荐长期桥接**：在 `DDEN.LoongNova` 暴露一个轻量的 `public` 稳定桥接类（提供配方解锁、原液半量入口、固体食物识别、心情来源标记），让 `loongnovaCharacter` 摆脱脆弱的私有成员反射。

### P1-5：外观皮肤资源自包含与生命周期管理
- **现状与问题**：`AppearanceTicks.cs` 强依赖外部路径 `BepInEx\plugins\CustomSprites\幼龙云`，若用户未额外安装该皮肤包则角色退化为模板白模；同时运行时 `new Texture2D` / `Sprite.Create` 创建的资源未在 `OnDestroy` 释放。
- **优化方案**：
  - 支持将默认幼龙云皮肤打包为内嵌资源（或模组同目录 `assets/skin/`），同时保留外部自定义路径作为可配置覆盖项。
  - 替换贴图时跳过挂在 `Item` 子树下的穿戴物渲染器，防止误改装备/手持物外观。
  - 在插件 `OnDestroy` 时统一释放动态创建的 `Texture2D` 与 `Sprite`。

### P1-6：无芯片模式与已核实机制边界
- **无芯片模式**（`Plugin.cs:121-133`）：单机从龙裔切换回原版角色时需注意不误留 `unchipped` 状态；联机模式下维持主机世界规则（或仅在必要时做本地无芯片 UI 提示适配）。
- **已通过反编译核实的安全项**（避免重复排查）：
  1. `Limb.GetArmorReduction()`（`Assembly-CSharp.decompiled.cs:26099-26111`）返回伤害除数（最低钳制为 `0.1f`），`AdaptiveArmorPatch` 将其 `* 2.0f` 准确对应“所受护甲路径伤害减半”，**不会**溢出为负伤害或回血。
  2. `Body.Attack` 原版调用点每次均传入 `new AttackInfo`，但为防其他模组复用缓存的 `AttackInfo` 实例导致 `1.5^N` 复利叠加，仍建议 `DragonClawAttackPatch` 在 Postfix 还原或基于拷贝修改。

### P2-7：文案自洽、配置接入与工程化
- `Content.cs` 中包含 `cold`、`freezing`、`vomit` 台词，但与 `[变温物种]`（恒定 37°C）和 `[龙胃]`（`vomitTime` 恒为 0）存在设定冲突，建议清理或改为专属语境台词。
- 接入 `BepInEx.Configuration` 与 `DdenBridge`（L1 反射桥），在 CUmodM 中暴露自定义皮肤路径、无芯片/配方解锁开关等配置项。
- 在功能稳定后，将纯规则逻辑（生食判断、心情护栏规则、原液按量折算、RES>22 阈值）抽离为纯 C# 规则类并补充单元测试，评估从 `decomp/` 迁入正式模块目录。

---

## 二、`src/外部mod/CUCharacterLib` 库级优化方案（保持 `ApiVersion = 1` 兼容）

### P0-1：`ApplyTint` / `Clear` 误染穿戴装备与手持物品
- **现状与问题**（`CharacterRuntime.cs:174-182, 138-147`）：
  `ApplyTint` 使用 `body.GetComponentsInChildren<SpriteRenderer>(true)` 全量遍历并将所有子渲染器设为 `tint`，会把角色身上穿戴的背包、护甲、衣物以及手持物品一起染色；`Clear` 又统一重置为 `Color.white`，破坏原本自带颜色的物品。
- **优化方案**：
  - 遍历 `Body` 子树时跳过带有 `Item` 组件的节点及其整棵子树（或判断最近祖先 `Body`/`Item` 归属），仅染色角色本体部位。
  - 在 `CharacterIdentity` 中记录被修改前的原始颜色映射，调用 `Clear(body)` 时精准还原而非硬设 `Color.white`。

### P0-2：补齐 O(1) 活跃身体追踪与完整生命周期 API（向后兼容增量扩展）
- **现状与问题**：下游角色模组（如 `loongnovaCharacter`）为了感知“哪些 `Body` 是自己的角色”以及“何时清理”，被迫自行对 `Body.Update` 打多个补丁并每帧调用 `GetComponent<CharacterIdentity>()`，且每个模组都要重复手写 `Together` 权威端反射判断。
- **优化方案**（全部为增量新增，不破坏现有 API v1）：
  - 在 `CharacterIdentity` 的 `OnEnable` / `OnDisable` / `OnDestroy` 中维护静态只读索引 `Dictionary<Body, CharacterIdentity>` 与按 `CharacterId` 分组的活跃 `Body` 集合。
  - 新增静态查询/上下文辅助方法（例如 `CharacterRuntime` 公开静态工具类或 `CharacterRegistry` 增量方法）：
    - `TryGetId(Body body, out string id)` / `Is(Body body, string id)`（O(1) 查表，零 `GetComponent`）
    - `GetActiveBodies(string id)`（返回当前存活/活跃的目标角色身体）
    - `IsLocalBody(Body body)` 与 `IsAuthoritative()`（统一单机与 Together 主机/专服权威判断）
  - 在 `CharacterDefinition` 新增可选字段 `public Action<Body> OnClear;`（默认 `null`），在 `CharacterRuntime.Clear(body)` 时触发，便于下游模组卸载状态。

### P0-3：修复联机客机空选择覆写主机读档角色的竞态
- **现状与问题**（`CharacterNetwork.cs:156-159, 290-304`）：
  客机刚加入服务器时，`CharacterSession.LocalId` 可能尚未从主机 `HelloChannel` -> `StateChannel` 同步回来（暂为 `""`），此时 `Tick()` 会把 `_lastSentLocal != ""` 的空字符串通过 `SelectChannel` 发给主机；而主机端 `OnSelectFromClient` 会直接用 `""` 覆写主机刚从多槽位存档恢复出来的客机角色身份！
- **优化方案**：
  - 区分“客机在选角界面主动切回原版（显式清空）”与“进服初始化尚未收到主机状态”。
  - 客机在首次收到主机 `StateChannel` 回复或由本地菜单显式选择前，不向主机发送空 `id`；同时在 `SelectChannel` 协议中增加显式清空标志（如 `explicitClear`），主机仅在合法时机才清除已恢复的槽位身份。

### P1-4：新增原生角色外观/皮肤覆盖管线（支持本地 + 联机远端 + `WoundView`）
- **现状与问题**：`CUCharacterLib` 当前仅支持整身 `Tint` 与图鉴 `Portrait`，不支持自定义贴图替换，导致下游模组只能各自写脆弱的定时器轮询本机玩家，且联机远端玩家与 `WoundView` 无法同步。
- **优化方案**：
  - 在 `CharacterDefinition` 增量添加可选外观扩展字段（如 `Func<string, Sprite> BodySpriteResolver` 或 `Dictionary<string, Sprite> BodySprites` 与 `Sprite WoundHeadSprite`）。
  - 在 `CharacterRuntime.Apply` 中统一对**本机与联机远端 `Body`** 按原版 Sprite 名称替换 `Limb` / `TailScript` / `FacialExpression` 贴图（同样跳过 `Item` 子树），并在 `Body` 肢体重建时提供轻量事件重套，彻底消除 0.5s 轮询。

### P1-5：`CharacterNetwork`、`CharacterSaveCompat` 与 `RefreshLocalBody` 性能优化
- **`CharacterNetwork`**：
  - 初始化时用强类型委托缓存 `MultiplayerApi` 的 `TryGetBodyFromClientId`、`TryGetClientIdFromBody`、`EnumeratePlayers`，消除每 0.5s 反射 `Invoke` 与 `new object[]` 装箱（并可顺手在 `CUCoreLib` 将这三个方法公开为 `public`）。
  - 复用静态迭代缓冲，替代每 0.5s 调用 `SnapshotAssignments()` 分配 `new List<KeyValuePair<uint, string>>`。
  - 在 `DiscoverServerIdentities` 或断线清理时移除已离线 `clientId` 在 `Assignments` 中的残留键，防止长会话字典无限增长。
- **`CharacterSaveCompat`**（`CharacterSaveCompat.cs:140-196`）：
  - `AfterTryLoadGame` 优先检查 `body.GetComponent<CharacterIdentity>()`，若 CCL 的 `SaveCoordinator` 已经恢复出目标 `CharacterId`，直接调用 `CharacterNetwork.NotifyBodyRestored(body)` 并**立即返回**，避免白白执行 `File.ReadAllBytes` + `SaveSystem.Unzip` + `JObject.Parse` 解析整份存档文件。
  - 复用静态 `CharacterSaveProvider` 实例，避免每次存/读档 `new CharacterSaveProvider()`。
- **`CharacterRuntime.RefreshLocalBody()`**：
  - 每 0.25s 仅在目标 `Body`、角色身份或 `WoundView.view` 实例发生变化时才更新 `speciesText`，消除每 0.25s 重复 `GetComponent` 与 `ToUpperInvariant()` 字符串分配。

### P1-6：`CharacterPatches.LocaleGetCharacterPatch` 零分配 O(1) 台词查找
- **现状与问题**（`CharacterPatches.cs:116-144`）：每次台词查询都对 `PlayerCamera.main.body` 调用 `GetComponent<CharacterIdentity>()`，再线性遍历 `definition.Dialogue` 列表，最后在 `CharacterDialogueLine.Resolve()` 中分配 `new List<string>(source)`。
- **优化方案**：
  - 在 `CharacterRegistry.Register` 规范化阶段将 `Dialogue` 索引为 `Dictionary<string, CharacterDialogueLine>`（`StringComparer.OrdinalIgnoreCase`）。
  - 使用上述 O(1) 身份查表获取当前角色，并按当前语言缓存只读列表（或复用列表），消除每次台词查询的堆分配。

### P2-7：`CharacterMenu` 图鉴交互、排版与默认配置优化
- **详情区增加滚动**（`CharacterMenu.cs:458-464`）：当前 `_detailDescription`（高度 270）与 `_detailQuirks`（高度 190）为固定高度并使用省略号截断，像 `loongnovaCharacter` 这样包含多条被动的角色详情必然被截断。应为详情文本区接入 `ScrollRect` + `ContentSizeFitter`。
- **卡片缓存复用**（`CharacterMenu.cs:291, 481-571`）：`OpenGallery` 每次打开都会 `Destroy` 全部卡片再重建；应仅在注册数量或当前语言发生变化时重建。
- **关闭默认层级刷屏日志**（`Plugin.cs:38`）：`Debug/LogMenuLayout` 默认值当前为 `true`，每次打开选角界面都会向日志输出整棵 `CharSelect` 树，正式发布建议默认改为 `false`。
- **分辨率与预留字段**：图鉴面板当前硬编码 `1300×900`，建议增加基于父 Canvas 尺寸的安全缩放兜底；明确或补全 `AlwaysUnlocked` 的过滤逻辑。

---

## 三、联动实施路线图与验收清单

### 建议实施顺序
1. **第一阶段（P0 底座与止损）**：
   - 先落地 `CUCharacterLib` 的 O(1) 身份追踪 + `OnClear` + 物品免染色修复 + 联机客机空选择竞态修复。
   - 同步修复 `loongnovaCharacter` 的 `QualityToken`（消除退回主菜单 NRE 与联机污染）、一次性反射缓存、`Body.Update` 补丁合并、权威端守卫与 `FluidDrinker` 按 `Body` 隔离及按量折算。
2. **第二阶段（P1 联机外观与深度适配）**：
   - `CUCharacterLib` 补齐原生皮肤覆盖管线与 `CharacterNetwork` / `CharacterSaveCompat` / 台词缓存优化。
   - `loongnovaCharacter` 接入 `CUCharacterLib` 皮肤管线（同时删除 0.5s 轮询）、将皮肤资源内嵌并支持覆盖、对接 `DDEN.LoongNova` 升级后的 `SolidFoodNutrition` 与 `ApplyInject` 路径。
3. **第三阶段（P2 体验与工程化）**：
   - `CUCharacterLib` 图鉴详情区支持滚动、卡片缓存、关闭默认布局日志。
   - `loongnovaCharacter` 清理矛盾台词、接入 `DdenBridge` 配置页并补充纯规则单元测试。

### 实机回归验收清单
- **单机生命周期**：选择龙裔新开局 -> 退出返回主菜单（确认无 `Item.Update` NRE）-> 读档恢复（确认属性、成长、配方、无芯片状态正确）-> 切换原版角色新开局（确认无残留染色/无芯片污染）。
- **Together 5.5.9 + QoL 多槽位**：主机 + 客机 + 专服联机验证：
  - 双方互看龙裔外观正常，穿戴背包/护甲不被误染色；
  - 客机切层/掉线重连后角色身份、皮肤与 `RecipeKnowledge` 不丢失，且主机存档恢复的身份不被客机空消息覆盖；
  - 龙裔在主机/客机饮用与注射五种原液均按预期触发半量/无负面分支，且多玩家同时饮用不串台；
  - 吐息品质制造与 `SolidFoodNutrition` 食物/生食嗜血机制在联机下状态同步一致。
