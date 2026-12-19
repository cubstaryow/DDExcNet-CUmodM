# 自定义角色（第四角色）：可行性调研与实现方案

> 状态：调研完成，**未开工**（2026-12-19）。本文只记录结论、证据与实施方案，不改源码、不注册角色、不启动游戏。
>
> 对照环境：游戏 1.1.0（本地反编译 `decomp/game-20261215`）、Together / CasualtiesMP 5.5.9（`decomp/together-559`）、CUCoreLib 1.2.1（`decomp/ccl-121`）。反编译目录是本地参考、不入库；文中行号对应这两份本地快照，游戏或前置更新后要重新核对。`decomp/SkinSyncMod` 也是本地参考。
>
> 自建角色库（CUCharacterLib）的可行性、生态先例与架构方案见 [character-lib-plan.md](character-lib-plan.md)。

## 0. 结论

1. **没有现成的“角色注册”接口。** 游戏本体把三个可玩角色硬编码为 `charType` 0/1/2（Experiment / Milky / Dune）；CUCoreLib 1.2.1 只有物品、液体、方块、建筑、配方、心情、本地化等注册表，没有角色/物种/角色预制体注册表。LoongNova 也没有角色相关实现。
2. **能加，靠 Harmony 补丁。** 单机可行，需要补菜单槽、角色基础能力、生成入口、本地化、伤口界面和几处按 `charType` 直接索引的数组，并用运行时克隆的原生 prefab 换贴图作为新角色外观。
3. **联机要另外做 Together 适配。** Together 5.5.9 的 `CharacterSpawn.ClampChar` 把角色夹在 0..2，预制体缓存、物种大厅、同步字段也围绕三个角色写死；只做单机时不要碰这些。
4. **已有社区先例**：Moth 第四角色、Human Species、Sawian Constructor、CasUnkGetSomePersonality（见第 7 节链接），说明“能做成”，但不等于当前版本/本仓库套件已兼容。
5. 推荐先做 **路线 A（原生第四角色，charType=3）的单机版本**；只想要换皮和文案时走 **路线 B** 更省事；联机作为路线 A 的二期，单独评估。

## 1. 现状证据

### 1.1 LoongNova 与 CUCoreLib

- `src/DDEN.LoongNova` 全目录搜不到 `PreRunScript`、`charType`、`CharacterSpawn`、`SpawnCharacter`、`GetCharacter` 等角色入口；它只做物品、装备、配方、医疗、补给等。
- `ExoRegistration.cs:30-32` 加载 `Special/Characters/Experiment` 只是取原生 Body 的肢体贴图参考尺寸，用来制作外骨骼的穿戴图层，不是角色注册。
- `nova/JiahaoCommands.cs:11` 的 `JiahaoCharacter` 是挂在 `Body` 上、由嘉豪连帽衫附加的装备状态组件，名字带 Character，但与游戏的角色选择无关。
- CUCoreLib 的注册表在 `docs/cucorelib-api.md` 有清单：物品、液体、液体方块、心情、本地化、建筑、结构、地形、配方、模组选项，**没有角色**。
- CUCoreLib 的本地化覆盖只合并字符串字典（`LocaleLoader.MergeLocaleJson`，`CUCoreLib.decompiled.cs:38694-38711`），不会补充 `Language.character` 这个按角色分组的对话数组。`char{n}name/desc/quirks/short` 属于 `other` 字典，可经 `LocaleRegistry.Register("other", ...)` 覆盖，但角色对话数组要自己处理。

### 1.2 游戏本体：三个角色的硬编码点

以下行号均指 `decomp/game-20261215/Assembly-CSharp.decompiled.cs`。

