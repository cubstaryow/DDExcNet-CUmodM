# CUCharacterLib API 文档

> 版本 **0.4.4** · API 代际 **v1**（0.2/0.3/0.4 为向后兼容增量） · 插件 GUID `net.cucharacterlib`
> 源码：[src/外部mod/CUCharacterLib](../src/外部mod/CUCharacterLib/README.md)
> 演示夹具：本地 `decomp/ExText`（仅用于测试，不纳入仓库）
> 对照环境：游戏 1.1.0、CUCoreLib 1.2.1（硬依赖）、Together 5.5.9 + QoL 1.1.9（可选，已由龙主在本机专服与 QoL 多人槽位实机验证）。
> 本库是独立外部模组组件，**不随 DDEN 套件默认构建或发布**。

## 1. 定位与核心约束

CUCharacterLib 让角色模组只写一份数据定义，就能获得选角入口、角色图鉴、原版预览文本/属性、角色身份存档和联机身份同步。

**核心模型：模板物种 + 身份叠加。**

- 游戏本体、Together、QoL 看到的 `Body.charType` 始终是模板物种 `0/1/2`（Experiment / Milky / Dune）。
- 自定义角色用全局唯一的字符串 `Id` 表示，挂在运行期组件 `CharacterIdentity` 上；不扩展 `charType`。
- 模板物种的 prefab、骨架、机制（饮食、睡眠、教程资格等）原样继承；自定义角色通过属性、着色、图鉴和 `OnApply` 钩子做区分。
- 因此不触发游戏里按 `charType` 直接索引的数组/分支，也不触发 Together 的 0..2 夹紧；卸载模组后存档回落为模板物种。

## 2. 快速接入

最小角色模组示例（与本地测试夹具 `decomp/ExText/ExTextPlugin.cs` 同构）：

```csharp
using System.Collections.Generic;
using BepInEx;
using CUCharacterLib;
using UnityEngine;

namespace MyCharacterMod
{
    [BepInPlugin("com.example.mychar", "My Character", "0.1.0")]
    [BepInDependency("net.cucharacterlib", BepInDependency.DependencyFlags.HardDependency)]
    public sealed class MyCharacterPlugin : BaseUnityPlugin
    {
        private void Awake()
        {
            var definition = new CharacterDefinition
            {
                Id = "com.example.mychar:dragon",     // 全局唯一；发布后不要改
                Template = "experiment",               // experiment / milky / dune
                Name = new LocalizedText("[SAW-X] \"Dragon\"", "[SAW-X] \"Dragon\""),
                Description = new LocalizedText("中文描述", "English description"),
                Quirks = new LocalizedText("中文癖好", "English quirks"),
                ShortName = new LocalizedText("DRAGON", "DRAGON"),
                Stats = new CharacterStats
                {
                    Strength = 12, Resilience = 10, Intelligence = 11,
                    StrengthGain = 1.2f, ResilienceGain = 1.0f, IntelligenceGain = 1.1f
                },
                Tint = new Color(0.86f, 0.78f, 1f, 1f),
                Dialogue = new List<CharacterDialogueLine>
                {
                    new CharacterDialogueLine
                    {
                        Key = "wakeup",
                        Chinese = new List<string> { "……上线了。" },
                        English = new List<string> { "...online." }
                    }
                },
                // Portrait = AssetLoader.LoadSpriteFromPluginFolder(this, "portrait.png"),
                OnApply = body => Logger.LogInfo("character applied: " + body.charType)
            };

            CharacterRegistry.Register(definition);
        }
    }
}
```

要点：

- 通过 `[BepInDependency("net.cucharacterlib", HardDependency)]` 声明依赖；内容模组在 `Awake` 里注册。
- 库自己硬依赖 CUCoreLib（`net.cucorelib`）；内容模组只需引用 `CUCharacterLib.dll`（不要把它和 CCL 一起打包复制）。
- `Template` 必须是 `experiment` / `milky` / `dune`（去空白、忽略大小写）；不填时默认 `experiment`，填成其它值会在注册时被拒绝并记录日志。
- `Id` 建议采用 `插件GUID:本地名` 形式；全库唯一，重复注册会被忽略并记录日志。

## 3. 公开 API

命名空间：`CUCharacterLib`（程序集 `CUCharacterLib.dll`）。

### 3.1 `CharacterRegistry`（静态注册入口）

```csharp
public static class CharacterRegistry
{
    public const int ApiVersion = 1;
    public static IReadOnlyList<CharacterDefinition> All { get; } // 按注册顺序
    public static event Action<CharacterDefinition> Registered;
    public static void Register(CharacterDefinition definition);
    public static bool TryGet(string id, out CharacterDefinition definition);
}
```

| 成员 | 行为 |
| --- | --- |
| `Register` | 校验并加入注册表；成功时触发 `Registered`。空定义、空 ID、非法模板、重复 ID 都只记警告并跳过，不抛异常。只支持启动期注册（没有注销/热重载）。 |
| `TryGet` | 按 ID 查找（去空白、忽略大小写）；失败返回 `false`。 |
| `All` | 只读注册列表，顺序即注册顺序；图鉴按此顺序排卡。 |
| `ApiVersion` | 公开 API 代际；当前为 `1`。内容模组可据此判断库是否匹配。 |
| `Registered` | 注册成功后的回调；回调异常会被捕获并记日志，不影响注册结果。 |

`Register` 会就地规整定义：

- `Template` 归一为小写；
- `Stats` 为空时补默认值；`Strength/Resilience/Intelligence` 钳制到 `0..99`；
- `StrengthGain/ResilienceGain/IntelligenceGain` 钳制到 `0..10`，`NaN`/无穷回退为 `1`。

### 3.2 `CharacterDefinition`

