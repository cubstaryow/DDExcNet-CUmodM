# 自建角色库 CUCharacterLib：可行性调研与架构方案

> 状态：调研完成，**未开工**（2026-12-19）。本文只记录调研结论与架构方案，不改源码、不注册角色、不启动游戏。
>
> 对照环境：游戏 1.1.0（本地反编译 `decomp/game-20261215`）、Together / CasualtiesMP 5.5.9（`decomp/together-559`）、CUCoreLib 1.2.1（`decomp/ccl-121`），以及本机 `BepInEx/plugins` 的已装模组清单。相关前置调研见 [custom-character-plan.md](custom-character-plan.md)。
>
> 实现已落地为 [src/外部mod/CUCharacterLib](../src/外部mod/CUCharacterLib/README.md)（0.1.4），API 与行为见 [cucharacterlib-api.md](cucharacterlib-api.md)。

## 0. 结论

1. **可以搓，技术上可行。** 但它不是一个“加个注册函数”的小库：工作量集中在三处——选角/菜单 UI、存档身份持久化（含多存档位/卸载降级）、与 Together 及现有物种/角色模组的共存。
2. **不建议用“扩 `charType`（4、5、6…）”作为库的默认模型。** 推荐 **模板物种 + 自定义身份叠加**：游戏、Together、CCL 永远只看到 0/1/2 模板物种；自定义角色身份（字符串 ID）、属性、外观、台词、解锁由库维护，`Body.charType` 保持模板值。这样能绕开游戏里按 `charType` 直接索引的数组/分支、Together 的 0..2 夹紧、卸载后角色变成 Dune，以及多个角色模组互相抢同一批补丁的问题。
3. **代价要说清楚**：新角色默认继承模板物种的机制（Milky / Dune / Experiment 的饮食、睡眠、教程资格等）。需要全新机制时，由角色模组通过库的钩子或自己的 Harmony 补丁实现；库只负责把公共的“身份、外观、属性、台词、菜单、存档、联机”统一。
4. **生态已有同类方案**（见第 1 节）：ScavLib、ScavSetLib、GSR 通用框架、Gunsaw Genetics 的物种编辑器、Sawian Constructor、CasUnkGetSomePersonality 等。已经有人在做“框架 + 内容模组”模式；如果要做，需要明确自己的定位和兼容策略，不要再造一套互不兼容的格式。
5. **如果只做一个角色，直接做单角色模组更省。** 库的价值在“至少 2~3 个角色模组”或“希望外部作者基于它写内容”的前提成立时才划算。建议先做单机 MVP（2 个示例角色）验证菜单、存档与卸载降级，再决定是否公开发布 API、是否做联机层。

## 1. 生态先例与现有轮子（公开资料，2026-12-19）