| 位置 | 现状 | 对自定义角色的影响 |
| --- | --- | --- |
| `PreRunScript.charImages` / `charInnerImages` / `charPodiums`（38083-38087），`Awake`（38131-38145）、`Start`（38242-38318）、`HandleCharacterSelect`（38364-38387）、`SelectCharacter`（38389-38397） | 场景里只绑了三个按钮/图像；解锁读取 `PlayerPrefs["wonchar" + (i-1)]`；按钮点击在场景中直接绑 `SelectCharacter(n)` | 第 4 槽要在运行时克隆 UI 节点、追加到三个列表、替换/屏蔽克隆按钮继承的持久监听，并处理解锁判定 |
| `PreRunScript.UpdateCharacterText`（38399-38409） | 名称/描述/癖好取 `other` 的 `char{n}name/desc/quirks`；属性取 `Skills.BaseSkills(characterSelected)` | 新角色必须补 `char3*` 文本，并让 `BaseSkills(3)` 返回有效数值 |
| `Skills.BaseSkills` / `BaseMultipliers`（5994-6014），`Setup`（5869-5883），`Body.Awake` 调 `skills.Setup(charType)`（2694-2714） | `switch` 只有 0/1/2；其它值 `BaseSkills` 返回全 0，`BaseMultipliers` 也返回全 0（经验成长乘 0） | **必须补丁**，否则新角色初始能力为 0 且无法成长 |
| `PlayerCamera.SpawnCharacter(int)`（35501-35509） | 0→Experiment，1→Milky，`_`(其它)→Dune | 必须 Prefix 拦截自定义 id 并返回自定义 prefab，否则新角色会变成 Dune |
| `PlayerCamera.Awake`（35511-35519） | 把 `PreRunScript.characterSelected` 写入 `PlayerPrefs["lastchar"]`，再调 `SpawnCharacter` | 自定义 id 会污染 `lastchar`；主菜单 `MenuExperimentBlink.Start`（27073-27126）按 `lastchar` 取 `reserveCharSprites` 并执行 `textOffset[chr]`（27125），长度按三个角色设计，可能越界。需要同时防护 |
| `Locale.GetCharacter(string)`（26810-26826）与 `GetCharacter(string, int)`（26841-26856） | 直接取 `currentLang.character[chr]` | `charType=3` 在任何角色对话取词处都会越界（许多系统用 `Locale.GetCharacter(key)` 默认取本地玩家 `charType`）。必须扩展数组或在补丁里做映射 |
| `Language.character`（26963）与安装的 `Lang/EN.json`、`Lang/zh-CN.json` | 语言文件里 `character` 数组实测只有 3 项（`char0`、`char1`、`char2` 的对话字典） | 同上；需在 `Locale.LoadLanguage` 后补第 4 项，或改 `Locale.GetCharacter` 的取值逻辑 |
| `WoundView.Start`（59594-59628） | `speciesText` 的 `switch (body.charType)` 没有 `default`；头部图只对 1、2 特判（`headCharSprites[2..5]`） | 新角色物种名会为空、头部图退回默认；需要补分支或 Patch |
| `WorldGeneration.podImages` / `cutsceneImages`（字段 53757-53759；使用 54689、54699、54801、54934 等） | 直接索引 `podImages[body.charType]`、`podImages[charType + Length/2]`、`cutsceneImages[charType]`、`cutsceneImages[charType + 3]` | 新角色可能越界或取到别的角色的过场图。数组长度由代码用法推断为按三个角色设计，**未在 prefab/场景里直接核对**，开工前需实机确认 |
| `SetGameWon`（54956-54960） | 写 `PlayerPrefs["wonchar" + charType]`，并尝试 Steam 成就 `"CHARWIN" + charType` | 新角色会写 `wonchar3`；不存在 `CHARWIN3` 成就，需确认 `TryUnlockAchievement` 对未知成就无害，并定义新角色的解锁链 |
| `SaveSystem` 保存（44820）、`SaveInfo.character`（45165）、`PreRunScript.RefreshSaves`（38182）、`LoadRun`（38193、38228） | 存档把 `body.charType` 原样写入 `character`；读档把该整数传回 `PreRunScript.characterSelected` 再生成角色；存档列表取 `other["char{n}short"]` | 原生 id 可以存读；但卸载/禁用模组后 `character=3` 会走 `SpawnCharacter` 的默认分支变成 Dune，且 `lastchar=3` 仍有菜单风险，需要设计降级方案 |
| `Body.charType` 的行为分支散布在 Body / PlayerCamera / Trader / WoundView 等（如 4025、4533、4817、4831、5643、36650、37781） | 1=Milky、2=Dune 的特殊机制是散落的 `charType == 1/2` 判断；0=Experiment（教程课程用 `body.charType != 0` 锁定其它物种） | 新值 3 会走“非 1 非 2”的默认分支，机制上接近 Experiment，但拿不到任何 `== 0` 的特判（如教程资格）。新角色要独特机制只能另写补丁 |
| `WearableSpriteSwap`（53551-53556）与使用处（3181-3187） | `sprites` / `customScale` 用 `Count > charType` 守卫 | 不会越界；自定义角色会使用默认穿戴图层，没有专属贴图 |
| `MenuExperimentBlink`（27073-27173） | 主菜单当前展示角色由 `lastchar` 决定；`sprites`/`outlineSprites`/`shineSprites` 按 0..2 配置，`reserveCharSprites` 9 项（每角色 3） | 需为新角色准备主菜单立绘并补丁，或让 `lastchar` 只写安全值 |