```csharp
public sealed class CharacterDefinition
{
    public string Id;                       // 必填，全局唯一
    public string Template = "experiment";  // experiment / milky / dune
    public LocalizedText Name = new LocalizedText();
    public LocalizedText Description = new LocalizedText();
    public LocalizedText Quirks = new LocalizedText();
    public LocalizedText ShortName = new LocalizedText();
    public CharacterStats Stats = new CharacterStats();
    public Sprite Portrait;                 // 可选，图鉴立绘
    public Color Tint = Color.white;        // 身体 SpriteRenderer 整体着色
    public List<CharacterDialogueLine> Dialogue = new List<CharacterDialogueLine>();
    public Action<Body> OnApply;            // 可选，应用后的钩子
    public Action<Body> OnClear;            // 可选，清除身份后的钩子（0.1.5+）
    public Func<string, Sprite> BodySpriteResolver; // 可选，按原版 Sprite 名替换肢体/尾巴/面部贴图（0.1.5+）
    public LocalizedText DefaultDialogue = new LocalizedText(); // 缺键兜底，避免回落到原版台词（0.1.5+）
    public List<CharacterDialogueLine> PauseQuotes = new List<CharacterDialogueLine>(); // Locale.GetPauseQuote 类型键（0.1.5+）
    public Dictionary<string, LocalizedText> TalkReplacements = new Dictionary<string, LocalizedText>(); // Talker.Talk 硬编码气泡替换（0.1.5+）
    public bool AlwaysUnlocked = true;      // 预留，当前未实现解锁过滤
}
```

字段说明：

| 字段 | 说明 |
| --- | --- |
| `Id` | 角色身份，写入存档与联机同步；发布后保持不变。 |
| `Template` | 机制与模型来源：`experiment`、`milky`、`dune`。自定义角色不会获得独立的新机制；需要额外机制时由模组在 `OnApply` 钩子里加组件或自行补丁。 |
| `Name` / `Description` / `Quirks` | 选角预览、图鉴详情使用的双语文本。 |
| `ShortName` | 入口按钮、图鉴卡片、伤口界面物种短名使用的短文本。为空时回落到 `Name` / `Id`。 |
| `Stats` | 游戏原生 STR/RES/INT 初始值与成长倍率。新开局会写入基础值并把经验重置到当前等级下限；读档恢复不会重置已保存的技能等级，只重设成长倍率与身份/外观。 |
| `Portrait` | 可选图鉴立绘 `Sprite`。非空时图鉴卡片直接使用且不再乘 `Tint`；为空时使用模板物种的原版立绘并按 `Tint` 着色。 |
| `Tint` | 乘到 `Body` 子树所有 `SpriteRenderer.color` 上；白色表示不改色。读档/身体重建后重新套用。 |
| `Dialogue` | 覆盖本地玩家台词；见 3.3 与第 6 节限制。 |
| `OnApply` | 身份、属性、着色应用后调用，参数为 `Body`；首次套用/读档恢复时调用，同一身体重复套用同一身份时不重复调用。异常会被捕获并记日志。 |
| `OnClear` | 身份清除后调用（0.1.5+），可用于卸载模组附加状态；异常会被捕获并记日志。 |
| `BodySpriteResolver` | 可选外观管线（0.1.5+）：传入当前 Sprite 名，返回替换 Sprite 或 null；由库对本地与联机远端 `Body` 的 `Limb`、`TailScript`、`FacialExpression` 统一套用，自动跳过 `Item` 子树。 |
| `AlwaysUnlocked` | 预留字段；当前图鉴不按它过滤/锁定角色。 |

### 3.3 数据辅助类型

```csharp
public sealed class CharacterStats
{
    public int Strength = 9, Resilience = 8, Intelligence = 7;
    public float StrengthGain = 1f, ResilienceGain = 1f, IntelligenceGain = 1f;
}

public sealed class LocalizedText
{
    public string Chinese, English;
    public LocalizedText();
    public LocalizedText(string chinese, string english);
    public string Resolve(); // 游戏语言 zh* 用中文，其余用英文；缺失时回退另一种语言
}

public sealed class CharacterDialogueLine
{
    public string Key;
    public List<string> Chinese = new List<string>();
    public List<string> English = new List<string>();
    public List<string> Resolve(); // 按当前语言返回新列表；空时回退另一种语言
}
```

- `Key` 对应游戏 `Language.character[template]` 的台词键（例如 `wakeup`、`eatGood`、`hitbycreature`）；未覆盖的键自动回落到模板物种台词。
- `LocalizedText.Resolve()` 依据 `Locale.currentLangName` 是否以 `zh` 开头选择中文/英文；语言切换后下次取值自动生效。
- 文字支持 TMP 富文本标签（如 `<b>`、`<color>`），由内容模组自行保证闭合。

### 3.4 `CharacterIdentity`（运行时身份组件）

```csharp
public sealed class CharacterIdentity : MonoBehaviour
{
    public string CharacterId;
    public string SlotId;
    public int TemplateIndex;
}
```

- 库在套用角色时把该组件挂到 `Body.gameObject` 上；内容模组不应手动添加或修改它。0.4.3 起清除身份后组件保留为空闲标记（`CharacterId` 为空），同一帧内可立即重新套用；判断是否仍为自定义角色请用 `CharacterRuntime.TryGetId/Is`，不要用 `GetComponent != null`。
- 续存/联网以 `CharacterId` 为准，`TemplateIndex` 仅作记录。图鉴、存档恢复、联机同步都读取它。

### 3.5 `CharacterRuntime` 公开查询（0.1.5+，API v1 向后兼容增量）

```csharp
public static bool TryGetId(Body body, out string id);      // O(1) 活跃身份查表
public static bool Is(Body body, string id);                // 忽略大小写比较当前角色 ID
public static List<Body> GetActiveBodies(string id);        // 当前活跃的该角色身体快照
public static bool IsLocalBody(Body body);                  // 当前进程本地玩家身体（CCL/专服读档安全）
public static bool IsAuthoritative();                       // 单机/主机/专服为 true，客机为 false
```

`CharacterIdentity` 在 `OnEnable/OnDisable/OnDestroy` 维护 `Body -> CharacterIdentity` 与按 ID 分组的索引；下游模组无需每帧 `GetComponent`，可直接用这些查询做 O(1) 早退与权威判断。