| 项目 | 类型 / 相关能力 | 已知限制 / 备注 | 来源 |
| --- | --- | --- | --- |
| CUCoreLib 1.2.1（本机已装） | 通用内容库：物品/液体/方块/建筑/配方/心情/本地化/存档/联机快照与桥 | **没有角色注册表**；有 `SaveRegistry`、`LocaleRegistry`、`MultiplayerSyncRegistry`、`AssetLoader`、`CustomInstantiate` 等可复用底座；本地化覆盖不包含 `Language.character` 对话数组 | 本地反编译 `decomp/ccl-121`；`docs/cucorelib-api.md` |
| ScavLib | 面向模组作者的通用 API 库，提供菜单、物品、玩家 Body 工具、技能/肢体等辅助 | 公开说明中未检索到独立角色/物种注册 API（未直接核对源码）；是“开发工具库”而非物种框架 | [ScavLib API（Nexus）](https://www.nexusmods.com/scavprototype/mods/83)、[GitHub](https://github.com/Kanisuko/ScavLib-API-DLL-Repository) |
| ScavSetLib | 独立设置类库：把模组配置注册进游戏原生设置菜单，带保存/读取/本地化拦截 | 只解决设置注册，不涉及角色 | [ScavSetLib（Nexus）](https://www.nexusmods.com/scavprototype/mods/338) |
| GSR 通用框架（开发中） | 供模组作者创建自定义地块、结构、物品、配方、**种族**、外观/调色板，并可按种族限制配方 | 页面自述：**不兼容 QoL Unknown 的存档功能**、作者暂不发布源码与教程、仍在开发；有 WIP 种族模组（The X'i Race）依赖它 | [GSR 通用框架](https://www.mods.games/mods/nexusmods-scavprototype-327) |
| Gunsaw Genetics | 14+ 物种、属性/被动/主动能力、物种编辑器、`ggswitchspecies` 命令；自 v1.5 起需要 CUCoreLib；有第三方物种模组依赖它（如 Saw-19 Moss） | “框架 + 内容模组”模式已有实际用户；编辑器数据格式与内部实现未核对；页面注明仍在变更、可能不稳定 | [Gunsaw Genetics](https://www.nexusmods.com/scavprototype/mods/324)、[Saw-19 Moss](https://www.nexusmods.com/scavprototype/mods/1224) |
| Sawian Constructor | 每个角色一个文件夹，JSON + PNG 即可制作自定义角色，强调无需编码 | 内部格式与兼容范围未核对 | [Sawian Constructor](https://www.nexusmods.com/scavprototype/mods/1178) |
| CasUnkGetSomePersonality | 可玩自定义角色/人格框架，JSON 驱动，附带对话扩充 | 公开测试阶段；内部实现与兼容版本未核对 | [GitHub](https://github.com/neoncityrain/CasUnkGetSomePersonality) |
| Human Species | 两个可玩人类角色（Outcast / Outlaw），自定义癖好、对话、语音等 | 具体内容模组，不是通用库 | [Human Species](https://www.nexusmods.com/scavprototype/mods/1145) |
| Moth Character Mod | 第四个可玩角色，单机与 Together 合作（页面提到适配 Together 5.5.8） | 具体内容模组；验证了“第四角色”在同版本前置下可行，但不等于通用 API | [Moth Character Mod](https://www.nexusmods.com/scavprototype/mods/1283) |
| SkinSyncMod（本机已装，反编译见 `decomp/SkinSyncMod`） | 只负责皮肤替换与联机皮肤同步，菜单/身体/伤口视图换图流程可参考 | 全链路假设角色只有 0..2（`CharacterCatalog`、多处 `Clamp(charType, 0, 2)`），不能直接承载第四个角色 | 本地反编译 |

结论：**“通用、稳定、面向开发者、存档与联机兼容”的公开角色注册 API 仍是空位**；但已经有多套各做各的物种/角色框架，且其中一些有用户和内容模组依赖。新库需要给出明确的差异点（身份叠加、模板兼容、存档安全、联机协同、稳定 API 文档），否则很容易成为第 N 套互不兼容的格式。

## 2. 为什么默认模型不扩 charType

[custom-character-plan.md](custom-character-plan.md) 已列出游戏本体的硬编码证据，这里只归纳对“库设计”的约束：

- `Locale.GetCharacter(str, chr)` 直接索引 `Language.character[chr]`，安装的 EN/zh-CN 语言文件里只有 3 项。
- `WoundView.Start` 的物种名 `switch` 没有 `default`；头部图只对 1、2 特判；`WorldGeneration.podImages` / `cutsceneImages` 直接按 `charType` 下标取图（长度按三个角色推断，未实机核对）。
- `Skills.BaseSkills` / `BaseMultipliers` 对未知值返回全 0（经验成长乘 0）；`PlayerCamera.SpawnCharacter` 的默认分支是 Dune；`PreRunScript` 菜单/解锁键（`wonchar{i-1}`）、`MenuExperimentBlink` 的 `textOffset[lastchar]` 都按 3 个角色写死。
- Together 5.5.9：`CharacterSpawn.ClampChar` 把任意角色夹到 0..2；`PrefabPaths`/`PrefabCache` 固定 3 项；`SyncBody.characterSelected`、`ScavPlayer.selectedCharacter`、物种大厅名单、读档 `TryReadSavedCharacter` 等全部经过夹紧。
- 存档里 `SaveInfo.character = body.charType`；禁用/卸载模组后，原版 `SpawnCharacter(3)` 落到默认分支变 Dune，`lastchar=3` 还可能让主菜单越界。
- 如果多个角色模组各自把 `charType` 扩到不同数字或各自 Patch 同一批方法，补丁会互相覆盖/顺序敏感；库要解决这个问题，就不该让每个内容模组自己抢 `charType`。

原生 `charType=3` 仍然可以作为“高级模式”存在（例如确实需要深度改造物种机制的模组），但它应该由库统一接管全部相关补丁，而不是作为普通注册的默认路径。

## 3. 推荐架构：模板物种 + 身份叠加

### 3.1 核心模型

- **游戏状态保持不变**：`Body.charType` 永远是 0/1/2 之一（模块 `experiment` / `milky` / `dune`）。所有原版系统、Together、QoL、其他模组看到的都是模板物种，因此饮食/睡眠/教程/过场/物种同步等既有逻辑不会因为“第 4 个值”而越界或漂移。
- **库状态描述自定义角色**：每个角色有全局唯一字符串 ID（建议 `插件GUID:本地ID`，例：`com.example.mymod:dragon`）。定义包含模板物种、名称/描述/癖好/短名、基础 STR/RES/INT 与成长倍率、解锁条件、外观（肢体/头/脸/尾/伤口视图/立绘）、可选对话覆盖、生命周期钩子。
- **绑定方式**：在生成的 `Body` 上挂一个库组件（例如 `CharacterIdentity`，含 `CharacterId`）或在库内维护 `Body → CharacterId` 表；不把自定义身份写进 `charType`。
- **选角状态**：`PreRunScript.characterSelected` 以及 Together 同步的 `selectedCharacter` 始终是模板物种（0..2）；库自己记录“当前选中的自定义角色 ID”，并负责菜单展示（名称、描述、属性预览、立绘、解锁）。这样 Together 的选角大厅、物种锁定、准备/同步流程不需要改夹紧逻辑。
- **生成与恢复**：新开局时游戏生成模板 prefab，库在生成后套用外观/属性；读档时原版 `character` 字段仍是模板物种，库通过 CCL body 存档扩展恢复自定义角色 ID 并重新套用外观/属性；联机时其他端生成模板 prefab，库在 `Body` 就绪后套用同步来的自定义 ID。
- **缺失降级**：读档/联机遇到未注册的角色 ID 时，保留模板物种外观与机制，记警告日志，不删除存档、不崩溃。禁用/卸载库或角色模组后，旧存档仍是可玩的模板物种。

### 3.2 能力边界

- 模板物种机制自动继承：例如模板选 `milky` 就获得 Milky 的睡眠/枪械等判断；模板选 `dune` 就获得 Dune 的水/食物/温度等判断。库不复制这些逻辑。
- 角色专属机制（新的饮食限制、特殊能力等）由角色模组在 `OnAttached` 钩子里加组件，或自己写 Harmony 补丁；库提供 `Body`、`CharacterDefinition` 和扩展钩子，不试图自动生成任意玩法。
- 原版按角色的过场图/生成舱图/伤口视图头部：库优先使用角色定义中的覆盖图；未提供时回落到模板物种的图（这需要库在对应位置按身份覆盖，而不是只改 `charType`）。
- 角色专属对话：库按身份返回覆盖台词，未覆盖的 key 回落到模板物种的 `Language.character[template]` 字典。
- 外观覆盖粒度：至少支持肢体、头部、面部表情、尾巴、伤口视图头图、选角/主菜单立绘；结构级改动（增减肢体）不在 v1 承诺范围内。

### 3.3 建议的公开 API 草案

```csharp
namespace CUCharacterLib
{
    public static class CharacterRegistry
    {
        public const int ApiVersion = 1;

        public static CharacterHandle Register(CharacterDefinition definition);
        public static bool TryGet(string id, out CharacterDefinition definition);
        public static IReadOnlyList<CharacterDefinition> All { get; }
        public static event Action<CharacterDefinition> Registered;
        public static IDisposable BeginOwnerRegistration(string ownerPluginGuid);
    }

    public sealed class CharacterDefinition
    {
        public string Id;                        // 全局唯一，如 "com.example.mymod:dragon"
        public string Template = "experiment";   // experiment / milky / dune
        public LocalizedText Name, Description, Quirks, ShortName;
        public CharacterStats Stats;             // STR/RES/INT 与成长倍率
        public CharacterUnlock Unlock;           // Always / WinWithTemplate / 自定义判定
        public CharacterAppearance Appearance;   // 肢体/头/脸/尾/伤口视图/立绘覆盖
        public DialogueOverrides Dialogue;       // 可选，按 key 覆盖/追加台词
        public Action<CharacterContext> OnAttached; // 生成、读档恢复、联机套用后调用
        public Action<CharacterContext> OnTick;     // 可选，默认不启用
    }
}
```

- 所有注册应在插件 `Awake` 阶段完成；`CharacterRegistry` 是库的静态入口，内容模组只依赖库 DLL，不直接 Patch 游戏。
- 重复 ID、空 ID、未知模板、缺失贴图都应是“记录错误并跳过/回落”，不能让游戏启动失败。
- 排序、解锁状态、上次选择单独由库存放；不要写原版 `wonchar` 键。
- 公开 API 一旦发布就要有版本常量和兼容测试（类似 DDEN 的 `ApiSurfaceDump` 思路），不要轻易改签名。

### 3.4 内部模块划分

| 模块 | 职责 | 主要难点 |
| --- | --- | --- |
| Registry / Ownership | 角色注册、唯一 ID、模板校验、排序、归属插件、API 版本 | 加载顺序与生命周期；重复注册/热重载策略（v1 建议只支持启动时注册） |
| Appearance | 克隆模板 prefab，替换肢体/面部/尾巴/伤口视图/立绘贴图，缓存每个角色的 prefab 与 Sprite | 需要实机核对 prefab 节点与贴图字段；贴图尺寸/pivot 约定；与 SkinSyncMod 的换图顺序 |
| Menu / Selection | 在原版选角界面注入自定义角色选择、名称/描述/癖好/属性预览、立绘/解锁；把“自定义 ID”与“模板物种索引”拆开 | 原版 UI 只有 3 个槽；不同角色数量/布局；Together 选角/物种锁定的交互（见第 4 节） |
| Stats | 生成/读档/换物种后把 `STR/RES/INT`、成长倍率、经验边界写到 `Body.skills`；菜单预览用同一份定义 | 要确认 `Body.Awake` 和 `skills.Setup` 的时序；Together 重建身体/换物种时重套 |
| Locale / Dialogue | `other` 文本（名称等）走 CCL/内置本地化；对话按身份覆盖并回落模板；处理语言切换/重载 | 必须补丁 `Locale.GetCharacter`；CCL overlay 不处理 `Language.character` |
| Persistence | 把 `{schema, characterId, template}` 写进角色 Body 的存档扩展；原版 `character` 保持模板 | CCL `SaveRegistry` body provider 的恢复时机；Together 5.5.8+ 多存档位下 CCL 的兼容缺口（见 3.6） |
| Network（可选） | 同步自定义角色 ID 与解锁/选择；主机权威、缺失回落模板；选角阶段与 Together 协同 | 不改 Together 0..2 夹紧；需要自有频道或 CCL `MultiplayerSyncRegistry`；注册表一致性握手 |
| Hooks / Compat | `OnAttached` / `OnTick` / 角色专属补丁入口；检测并记录与同类角色框架的冲突 | 不能让每个角色模组各 Patch 一遍 `PreRunScript`/`SpawnCharacter` |

### 3.5 依赖与工程边界

- 形态：独立 BepInEx 5 插件（`netstandard2.1`），内容模组通过 `BepInDependency` 硬依赖它；这样 BepInEx 保证库先加载、内容模组的 `Awake` 注册时库已就绪。
- **不硬引用 Together / QoL / DDEN.Shared / LoongNova**；需要用到 Together 时按 `src/AGENTS.md` 用反射/版本探测，并单独成兼容层。
- **和 CCL 的关系需要拍板**：
  - **CCL 底座（v1 建议）**：硬依赖 CCL，复用 `SaveRegistry`、`LocaleRegistry`、`MultiplayerSyncRegistry`、`AssetLoader`、`CustomInstantiate` 等；内容模组大多已经装了 CCL，开发量最小。风险是 CCL 版本变化和下面说的多存档位兼容缺口。
  - **自足内核 + 可选 CCL 适配**：不强制装 CCL，自建存档挂点、本地化和网络通道；自由度高，但要自己维护一套和 CCL 重叠的基础设施。
- 若走 CCL 底座，需要先实机验证：CCL 1.2.1 在 Together 5.5.8/5.5.9 + QoL 多存档位下能否稳定保存/恢复 body provider。DDEN 的现有记录里，LoongNova 的物品数据在 Together 5.5.8 多存档位下需要 `MultiSlotSaveCompat` 补丁才能保存（见 `CHANGE.md` 2026-12-10 条目）；角色身份如果也依赖 CCL body provider，同样要验证，必要时把兼容层移植进库或明确支持的版本范围。
- 本地化：`char{n}name/desc/quirks/short` 这类 `other` 字符串可以直接走 CCL；**`Language.character` 对话数组必须由库自己补丁**（CCL overlay 只合并字符串字典，`CucoreLib.decompiled.cs:38694-38711`）。

### 3.6 卸载 / 存档 / 降级行为

- 原版 `SaveInfo.character` 始终写模板物种（0/1/2），因此禁用/卸载库或角色模组后：
  - 原版读档生成模板物种，可以继续玩；
  - Together 的 `TryReadSavedCharacter`/读档路径读到的也是合法模板物种；
  - 主菜单 `lastchar` 只写模板值，不会触发 `MenuExperimentBlink.textOffset[3]`。
- 自定义角色 ID 存在 CCL body provider 的 payload 里；库在 body 恢复后查找注册表：
  - 找到：套用外观、属性、对话、钩子；
  - 没找到（角色模组缺失）：保留模板物种并记警告；
  - payload 版本不认识：保留模板物种并记警告，不抛异常。
- 存档列表里显示的仍是模板物种的短名，除非库另外补丁 `PreRunScript.RefreshSaves` 读取扩展数据。这是可接受的降级，但要在文档里说明。

## 4. 选角 UI 方案（最大产品/工程取舍）

原版 `PreRunScript` 只有 3 个角色槽（`charImages` / `charInnerImages` / `charPodiums`），且与 Together 的 `characterSelected` 强绑定。库有三种注入方式：

| 方案 | 做法 | 优点 | 缺点 / 风险 |
| --- | --- | --- | --- |
| **U1 模板槽内变体选择**（v1 推荐） | 保持原版 3 个物种槽；选中某模板后，在面板上提供该模板可用的自定义角色列表/切换按钮；原版 `characterSelected` 仍是模板索引 | 与 Together 物种同步/锁定天然兼容；不扩 `charType`；布局改动小；适合角色数量不多或按模板分组 | 玩家感知是“物种变体”而非并列新角色；要覆盖原版名称/描述/属性预览/立绘；列表多时要有滚动/分页 |
| U2 追加并列角色槽 | 克隆原版角色按钮/立绘节点，追加第 4、第 5…个槽 | 最接近“并列新角色”的观感 | `characterSelected` 会大于 2，Together 的 `ClampChar`/`UpdateCharacterText`/大厅流程都要兜；原版高亮/眨眼/解锁逻辑要自建；槽位多时布局爆炸 |
| U3 库独立选角界面 | 库自己画一个角色选择面板（或进入原面板的“更多角色”按钮），选中后把模板索引写回原版状态 | 最适合大量角色和外部作者；UI 完全可控 | 工作量最大；要与原版 `PreRunScript` 流程、Together 选角锁定、开始/继续按钮、读档联动 |

建议：**v1 用 U1，先把“套路”跑通；如果目标就是大量角色/公开生态，直接评估 U3。** U2 只在明确要“并列展示”且愿意承担 Together 适配成本时再做。无论哪种，都需要先在游戏内看清 `PreRunScript` 场景节点、`charImages` 的布局和 `MenuExperimentBlink` 的立绘机制。

## 5. 联机方案（二期，建议独立模块）

- **继续不碰 `charType`**：Together 看到的一直是模板物种，因此 `CharacterSpawn.ClampChar`、`PrefabPaths`/`PrefabCache`、`SyncBody.characterSelected`、`ScavPlayer.selectedCharacter`、`CharacterSelectWait` 名单/物种锁定等现有逻辑不需要为了 0..2 之外的值打补丁。
- **选角同步**：`SelectCharacter`/`OnLocalCharacterBrowsed`/`SetLocalReady`/`Server_SetReady` 仍同步模板索引；库额外通过自己的频道（或 CCL `MultiplayerSyncRegistry`）发送自定义角色 ID。需要拦截/挂钩这些流程，让“库里选中的变体”和“Together 收到的模板物种”保持一致：
  - 宿主锁定物种时：库只允许模板匹配的变体，锁定后清空不匹配的变体；
  - 晚加入/读档：库从自己的存档恢复角色 ID；Together 只负责模板物种；
  - 缺失角色：主机/客机未注册该 ID 时，回落到模板物种并提示；可选手牌/哈希检查注册表一致性。
- **身体生成**：Together 用模板 prefab 生成远端角色；库在 `Body` 创建/恢复后套用身份与外观（必要时 Patches `CharacterSpawn.InstantiateCharacter` 或 body 创建钩子）。不要依赖 `Body.charType` 区分自定义角色。
- **端一致性**：主机、客机、专服都要装库；只有部分端装了角色模组时，缺模组端看到/结算为模板物种，自定义属性是否生效取决于主机是否也装了该角色模组（主机的玩法状态是权威）。这一点要在发布说明里写清。
- **共存**：SkinSyncMod 仍按 0..2 改贴图，可能与库的外观层冲突；需要确定应用顺序或做皮肤适配。其他角色框架（Gunsaw/GSR/Sawian Constructor/CasUnkGetSomePersonality/Moth/Human Species）如果也独立 Patch 选角与生成，未来可能冲突，需要逐一评估并尽量提供桥接而不是硬抢补丁。
- **版本风险**：Together 是外部前置且更新频繁；库的联机层必须以反射/版本探测实现，不能硬引用，且要单独测试。单机 MVP 稳定前不建议把联机列为 v1 必需项。

## 6. 从 CCL 借什么、不借什么

值得借鉴：

- 静态 `*Registry` 入口 + `BeginOwnerRegistration` 归属作用域（`ItemRegistry`、`LocaleRegistry` 的 owner 字段），便于定位是哪个 mod 注册的内容。
- 版本常量、`BepInDependency` 硬依赖、公开 API 文档与离线程序集签名检查（`tools/ApiSurfaceDump` 的模式）。
- `SaveRegistry` 的 `IBodySaveProvider`（`Capture(Body)` / `Restore(Body, ...)` + `SaveRestoreContext.Defer`），库可直接把角色身份做进去。
- `LocaleRegistry` 的“注册 key + 覆盖文件 + 合并到当前语言”思路，但注意它不处理 `Language.character`。
- `AssetLoader` / `CustomInstantiate` 的模板缓存与资源加载方式（可用于克隆 prefab、按需加载贴图）。
- `GameBuildInfo` / `AppliesToBuild` 的 full/demo 区分思路（角色模组大概率只支持完整版，应在库层明确）。

不建议照搬：

- CCL 的完整内容热重载体系（`ContentReloadManager`、所有权快照、重建插件等）——角色涉及运行中的 `Body`、选角和存档，v1 做启动期注册、禁止热重载更稳。
- `MultiplayerSyncRegistry` 的“整块快照”思路不能直接替代角色选角流程；它能同步数据，但选角时序、锁定和缺席角色回落仍要库自己设计。
- 不要因为 CCL 有类似注册表就把角色也做成“注册后改全局 List”的简单模型；角色身份在存档、选中态、联机端上都有独立生命周期。

## 7. 实施里程碑与验收（开工后）

1. **M0 实机探查 / API 评审**：核对 Experiment prefab 结构、`PreRunScript` UI 节点与布局、`MenuExperimentBlink` 立绘机制、CCL body provider 恢复时机；确认 U1/U3、CCL 依赖与是否做联机。
2. **M1 单机 MVP**：注册表 + 模板/身份叠加 + 2 个示例角色（分别用 Experiment、Milky 模板）+ 外观/属性/名称/癖好/对话覆盖 + 选角 UI（U1）+ 身体存档恢复 + 缺失回落。
3. **M2 打磨与文档**：API 冻结、示例内容模组、README/接入文档、离线程序集检查、与 SkinSyncMod/QoL/SaveEditor 的共存检查。
4. **M3（可选）联机层**：按第 5 节实现并做主机/客机/晚加入/专服/缺模组矩阵。

单机 MVP 验收清单：

- 注册 2 个以上角色（含不同模板物种）后，选角界面可识别、可切换、名称/描述/癖好/属性/立绘正确；中英切换正常。
- 新开局生成正确外观与属性；退出重进主菜单不报错（`lastchar` 为模板值）。
- 存档 → 读档（含 QoL 多存档位 / Together 单机镜像）后角色身份、外观、属性保持。
- 伤口界面物种名/头部图正确（或回落到模板）；过场/生成图不越界。
- 禁用库或删掉某个角色模组后，旧存档仍按模板物种可玩；日志有明确提示。
- 与 SkinSyncMod、SaveEditor、QoL 并存无异常；多个角色模组注册相同 ID 时有明确报错且不崩。

## 8. 风险与待实机核对

- 未启动游戏验证；`PreRunScript` 场景 UI 布局、角色 prefab 节点与贴图字段、`podImages`/`cutsceneImages`/`headCharSprites`/`textOffset` 数组长度都未直接核对。
- CCL body provider 在 Together 5.5.8+ 多存档位下的可靠性未实测（DDEN 已有 `MultiSlotSaveCompat` 历史记录）；这是“CCL 底座”方案最大不确定性。
- Together 的选角/大厅/读档流程多且版本相关；U1 方案虽然避免改夹紧，但仍要拦截 `SelectCharacter`/`OnLocalCharacterBrowsed`/`SetLocalReady` 等时序，需实测。
- 与 SkinSyncMod、Gunsaw Genetics、GSR 通用框架、Sawian Constructor、CasUnkGetSomePersonality、Moth、Human Species 等现有方案的冲突与兼容策略未验证；若这些模组各自 Patch 同一批方法，共存可能失败。
- 美术/贴图：需要为每个角色提供肢体/面部/尾巴/伤口视图/立绘等一整套可对位的资源；v1 不做自动美术生成。
- 本地化：`Language.character` 不在 CCL 覆盖范围，需自有补丁并覆盖所有语言；对话回落到模板时要确认文本语义可接受。
- 游戏/DLC/试玩版差异：`GameBuildInfo` 区分 Full/Demo；库应只支持完整版并在加载时明确提示。

## 9. 还需要龙主拍的板

1. **做不做库，还是先做一个角色模组**：库的价值依赖复用/公开采用；只服务一个角色时投入产出比不高。
2. **选角 UI**：U1（模板内变体，兼容性最好）、U3（独立面板，面向大量角色/生态）还是先做 U1 以后升级。
3. **CCL 依赖**：是否接受硬依赖 CCL（省开发、跟随生态）还是做自足内核。
4. **联机范围**：v1 只做单机，还是把联机兼容层纳入首个发布。
5. **命名与归属**：`CUCharacterLib` 的 GUID / 命名空间 / 仓库位置，以及首个使用者（例如龙域武库的龙角色）。

## 10. 证据索引

- 本地反编译（不入库）：`decomp/game-20261215/Assembly-CSharp.decompiled.cs`、`decomp/together-559/CasualtiesMP.decompiled.cs`、`decomp/ccl-121/CUCoreLib.decompiled.cs`、`decomp/SkinSyncMod`。
- 本仓库：`docs/custom-character-plan.md`（角色硬编码与补丁点）、`docs/cucorelib-api.md`、`CHANGE.md`（Together 5.5.8 多存档位兼容记录）、`src/DDEN.LoongNova/nova/JiahaoCommands.cs`（CCL body provider 用法）。
- 本机已装插件：`BepInEx/plugins` 中有 CCL 1.2.1（随 Together 安装）、SkinSyncMod、QoL、DDEN 套件等；未安装 GSR/ScavLib/Gunsaw 等同类框架，相关结论来自公开页面，未做本机兼容验证。

*——本页由幼龙云协助整理，2026-12-19。先查清，再决定要不要搓。*