### 1.3 Together 5.5.9：联机侧限制

以下行号指 `decomp/together-559/CasualtiesMP.decompiled.cs`。

| 位置 | 现状 |
| --- | --- |
| `CharacterSpawn.PrefabPaths` / `PrefabCache`（86448-86450） | 固定数组长度 3，对应 Experiment / Milky / Dune |
| `CharacterSpawn.ClampChar`（86454-86465） | 小于 0 回 0，大于 2 回 2；`ResolveCharForPlayer`、`InstantiateCharacter`、`GetOrCreatePrefab`、`SaveSpeciesName`、`ServerForceSwapSpecies`、`EnsureBodySpecies`、`GetNoteFont`、大厅物种名单等多处调用 |
| `SyncBody.characterSelected`（110246） | `SyncVar<byte>`，读写路径都经过 `ClampChar` |
| `ScavPlayer.selectedCharacter`（138713） | `byte` 字段，选角、同步、重建身体都围绕 0..2 |
| `CharacterSelectWait`（84659 起）与物种名单 | `WriteSpeciesRoster` / `ReadSpeciesRoster`（84945-84990）逐个 `ClampChar`；选角锁定、准备、掉线重选、晚加入都会走这层 |
| `SkinSettings.SpeciesField`（147561-147580） | 皮肤设置只有 `experimentSkin` / `milkySkin` / `duneSkin` 三项 |
| 本地反编译的 SkinSyncMod | 整套皮肤替换只接受 0..2（`CharacterCatalog.ForCharType`、多处 `Mathf.Clamp(charType, 0, 2)`），不会自动支持第四角色 |

结论：联机下自定义角色不能只靠“存档里写个 3”。必须补 Together 的夹紧、预制体获取、物种大厅名单、同步与换物种流程，且主机、客机、专服都要装同一版本模组；缺模组的客户端没有自定义 prefab，无法正确显示。建议单机验收通过后再单独立项做联机兼容层。

## 2. 路线 A：原生第四角色（charType=3）

### 2.1 目标与设计

- 角色身份用 `Body.charType = 3`，走游戏自己的角色槽/存档/皮肤分支。
- 外观用 **运行时克隆的原生角色 prefab** 改贴图，不往游戏 Resources 里塞资源：`Resources.Load<GameObject>("Special/Characters/Experiment")` → `Instantiate` → 逐项替换 `SpriteRenderer`、`FacialExpression`、尾巴等 sprite 字段；保留原生的碰撞体、关节、Animator 与 Limb 层级。SkinSyncMod 的 `SkinApplier` 已证明运行时替换肢体/脸/尾巴贴图可行；LoongNova 的 `ExoRegistration` 展示了如何按原生贴图 pivot/高度生成新 Sprite。
- 角色数据建议做成独立配置文件或嵌入 JSON（名称、描述、癖好、基础 STR/RES/INT、成长倍率、模板物种、贴图文件）；资源缺失时回退模板物种并记日志。
- 已确认要处理的补丁点见 2.2；建议另建独立插件（例如 `DDEN.CustomCharacters` 或外部模组），不要塞进 LoongNova：职责、版本与发布节奏都不同。

### 2.2 补丁点清单