## 4. 角色选择与图鉴 UI

- 进入角色选择界面（`PreRunScript.Start`）时，若注册表非空且 `Menu/ShowPanel=true`，在 `CharSelect` 根节点右侧（锚点由配置决定，默认 `0.665, 0.72`）创建一个紧凑入口按钮；按钮显示当前选择或已注册数量。
- 点击入口打开**独立角色图鉴**（嵌套 Canvas `overrideSorting=true`、`sortingOrder=5000`，位于 `CharSelect` 内）：
  - 左侧 3 列可滚动立绘卡网格（`ScrollRect` + `RectMask2D`）；卡片复用模板物种立绘（或 `Portrait`），按下 `Tint` 着色；
  - 右侧详情面板显示名称、`STR/RES/INT` 与成长百分比、描述、癖好；底部“完成”和“使用原版”按钮；
  - 点击卡片即选中该角色并刷新原版预览文本/属性；`Esc` 或鼠标右键关闭图鉴；点击背景也关闭；
  - 选中卡片金色描边，其余青色描边。
- 选中时库调用 `PreRunScript.SelectCharacter(模板索引)`，让原版与 Together 继续看到 0..2 的模板选择；原版预览文本（名称/描述/癖好/属性）由 `UpdateCharacterText` 后置补丁覆盖。点击原版角色卡会清除自定义选择。
- 入口按钮位置仅可通过现有配置微调；图鉴面板锚点、尺寸与卡片排布是当前版本的内部实现，可能随版本调整。

## 5. 配置与 DDEN 接入

配置文件：`BepInEx/config/net.cucharacterlib.cfg`（`net.cucharacterlib` 为插件 GUID）。

| 配置键 | 默认 | 作用 |
| --- | --- | --- |
| `Menu/ShowPanel` | `true` | 是否显示选角界面的“自定义角色”入口按钮；下次进入选角界面生效 |
| `Menu/PanelAnchorX` | `0.665` | 入口按钮在 `CharSelect` 上的水平锚点（0=最左，1=最右；代码钳制到 0.35..0.95） |
| `Menu/PanelAnchorY` | `0.72` | 入口按钮垂直锚点（0=最下，1=最上；代码钳制到 0.2..0.95） |
| `Debug/LogMenuLayout` | `false` | 把 `CharSelect` 层级与坐标写入 BepInEx 日志，用于调 UI 位置（0.1.5 默认关闭） |

0.1.4 已移除自动测试用的 `Debug/AutoSelectFirst`、`Debug/AutoStartRun`；旧 cfg 中残留的键不再读取。

0.1.5 其他变更：`Tint` 不再染穿戴/手持 `Item` 子树并在清除时还原原色；`CharacterNetwork` 客机不再用隐式空选择覆写主机读档角色（`select` 增加 `explicitClear` 字段）；图鉴详情（描述+癖好）可滚动，卡片按注册版本/语言缓存；`Locale.GetCharacter(string)` 改为字典 O(1) 查表并复用缓存列表；`CharacterSaveCompat` 优先复用已恢复的 CCL 身份。

**全台词覆盖（0.1.5）**：对本地玩家，`Locale.GetCharacter(string)` 命中 `Dialogue` 字典则返回自定义台词；缺键时使用 `DefaultDialogue`（非空时不再回落到原版）；`Locale.GetPauseQuote(type)` 按 `PauseQuotes` 的同名键覆盖，缺失时回落 `normal` 键；`Talker.Talk(string, …)` 对 `TalkReplacements` 中的字面气泡令牌（如 `..!`、`..?`、`...`、`AAAHHHHHH!!!`）替换为自定义本地化文本。`Locale.GetCharacter(string, int)`（商人/NPC 等显式角色索引）仍不覆盖。

**DDEN L1 反射桥**：`CUCharacterLib.DdenBridge`（public static，零 `DDEN.Shared` 引用）交出：

```csharp
public static ConfigFile DdenConfig;                  // 当前 ConfigFile
public static string DdenTitle;                       // "CUCharacterLib"
public static string DdenSummary;                     // 已注册角色数（随管理器语言）
public static void DdenSetLanguage(string language);  // "en" / "zh-CN"
public static string DdenLocalize(string original, string language);
public static IDictionary<string, string> DdenConfigMetadata(ConfigEntryBase entry);
```

管理器启动扫描后，“全部配置”会出现 **CUCharacterLib** 分组与独立配置页，标签/说明随管理器中英文切换；不安装 DDEN 时上述配置仍可由 BepInEx 配置管理器修改。

## 6. 运行时行为与生命周期

### 6.1 新开局 / 读档 / 身体重建

- 新开局：`PlayerCamera.SpawnCharacter` 后置补丁在选中自定义角色且模板匹配时套用定义：挂 `CharacterIdentity`、设基础属性与经验下限、应用 `Tint`、调用 `OnApply`。
- 读档：`SaveSystem.loadedRun=true` 时 `SpawnCharacter` 不套用菜单选择，等待存档恢复；恢复成功后再套用身份/外观和成长倍率。
- 联机/身体重建：插件 `Update` 每 0.25 秒检查 `PlayerCamera.main.body`；若 `CharacterSession.LocalId` 存在但身体身份缺失/不匹配，就重新套用属性与外观。Together 客机加入世界后重建本地身体时会用到。
- 伤口界面：本地重套时把 `WoundView.view.speciesText` 刷新为短名大写；不修改头部图标与伤口部件图。

### 6.2 台词

- 仅对本地玩家自身的 `Locale.GetCharacter(string)` 单参数重载做覆盖；`Key` 命中 `Dialogue` 时返回自定义列表，否则回落原版。
- `Locale.GetCharacter(string, int)`（商人/NPC 等显式角色索引）不受覆盖；远程玩家或其它调用点如需自定义台词需另行扩展。

### 6.3 外观范围

- 支持整体 `Tint`、`BodySpriteResolver`（Limb/TailScript/FacialExpression 的 Sprite 名替换）和可选的图鉴 `Portrait`；0.4.3 起清除/切换角色时会恢复原始颜色与贴图。
- 不支持主菜单 `MenuExperimentBlink` 立绘、`WoundView` 头图或生成舱/过场图；这些位置会继续使用模板物种资源。
- 自定义角色的机制由模板物种决定；`OnApply` 可用于附加组件，但库不提供自动生成新机制的能力。

### 6.4 解锁

- `AlwaysUnlocked` 字段预留，当前没有解锁条件/进度/隐藏逻辑；所有已注册角色都出现在图鉴中。

## 7. 存档

### 7.1 CCL body provider

- 注册键：**`net.cucharacterlib.character.v1`**，实现 `CUCoreLib.Saving.IBodySaveProvider`，版本 `1`。
- `Capture(Body)` 在身体上存在非空 `CharacterIdentity` 时返回 `{ "id": <角色ID>, "slotId": <逻辑槽位>, "templateId": <自定义模板ID或空>, "template": <模板索引>, "states": { ... }? }`，否则返回 `null`。
- `Restore(Body, payload, version, context)` 按 `id` 查找注册定义并恢复身份/外观/成长倍率；未注册角色记录警告并保留模板物种；不抛异常打断读档。
- 原版 `SaveSystem` 的 `character` 字段始终保存模板物种（0/1/2）；自定义身份不存在该字段里，因此删除角色模组/库后旧存档退化为模板物种而不是 Dune。

### 7.2 Together / QoL 扁平滑槽兼容（0.1.3 起）

Together 5.5.8/5.5.9 + QoL 1.1.x 多槽位存档的每个玩家身体由 `Together.SavesystemPatch.WriteBodyFile(dest, body)` 写成独立 `.sv`，不走 CCL `SaveCoordinator` 的捕获。库通过反射（不硬引用 Together）补两处：

- `WriteBodyFile` 后置：当 `Together.Net.IsRunning && Together.SavesystemPatch.UsesSlotLayout` 时，读 `dest` 解压后的 JSON，把我们的 provider 写入 `CUCoreLib.body["net.cucharacterlib.character.v1"] = { version, payload }`，保留其它 `CUCoreLib` 数据；身体没有身份时移除我们的旧键。
- `SaveSystem.TryLoadGame` 后置：读 `Together.SavesystemPatch.LastLoadedFile`（缺省用 `SaveSystem.runToLoad`）的 `CUCoreLib.body` 数据；若身体已有同一身份（CCL 已恢复）只通知联机层，否则调用 provider 恢复。
- 旧存档兜底：若存档缺少我们的 provider 键，但 `body.skills` 的 STR/RES/INT 与三项成长倍率能与某个已注册角色**唯一精确匹配**，按该角色恢复并写日志 `legacy save had no character payload; inferred ...`；不唯一/不匹配则不猜。
- 存档列表 `PreRunScript.RefreshSaves` 仍显示模板物种短名，未针对自定义角色修改。

## 8. 联机

### 8.1 协议与频道

使用 CUCoreLib `MultiplayerBridge`（`CUCoreLib.Networking`）：

| 频道 | 方向 | 载荷 |
| --- | --- | --- |
| `cucharacterlib.select` | 客户端 → 主机（服务端处理器带 sender clientId） | `{ "id": "<角色ID或空字符串>" }` |
| `cucharacterlib.state` | 主机 → 客户端（`Broadcast`） | `{ "clientId": <uint>, "id": "<角色ID或空字符串>" }` |
| `cucharacterlib.hello` | 客户端 → 主机（晚加入/重连请求） | `{}`；主机按当前映射逐条 `SendToClient` 发 `state` |

- 主机只接受已注册的非空角色 ID；未注册 ID 回落为空（模板物种）。
- 模板物种仍由 Together 原生同步（`PreRunScript.characterSelected`/`SetLocalReady` 等始终是 0..2）；本库只额外同步自定义身份字符串。
- 主机用 CCL 内部反射 `TryGetBodyFromClientId` / `TryGetClientIdFromBody` / `EnumeratePlayers` 把 clientId 与 `Body` 互查；这些内部方法缺失时只记警告并停用同步，不回退成硬引用。
- 主机侧 `CharacterSaveProvider.Restore` / `TryLoadGame` 恢复出的身体会进入待广播队列；另每 2 秒扫描一次玩家身体上的 `CharacterIdentity` 补发映射；客户端收到映射后套用到对应身体。
- 本地身体被 Together 重建时靠 `CharacterSession.LocalId` 的 0.25 秒周期重套（与联机是否在运行无关）。

### 8.2 要求与边界

- 主机、客机、专用服务器都必须安装 **CUCharacterLib** 和对应的角色模组；只装库不装角色模组的一端会把该角色视为未注册并回落模板，可能造成统计/外观不一致。
- 不安装库的原版客机只看到模板物种；缺失角色模组时回落模板物种，**不会崩溃**，但属性/外观以用户端实际安装为准。
- 联机层是“尽力而为”：选角锁定、晚加入、专服逐玩家读档与 QoL 多槽位已在当前环境验证；其它 Together/QoL 版本或额外角色框架混用需重新验证。
- 主机权威与反作弊：主机校验 ID 已注册；本库不验证客户端声称的属性/外观，所有端运行同一份定义即可保持一致；不作额外反作弊承诺。

## 9. 日志

使用 BepInEx 日志通道，无独立日志文件：

- `[CUCharacterLib]`：启动、注册、选角/图鉴、身体套用/重套、读档恢复。
- `[CUCharacterLib][MP]`：网络状态变化、发送失败、前后端 id 映射、主机接受/广播/发现角色。
- `[CUCharacterLib][SaveCompat]`：扁平滑槽写入/读取、旧档推断。
- `[ExText]`：演示角色示例日志（来自 ExText 模组自身的 `Logger`）。

## 10. 限制与未支持项