| 目标 | 做法 | 备注/风险 |
| --- | --- | --- |
| `PreRunScript` 菜单 | 在 `Start` 后克隆一个角色按钮/立绘节点，追加到 `charImages`、`charInnerImages`、`charPodiums`；关掉克隆按钮继承的持久监听，再 `AddListener(() => SelectCharacter(3))`；补丁 `Awake`、`HandleCharacterSelect` 的解锁判定（或按 `wonchar2` 解锁，或配置直开） | 场景节点布局未核对；`charImages` 与 `charInnerImages`、`charPodiums` 必须等长 |
| `PreRunScript.UpdateCharacterText` | 走 CCL `LocaleRegistry.Register("other", "char3name/desc/quirks/short", ...)`；`BaseSkills(3)` 返回定义值 | 文本中英双语；`charSelectStats` 只显示 STR/RES/INT，不会显示成长倍率 |
| `Skills.BaseSkills` / `BaseMultipliers` | Prefix 对参数 3 返回自定义数组 | 不补会全 0 且经验乘 0 |
| `PlayerCamera.SpawnCharacter(int)` | Prefix 对 3 返回克隆 prefab 实例（带自定义 `Body.charType = 3`） | 开局、读档、控制台 `spawncharacter` 都走这里 |
| `PlayerCamera.Awake` 的 `lastchar` | 建议改为写入安全值（模板物种 0..2），避免菜单 `textOffset[3]` 越界；或者补 `MenuExperimentBlink` 支持第 4 角色并让它不越界 | 两者至少做一个，推荐都做 |
| `MenuExperimentBlink` | 为第 4 角色补 `reserveCharSprites`、`outlineSprites`、`shineSprites`、`textOffset` 的索引，或跳过自定义 id | 需核对数组实际长度 |
| `Locale.LoadLanguage` / `Locale.GetCharacter` | Postfix 扩展 `currentLang.character` 到第 4 项（复制模板物种字典 + 覆盖自定义台词）；同时在 `GetCharacter(str, chr)` 做越界保护 | 临时/人机对话、NPC 按角色取词都会走这里；不能只处理默认无参重载 |
| `WoundView.Start` | 补 `speciesText` 第 4 分支与头部图（可在 `headCharSprites` 追加或直接设置 `limbImages[0]` 及其子图） | 伤口视图还按 `body.limbs` 工作，自定义 prefab 必须保留原生肢体结构 |
| `WorldGeneration.podImages` / `cutsceneImages` | 在 `WorldGeneration` 启动后把对应数组扩展到覆盖索引 3 与 `3 + Length/2` / `3 + 3`，或补丁调用处做映射 | 数组长度未实机核对，先探查再定 |
| `SetGameWon` / 成就 | 可让新角色复用模板解锁键或定义自己的；确认未知 Steam 成就 ID 无害 | 新角色通关后 `wonchar3` 语义要明确 |
| 存档身份 | 见 2.3；推荐保留原版 `character` 字段为模板物种，自定义身份走 CCL body provider | 关系到卸载/禁用后的可恢复性 |
| 外观构建 | 克隆原生 prefab，替换头/躯干/四肢/尾巴/面部表情贴图；保留肢体与关节 | 参考 `SkinSyncMod/SkinSyncMod/SkinApplier.cs`、`FacialExpression` 片段的换图流程 |
| 穿戴多态贴图 | `WearableSpriteSwap` 现有条目没有索引 3，会退回默认图层；需要的话按同样方式补 | 不补不会报错，只是外观不是专属 |
| 性格/机制 | 新角色默认拿到“非 Milky、非 Dune”的默认机制；需要独特机制时单独写 Harmony 补丁或复用现有状态组件 | 不要依赖 `charType` 的散落判断自动生效 |

### 2.3 存档与卸载降级（关键设计）

- 游戏会把 `body.charType` 直接写进 `SaveInfo.character`，读档再传给 `LoadRun` → `PlayerCamera.Awake` → `SpawnCharacter`。
- 如果直接写 `character = 3`：装模组时没问题；**禁用/卸载模组后**，原版 `SpawnCharacter(3)` 走默认分支变成 Dune，`lastchar = 3` 还有主菜单越界风险，存档看起来像“角色被换了”。
- 推荐方案：
  1. 原版 `SaveInfo.character` 保持 0..2 的模板物种（默认 0 = Experiment）；
  2. 自定义角色身份、外观配置等写入 CCL 存档身体扩展（`SaveRegistry.RegisterBodyProvider` 或 LoongNova 现成的 `MultiSlotSaveCompat.RegisterBodyProvider`，可参考 `JiahaoCommands.SaveProvider`、`RecipeUnlocks.SaveProvider`）；
  3. 读档时游戏先生成模板角色 Body，再由身体 provider 的恢复回调换成自定义 prefab/外观并设置 `charType = 3`、重设 `skills.Setup(3)`（确认 provider 回调时机在 `Body.Awake` 之后，必要时显式重设）；
  4. `PlayerCamera.Awake` 补丁始终把 `lastchar` 写回 0..2。
- 这样卸载模组后旧存档退化为模板物种而不是换人或损坏。代价是需要确认 CCL 身体 provider 的应用时机，并且存档列表里的 `char{n}short` 会显示模板物种。
- 若坚持原生 `character = 3` 直写，至少要在文档和日志里标注“卸载后变 Dune”，并给 `MenuExperimentBlink` 做越界防护；不建议。