- 不支持热重载、注销、重复 ID 替换；`Register` 只在启动期生效。
- 不支持 `charType=3+` 原生角色、完整独立新机制生成、物品/配方随角色注册；`CharacterUnlock` 已提供计数/规则/解锁查询，但图鉴暂不按解锁过滤。
- 外观不支持主菜单立绘、伤口头图、生成舱/过场图自定义；肢体/尾巴/面部贴图由 `BodySpriteResolver` 支持。
- 图鉴仅支持鼠标操作；没有搜索/分类/分页；角色很多时靠滚动。
- 不修改存档列表短名；不替换游戏语言文件；本地化通过 `LocalizedText` 在运行时解析。
- 当前针对游戏 1.1.0、CUCoreLib 1.2.1、Together 5.5.9、QoL 1.1.9 核对；升级游戏/前置后需重新验证补丁目标与读档路径。
- 本库是实验性外部组件，版本号与 API 仍可能调整；变更公开 API 时会递增 `CharacterRegistry.ApiVersion`。

## 11. 构建与检查

从仓库根目录构建（继承 `Directory.Build.props`；换游戏路径可传 `-p:GameDir=...`）：

```powershell
dotnet build src\外部mod\CUCharacterLib\CUCharacterLib.csproj -c Release -p:DeployOnBuild=false -p:UseSharedCompilation=false -p:NuGetAudit=false -nodeReuse:false
```

安装：把 `CUCharacterLib.dll`（以及内容模组 DLL）放到 `BepInEx/plugins/` 下，CCL 1.2.1 必须存在。当前工程已加入 `CUmod.slnx` 的 `/src/外部mod/`，不在 `DDExcNet.slnf`/`DDEN.Build.slnf` 默认构建范围，也不随 DDEN 套件打包。`decomp/ExText` 是本地测试夹具，不参与仓库构建。

## 12. 相关文档

- [CUCharacterLib 项目说明](../src/外部mod/CUCharacterLib/README.md)
- [CUCharacterLib 项目说明](../src/外部mod/CUCharacterLib/README.md)
- [自定义角色 Mod 交接状态单](character-mod-handoff.md)

*——本页由幼龙云协助整理，2026-12-19。*

## 13. 自定义角色能力管理与同步（0.2.0 新增）

边界：CUCharacterLib 只管理**自定义角色/种族**这一层；物品、配方、内容注册直接对接 CCL 公开 API，不经过本库。

### 13.1 `CharacterRuntime` 新增公开查询

```csharp
public static bool IsMultiplayerActive { get; }
public static bool TryGetBodyForClientId(uint clientId, out Body body); // 封装 CCL 内部 mapper
public static bool TryGetClientIdForBody(Body body, out uint clientId);
public static List<Body> GetPlayerBodies();       // 本地 body + CCL EnumeratePlayers 快照
public static bool TryGetLocalBody(out Body body); // 单机/主机/客机统一本地身体解析
```

### 13.2 `CharacterAuthority`：角色级权威 RPC

```csharp
public delegate JObject CharacterAuthorityHandler(Body body, JObject request);
public static bool RegisterHandler(string characterId, string operation, CharacterAuthorityHandler handler);
public static bool UnregisterHandler(string characterId, string operation);
public static IReadOnlyList<string> GetOperations(string characterId);
public static bool Request(string characterId, string operation, JObject payload = null, Action<JObject> onReply = null);
public static JObject Ok(JObject result = null);
public static JObject Fail(string reason);
```

- 单机与主机本地 body：`Request` 直接同步执行 handler，无网络往返。
- 客机：经 `cucharacterlib.authority.v1`（protocol v1）请求主机；主机用 sender 对应 `Body` 校验 `CharacterRuntime.Is(body, characterId)` 后分发；未注册 op 返回 `unsupported-operation`，异常/过大 payload/限流均返回 `ok:false` + `reason`。
- 内置保留 op `@bound.ensure` 由 `CharacterBoundItems` 处理。扩展不再自己开自定义网络频道或反射 CCL 内部 mapper。

### 13.3 `CharacterBoundItems`：角色绑定真实物品生命周期

```csharp
public static bool Register(string characterId, string itemId, string slotId,
    string desiredWearLimb = "UpTorso", int wearableVisualOffset = -1000, float condition = 1f);
public static bool TryGetRegistration(string itemId, out BoundItemRegistration registration);
public static IReadOnlyList<BoundItemRegistration> GetRegistrations(string characterId);
public static bool Ensure(Body body); // 权威端直接确保；客机本地 body 转发权威请求
```

- 物品本身仍由角色模组用 CCL `ItemRegistry.Register` 注册；这里只管理生命周期：权威端 `CustomInstantiate.InstantiateReturn` + `Body.WearWearable`、仅归属角色可拾取/佩戴/使用、丢弃后销毁地面复制并补发、打开玩家面板（`PlayerCamera.ToggleWoundView` 关闭→打开）检查与 `UpdateWearables` 刷新、`CharacterRuntime.Clear`/换角色时清理。无常驻每帧检查。
- 内置 Harmony 守卫覆盖 `Body.DoPickupCheck / AutoPickUpItem / PickUpItem / WearWearable / UseItem / DropItem(Item) / DropWearable(Item)`；只对通过 `Register` 申报的绑定物品生效。

### 13.4 `CharacterStates`：角色级键值状态（存档 + 权威同步）

```csharp
public static bool Declare(string characterId, string key);
public static IReadOnlyList<string> GetDeclaredKeys(string characterId);
public static bool TryGet(Body body, string key, out JToken value);
public static JToken Get(Body body, string key); // 深拷贝
public static bool Set(Body body, string key, JToken value); // 仅权威端；自动推送给所属客机
public static bool Remove(Body body, string key);
```

- `CharacterSaveProvider` payload 可选 `"states"` 字段（向后兼容旧档）；平面槽兼容层自动携带。
- 客机在本地角色应用/读档后自动向主机请求一次状态快照（`cucharacterlib.states.v1.get`）；权威端 `Set/Remove` 推送给所属 clientId。客户端要改状态时通过 `CharacterAuthority.Request` 的 handler 在主机调用 `Set`。

### 13.5 `CharacterCapabilities`：角色能力总览

```csharp
public static bool RegisterAbility(string characterId, string abilityId, string description = null);
public static IReadOnlyList<CharacterAbilityInfo> GetAbilities(string characterId);
public static CharacterCapabilityInfo Get(string characterId);
public static List<CharacterCapabilityInfo> GetAll();
```

汇总每个自定义角色的声明能力（`RegisterAbility`）、权威操作（`CharacterAuthority`）、状态键（`CharacterStates`）、绑定物品（`CharacterBoundItems`），并标注模板、占位状态。`CharacterDefinition.IsNetworkPlaceholder` 标识从主机静态快照学到的无本地 hook 定义。

### 13.6 静态角色定义快照

库通过 CCL 公开的 `MultiplayerSyncRegistry.RegisterModule("cucharacterlib.characters.v1", ...)` 注册静态模块，主机快照携带 `id/template/名称/短名/描述/癖好/三项属性与成长`。未安装角色扩展的客户端可得到占位 `CharacterDefinition`（无行为 hook）；之后本地真正 `Register` 会替换占位定义。角色运行时代码、贴图/皮肤/台词等仍由角色模组本地提供。

## 14. 种族开发扩展 API（0.3.0 新增）

### 15. 自定义模板槽位（0.4.0）

- **逻辑槽位**：`CharacterDefinition.SlotId` 默认等于 `Id`；`CharacterRuntime.GetSlotId/TryGetSlotId/IsSlot`、`CharacterRegistry.TryGetBySlot`。角色身份、选角、存档和联机同步继续使用 CharacterId，不依赖 `Body.charType`。
- **物理底模**：`CharacterDefinition.Template` 为空时按 `CharacterTemplateSlots.Register(slotId, baseTemplate)` 注册的底模解析，未注册则默认 `"experiment"`；可选 `"milky"`/`"dune"`。普通新角色只需唯一 `Id`，无需再适配 0/1/2 模板。
- **MP 边界**：Together 的 `CharacterSpawn.ClampChar` 和 `PlayerSavedState` 会把 `charType` 强制夹到 0..2，游戏多处也按 0..2 分支；CUCharacterLib 不把 `charType` 改成 3+。请用 ID/槽位和 `CharacterRuntime.Is(body,id)` 编写角色规则，`Template` 只决定身体预制体/骨骼底模。**禁止用 `charType` 或模板编号识别自定义角色。**

### 16. 角色计算器与注册写入链路（0.4.1）

```csharp
CharacterCalculations.Register(characterId, "dragon.armor", (ctx, baseValue) => baseValue * 2f, CharacterCalculationScope.Authority);
float value = CharacterCalculations.Evaluate(body, "dragon.armor", baseValue); // 仅符合 scope 的端实际计算
CharacterCalculations.EvaluateAndPublish(body, "dragon.armor", baseValue, out float authorityResult); // 权威端算完写 CharacterStates
CharacterCalculations.TryGetPublished(body, "dragon.armor", out float synced); // 客机读权威结果
```

- `Authority`（默认）：只在主机/单机计算；结果写入 `CharacterStates` 键 `calc:<name>`，经现有 `cucharacterlib.states` CCL 通道推送给所属客机，并随角色存档的 `states` 保存/恢复。客机请用 `TryGetPublished` 读取，缺失时才本地 `Evaluate` 或使用 baseValue。
- `Local`：仅拥有该身体的本地端计算，不发布权威值；`Both`：双端各自计算（适合纯展示/本地 UI，不应两方都写入权威状态）。
- 注册是内容模组本地行为（不跨端同步代码）；跨端只同步 ID、SlotId、静态定义、状态和计算结果。`SlotId` 现已进入 `CharacterIdentity`、网络 state（`slotId`）、CCL 静态定义快照（`slotId`）和 CCL 存档 payload（`slotId`，缺省回退 CharacterId，旧档兼容）。

### 17. 自定义身体模板注册（0.4.2，第一步）

```csharp
CharacterTemplates.Register("com.example.mymod:dragonbody", () => Object.Instantiate(myPrefab), "experiment");
// 或 CharacterTemplates.RegisterResource("...", "Special/Characters/MyRace", "experiment");
var definition = new CharacterDefinition { Id = "com.example.mymod:dragon", TemplateId = "com.example.mymod:dragonbody" };
GameObject go = CharacterTemplates.Spawn("com.example.mymod:dragonbody"); // 本地预制体工厂/资源
```

- `CharacterTemplateDefinition`：`Id`、`BaseTemplate`（0..2 物理兜底/骨架）、`Factory`（自定义 Prefab 生成器）或 `ResourcePath`。`TemplateId` 已进入 `CharacterDefinition`、CCL 静态定义快照（`templateId`）和 CCL 存档 payload（`templateId`）。
- **当前边界（务必知晓）**：这只是模板注册与本地 `Spawn` API；尚未接管游戏 `PlayerCamera.SpawnCharacter` 的主机/客机生成握手。下一步需要主机在分配逻辑槽位时广播自定义 `templateId`，各端查本地同名模板工厂生成同一身体，并以 Together 的 0..2 底模仅作网络兜底；在此之前请不要声称“已替换原版角色生成”。

> **0.3.3 补充：绑定物品进图发放**。`CharacterRuntime.Apply` / `ApplyRestored` 现在会调用 `CharacterBoundItems.QueueEnsure(body)`，不再等玩家（或主机）打开面板：权威端在身体佩戴槽就绪后直接创建并佩戴；客机只对自己的本地身体请求主机补发，看到已佩戴即从队列移除。打开面板的检查保留兜底；待发放队列为空时 `CharacterBoundItems.Tick` 无开销。

这些 API 面向“自定义角色/种族开发常用能力”，不包含完整自定义技能树/额外肢体/自定义骨架；这些仍由角色扩展实现。

### 14.1 初始物品 `StartingItems`

```csharp
public sealed class CharacterStartItem { public string Id; public int Count = 1; public float Condition = 1f; }
public List<CharacterStartItem> CharacterDefinition.StartingItems;
```