### 2.4 独立插件建议

- 形态：独立 BepInEx 5 插件，`netstandard2.1`，硬依赖 CUCoreLib（可选）与 BepInEx；不硬引用 Together（联机兼容层用反射/独立模块，遵循 `src/AGENTS.md`）。
- 可复用 LoongNova 的工程模式：`ContentResources` 嵌入贴图、`LoadSprite`/`LoadTexture`、`Harmony` 安装与 `UnpatchSelf`、CCL 本地化、`MultiSlotSaveCompat` body provider、中英文本目录与 `DdenLocalization` 刷新。
- 配置项：启用、角色数据文件路径、解锁方式（通关模板物种/始终解锁/隐藏）、模板物种、回退策略、日志级别。
- 资源版权：只用自有原创美术，遵守 `LICENSE-ASSETS`；不要直接改游戏 `Lang/*.json` 或游戏资源文件。

### 2.5 实施顺序（开工后）

1. **M0 实机探查**：在 Unity/游戏内确认 Experiment prefab 的节点与贴图字段、`PreRunScript` 场景 UI 节点、`podImages`/`cutsceneImages`/`headCharSprites`/`textOffset` 的实际长度；确定角色数据 schema。
2. **M1 生成与属性**：克隆 prefab 换贴图；Prefix `SpawnCharacter`；Prefix `BaseSkills`/`BaseMultipliers`；确认新角色能单机开局。
3. **M2 菜单与文本**：第 4 槽 UI、`char3*` 文本、解锁逻辑、`MenuExperimentBlink` 与 `lastchar` 防护。
4. **M3 界面一致性**：`Locale.character` 扩展、`WoundView`、`WorldGeneration` 过场/生成图、结局与死亡界面。
5. **M4 存档**：身体 provider 存读、模板物种降级、多存档位/单机镜像；禁用模组后的读档验证。
6. **M5 收尾**：文档、离线检查（若新增测试项目）、实机验收清单。
7. **二期（可选）**：Together 联机兼容层，见第 4 节。

### 2.6 单机验收清单

- 主菜单出现第 4 个角色槽，立绘/名称/描述/癖好/属性正确；中英切换后文本正确。
- 选中后开局外观、技能初始值、技能成长倍率正确；日志无 Harmony/空引用/越界异常。
- 退出到主菜单后 `MenuExperimentBlink` 不报错。
- 存档 → 读档后身份、外观、技能保持；QoL 多存档位与 Together 单机镜像（若装）也保持。
- 伤口界面物种名与头部图正确；死亡界面、逃生/结局过场、世界生成舱体图不越界、不串图。
- 禁用/卸载模组后旧存档仍可加载为模板物种，主菜单不崩。
- 与 SkinSyncMod、QoL、Together（单机模式）、SaveEditor 共存时无异常（SkinSyncMod 只会按 0..2 处理，自定义角色皮肤可能不显示）。

## 3. 路线 B：皮肤式自定义角色（对照）

- **做法**：菜单第 4 槽内部仍按模板物种（如 charType 0）开局；生成后替换成自定义 prefab/贴图与文本，角色身份存在模组的身体 provider 里。
- **最少补丁**：菜单第 4 槽（克隆按钮/立绘） + `SpawnCharacter` 拦截/生成后换皮 + 身体 provider 存读身份与外观 + `lastchar` 防护。
- **优点**：不动 `Skills`、`Locale.character`、`WoundView`、`WorldGeneration` 数组，不会引入 `charType=3` 的越界风险；工作量小、适合快速验证。
- **缺点**：行为是模板物种的（机制、对话、教程资格都跟着模板走），不是真正的新角色；存档里的原版 `character` 仍是模板 id；联机要皮肤同步，现有 SkinSyncMod 只覆盖 0..2，仍要自建或扩展。
- **适用**：只想要“龙域外观 + 文案”的换皮角色，或先拿它验证菜单/存档链路。

## 4. 联机（Together 5.5.9）兼容清单（二期）