- 仅在**新档首次套用**（`CharacterRuntime.Apply(..., applyStats:true)` 且非读档）由权威端发放；`ApplyRestored`/读档不会重发。
- `CharacterLoadout` 等 `Body.slots` 就绪后创建物品并 `AutoPickUpItem`，每个角色只发放一次；超时/创建失败记日志。`Count` 上限 50，`Condition` 0..1。随机池/`UsedOnSpawn` 暂未纳入（用扩展自行处理）。

### 14.2 角色修正 `CharacterModifierProfile`

```csharp
public CharacterModifierProfile CharacterDefinition.Modifiers;
// MoveSpeedMultiplier, JumpSpeedMultiplier, SkinHealMultiplier, ImmunityBonus,
// BloodVolumeMax, HeatResistance, ColdResistance,
// WeightCapacityBonus, HungerThirstRateMultiplier,
// HungerRateMultiplier, ThirstRateMultiplier, StaminaDrainMultiplier,
// MoodFloor, NegativeMoodLossMultiplier, OrdinaryMoodGainMultiplier, NauseaImmunity,
// CorpsePenaltyImmunity
public static CharacterModifierProfile CharacterModifiers.Get(Body body);
```

- `MoveSpeedMultiplier` 与 `JumpSpeedMultiplier` 由库的 Harmony 后置自动乘到 `Body.actualMaxSpeed` / `actualJumpSpeed`（0.1..10 安全范围）。
- **0.4.3 起自动消费的通用规则**（全部为中性默认，非自定义角色零影响）：
  - `StaminaDrainMultiplier`（0..10，默认 1）：`Body.HandleBody` / `Jump` / `Attack` 中只缩放体力净减少量，体力回复不变；0 = 这些路径不掉体力。
  - `HungerThirstRateMultiplier`（旧字段，0.05..10，默认 1）现在同时乘到 `Body.get_BaseHungerRate` 与 `Body.BaseThirstRate`；`HungerRateMultiplier` / `ThirstRateMultiplier` 在它之上分别再乘饥/渴。
  - `NauseaImmunity`（默认 false）：`HandleBody` 后置对角色保持 `sicknessAmount = 0`（沙丘式反胃免疫）。
  - `CorpsePenaltyImmunity`（默认 false）：由 `CharacterCorpseGuard` 对尸体目击/破坏的 `happiness`、`sicknessAmount`、`eyeScareTime` 惩罚做快照回滚（原版 `CorpseScript` + 可选的 Together `CorpseScriptMultiplayerRewrite`）；**不读写 `Body.charType`**，详见第 19 节。
  - `MoodFloor`（-100..100，默认 -100 不设额外下限）、`NegativeMoodLossMultiplier`（0..1，默认 1）、`OrdinaryMoodGainMultiplier`（0..1，默认 1）：由 `CharacterMood` 统一执行，详见第 18 节。
- **角色耐热/耐寒（0.3.2 边界）**：`HeatResistance` / `ColdResistance` 取 0..1（超出范围夹取），库在 `Body.HandleBodyTemperature` 后置按原版计算后的净变化做耐受缩放：37°C 以上的升温部分乘 `1 - HeatResistance`，37°C 以下的降温部分乘 `1 - ColdResistance`。100% 只抵消对应方向经过此方法的温度变化，**不是 37°C 死锁/全量温度免疫**；其他来源的直接体温写入、后续体温判定与专属“恒定 37°C”规则仍由角色扩展负责。其余生命/代谢字段仍是数据契约，由扩展规则读取应用。

### 14.3 发声样式 `TalkerStyle`

```csharp
public sealed class CharacterTalkerStyle { public Color? Color; public float FontSize; public TMP_FontAsset Font; }
public CharacterTalkerStyle CharacterDefinition.TalkerStyle;
```

- 身份套用后及 `Talker.Start` 后自动应用到本地/远端身体的气泡 `TextMeshPro`；`FontSize <= 0` 保持预制体默认。

### 14.4 能力生命周期 `CharacterAbilities`

```csharp
public abstract class CharacterAbility {
    public virtual void OnAttached(Body body);
    public virtual void OnDetached(Body body);
    public virtual void TickAuthority(Body body, float deltaTime);
    public virtual void TickLocal(Body body, float deltaTime);
}
public static bool CharacterAbilities.Register(string characterId, string abilityId, Func<CharacterAbility> factory);
public static IReadOnlyList<string> GetRegistered(string characterId);
```

- 库在角色身份首次套用/读档恢复时 `Attach`（每 body 每能力一个实例），清除/换角色时 `Detach`；`Tick` 只遍历已激活实例，`TickAuthority` 仅权威端、`TickLocal` 仅本地身体，异常按能力记日志一次。无能力注册时零开销。具体效果与输入绑定由扩展实现；状态/网络请用 `CharacterStates` / `CharacterAuthority`。能力会出现在 `CharacterCapabilities.GetAll()` 的 `ability:<id>` 条目。

### 14.5 解锁与计数 `CharacterUnlock`

```csharp
public static bool CharacterUnlock.RegisterRule(string characterId, Func<CharacterUnlockContext, bool> rule);
public static bool IsUnlocked(string characterId); // AlwaysUnlocked → true；PlayerPrefs 已解锁 → true；否则评估规则
public static void MarkUnlocked(string characterId);
public static void ResetUnlocked(string characterId);
public static void Record(string category, string key, int amount = 1);
public static int GetCount(string category, string key);
```

- 解锁标记和计数保存在 `PlayerPrefs`（`net.cucharacterlib.unlock.*` / `net.cucharacterlib.count.*`），跨存档全局；`Record` 由扩展/后续事件桥调用（库暂未自动挂击杀/制作等游戏事件）。图鉴/选角 UI 目前仍显示所有角色，解锁筛选待接线。

## 18. 0.4.3：通用规则下沉与稳定性修正

### 18.1 `CharacterMood`：通用心情护栏

```csharp
public static class CharacterMood
{
    public static void Track(Body body);              // 捕获基线并纳入每帧监督（仅当修正档调了心情参数）
    public static void AllowGain(Body body, float delta); // 权威端：把一次有意的正向变化列入完整放行
}
```

- 修正档中 `MoodFloor` / `NegativeMoodLossMultiplier` / `OrdinaryMoodGainMultiplier` 任一非中性时，库在 `CharacterRuntime.Apply/ApplyRestored` 成功套用后自动 `Track`；`Plugin.LateUpdate` 中权威端执行 `Enforce`（未放行的正向超额乘 `OrdinaryMoodGainMultiplier`，低于基线的负向变化乘 `NegativeMoodLossMultiplier`，再钳 `MoodFloor`），双端执行 `ClampFloor`。
- 扩展在“有意给心情”的来源里先 `CharacterMood.Track(body)`（若身体尚未被跟踪）再修改 `happiness`，然后 `AllowGain(body, delta)`；例如肉食奖励、营养满足、长老/生物击杀奖励。龙裔扩展 0.1.19 起不再自带 `MoodGuard`，这些数值改由 `CharacterModifierProfile` 声明。
- 只跟踪声明了非中性心情参数的角色身体；无此类角色时 `LateUpdate` 零遍历。身份清除/切换时基线自动重置。

### 18.2 运行时与联机稳定性

- 身份切换/清除：先卸载能力、初始物品队列、绑定物品队列与状态，恢复旧角色的 `Tint` 颜色及 `BodySpriteResolver` 替换过的肢体/尾巴/面部贴图，再调用旧定义的 `OnClear`；空闲 `CharacterIdentity` 组件原地复用，避免 Unity 延迟销毁导致同帧“清除后重新套用”复用待销毁组件。
- `RefreshLocalBody` 改用 `CharacterRuntime.TryGetLocalBody`（CCL/联机安全），不再直接信任读档期间可能被临时切换的 `PlayerCamera.main.body`。
- `CharacterStates` 快照请求：先登记 in-flight 标记再发送（失败可重试，不会永久卡死）；应答绑定请求时的角色 ID 与本次标记，旧角色/旧会话的迟到回包直接丢弃；快照替换本地状态。联机会话结束时清空快照标记，下次入房会重新拉取。
- `CharacterBoundItems`：修复 `CleanupDropped` 中“销毁时已从跟踪表移除、随后又 `RemoveAt`”导致误删下一项或越界的问题；佩戴判定校验槽位中物品 ID，必须是登记的绑定物品而非任意占位物。
- `CharacterCalculations.EvaluateAndPublish` 的返回值现在真实反映 `CharacterStates.Set` 是否成功。
- `CharacterNetwork` 待广播的读档身体带 60 秒过期时间，并对已无身份的条目即时出队，避免永久滞留；本地身体解析统一走 CCL。

### 18.3 龙裔扩展 0.1.19 的对应变化

- 龙裔通过 `CharacterModifierProfile` 声明：体力消耗 ×0.2、饥 ×1.6、渴 ×0.8、反胃免疫、心情下限 50、负面损失 ×0.5、普通正面保留 ×0.5；扩展内原来的体力三补丁、代谢两补丁与 `MoodGuard` 已删除。
- 龙裔专属规则仍留在扩展：37°C 恒温、原液减半、肉食/生物击杀/营养/长老心情白名单、食物危害回滚、爪甲、单机无芯片等。库不接管 37°C 恒温。

## 19. 0.4.4：尸体惩罚免疫自搓守卫（不再借用 Dune `charType=2`）

```csharp
definition.Modifiers = new CharacterModifierProfile { CorpsePenaltyImmunity = true };
```

- **问题**：旧实现（龙裔 0.1.19 及以前）在 `CorpseScript.OnDestroy/OnWillRenderObject` 与 Together `CorpseScriptMultiplayerRewrite.OnDestroy/SlowUpdate/OnWillRenderObject` 前后把龙裔 `Body.charType` 临时改成 `2`（沙丘），借原版/Dune 分支跳过惩罚。执行期间所有模组都会把龙裔看成沙丘，且依赖模板分支，极不安全。
- **新实现 `CharacterCorpseGuard`**：不再写入 `charType`。对声明 `CorpsePenaltyImmunity` 的角色，在目标方法执行前只快照会被惩罚的 `happiness` / `sicknessAmount` / `eyeScareTime`，让原方法照常执行（音效、血迹、掉落、台词、去敏 `desensitizedMult *= 0.9`、`corpsesSeen++`、注视坐标等都保留），随后在 Postfix 与 Finalizer 中把惩罚字段恢复为快照。非声明角色不快照、不回滚。
- **原版 `CorpseScript`**：只处理 `PlayerCamera.main.body`。`OnDestroy` 回滚心情与受惊；`OnWillRenderObject` 回滚心情、疾病与受惊。
- **Together 重写**（库内反射安装，缺失只记日志）：`SlowUpdate` 仅回滚心情与疾病（原版 Dune 分支同样保留 `eyeScareTime=4`、去敏与评论）；`OnWillRenderObject` 仅回滚受惊；`OnDestroy` 回滚心情与受惊。因为不再跳过整个 `charType!=2` 分支，破坏尸体时的 `breakcorpse` 台词现在会按原版条件正常出现（旧借 Dune 分支会跳过它）。
- **食物/生肉路径**：不属于 `charType=2` 借用。龙裔 `FoodUseActionWrapPatch` 对 `Item.GlobalItems[*].useAction` 用「按角色身份开始事务 → 原版 useAction → 只对龙裔回滚危害数值」的自有逻辑（`FoodTraits.Capture/After`）；黄色肉块 `experimentflesh` 等原版里 `if (body.charType != 2) happiness -= ...` 的惩罚由该快照回滚抵消，再按肉食品质追加 `RawMoodBonus=1.5` 并 `CharacterMood.AllowGain`，全程不修改 `charType`。`Body.Eat` 的沙丘禁食分支对龙裔（charType 0）不生效，果实/叶片/餐食仍可食。