- 角色夹紧与预制体：`CharacterSpawn.ClampChar` 是总闸；`PrefabPaths`/`PrefabCache` 要扩成支持自定义 id 或字典；`GetOrCreatePrefab`、`InstantiateCharacter`、`ResolveCharForPlayer`、`SaveSpeciesName`、`ServerForceSwapSpecies`、`ServerRebuildBodyIfSpeciesMismatch`、`EnsureBodySpecies`、`GetNoteFont` 逐项核对。
- 选角与名字：`CharacterSelectWait` 的 `_selections`、`HostProceed`、`WriteSpeciesRoster`/`ReadSpeciesRoster`、晚加入选角、`SpeciesLocked` 逻辑；`SpeciesField` 只有三套皮肤设置。
- 同步字段：`SyncBody.characterSelected`（`SyncVar<byte>`，值域能到 255，但读写都被夹紧）、`ScavPlayer.selectedCharacter`（byte）、存档里的 `selectedCharacter`/角色持久化。
- 字体与文本：`TalkerSpeciesFont`、`CharacterSpawn.GetNoteFont`、`Locale.GetCharacter(str, chr)` 对自定义角色要有条目或回退。
- 端一致性：主机、客机、专服都要安装同一版本模组；缺模组客户端要定义行为（拒绝加入、回退模板或踢出）。专用服务器不渲染但会跑选角与身体逻辑，也必须装。
- 版本耦合：以上均为 Together 的私有/内部实现，升级风险高；按 `src/AGENTS.md` 用反射/契约，不硬引用 Together，并按版本核对。
- 联机验收矩阵：主机/客机都装、客机缺装、晚加入、换物种、读档、专服、QoL 1.1.9 多槽位。

## 5. 风险与未实测项

- 未启动游戏验证；角色 prefab 的节点结构、`PreRunScript` 场景 UI，以及 `podImages`/`cutsceneImages`/`headCharSprites`/`textOffset` 的实际长度均未直接核对（语义由代码用法推断）。
- 游戏更新可能改动 1.2 节列出的硬编码位置，每次升级都要重新核对。
- SkinSyncMod、SaveEditor、QoL、Together 等第三方模组可能继续假设角色只有 0..2；共存行为要实测。
- `charType=3` 在教程课程（`body.charType != 0`）、结局解锁链、Steam 成就、死亡界面 `SAW-0x` 编号处都会走默认分支，需明确接受或补丁。
- 原生 `character=3` 直写存档有卸载退化风险（见 2.3），需按推荐方案规避。
- 本地化：`Language.character` 不在 CCL 覆盖范围内，需要自有补丁；所有语言文件都要覆盖。
- 美术资源必须原创或取得授权，遵守 `LICENSE-ASSETS` 与 `NOTICE`。

## 6. 证据索引

- 游戏本体（本地、不入库）：`decomp/game-20261215/Assembly-CSharp.decompiled.cs`（`PreRunScript` 38001 起、`Skills` 5829 起、`PlayerCamera` 35501 起、`Locale` 26810 起、`WoundView` 59594 起、`WorldGeneration` 54689 起、`Language` 26963 起）。
- Together 5.5.9（本地、不入库）：`decomp/together-559/CasualtiesMP.decompiled.cs`（`CharacterSpawn` 86446 起、`CharacterSelectWait` 84659 起、`SyncBody` 110246、`ScavPlayer` 138713、`SpeciesField` 147561）。
- CUCoreLib 1.2.1（本地、不入库）：`decomp/ccl-121/CUCoreLib.decompiled.cs`（`LocaleRegistry` 8787 起、`LocaleLoader.MergeLocaleJson` 38694 起）。
- 皮肤替换先例（本地、不入库）：`decomp/SkinSyncMod/SkinSyncMod/SkinApplier.cs`、`SkinCharacterAssembler.cs`、`SkinAutoArtGenerator.cs`、`CharacterCatalog.cs`。
- 本仓库：`src/DDEN.LoongNova/nova/PoweredExoskeleton/ExoRegistration.cs`（原生 prefab/贴图加载）；`src/DDEN.LoongNova/nova/JiahaoCommands.cs`（body provider 存档模式）；`docs/cucorelib-api.md`（CCL 注册表清单）。

## 7. 外部参考

- [Moth Character Mod（第四可玩角色，单机与 Together 合作）](https://www.nexusmods.com/scavprototype/mods/1283)
- [Human Species（两个可玩人类角色、自定义癖好/对话/语音）](https://www.nexusmods.com/scavprototype/mods/1145)
- [Sawian Constructor（JSON + PNG 自定义角色）](https://www.nexusmods.com/scavprototype/mods/1178)
- [CasUnkGetSomePersonality（可玩自定义角色/人格框架）](https://github.com/neoncityrain/CasUnkGetSomePersonality)

*——本页由幼龙云协助整理，2026-12-19。代码未动，等龙主定路线。*
