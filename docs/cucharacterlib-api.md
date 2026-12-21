# CUCharacterLib 角色开发指南与 API

适用于本次构建的 **CUCharacterLib 0.4.4 · API v1**，插件 GUID 为 `net.cucharacterlib`。依赖 BepInEx 和 CUCoreLib（CCL，`net.cucorelib`）。Together、QoL 和 DDEN 均为可选组件。相同版本号的旧 DLL 可能缺少本文的效果、Body 回调和物品绑定接口，开发与联机请使用同一批 DLL。

## 先选入口

| 想做什么 | 从哪里开始 | 谁负责剩下的工作 |
|---|---|---|
| 选角、图鉴、初始属性、皮肤、台词 | `CharacterDefinition` → `CharacterRegistry.Register` | 角色包提供素材和文案 |
| 改自己的医疗面板 | `MedicalDisplayName`、`MedicalHeadResolver` | 仅在本机查看自己时生效，头像由角色包提供 |
| 改移速、护甲、心情、恢复 | `Modifiers` 常驻，`CharacterEffects` 临时增减 | 非原生伤害和食物特例由角色包处理 |
| 每隔一段时间执行、按属性成长 | `CharacterBodyAbility`、`CharacterCalculations` | 角色包决定公式、阈值和触发时机 |
| 跨角色复用行为 | `CharacterAbilities.RegisterFor` | 每个身体创建独立实例 |
| 保存进度、联机点技能 | `CharacterSkills`、`CharacterStates`、`CharacterAuthority` | 自身技能可自动扣体力和计冷却。自定义目标由主机核验 |
| 恢复断肢、预防特定伤害 | `CharacterRecovery.TryRegrow`、`PreventInjury`、分类护甲 | 不复活，不替换义肢，不修改原版骨架 |
| 临时变色、队友范围效果 | `VisualStyle`、`CharacterSocial.VisitNearby` | 显示由各端计算，玩法由权威端结算 |
| 开局送物品、提供专属合成工具 | `StartingItems`、`CharacterBoundItems` | 物品、穿戴槽、工具品质和配方由 CCL 与角色包提供 |
| 解锁角色、查询已声明能力 | `CharacterUnlock`、`CharacterCapabilities` | 扩展接入条件和展示入口 |

**权威端**指单机或联机主机／专服。**本地端**指控制这个身体的玩家。房主可能同时满足两者。伤害、治疗、发物品和持久状态只在权威端结算一次。

## 1. 注册第一个角色

角色工程引用游戏、Unity、BepInEx 和 `CUCharacterLib.dll`。使用 JSON 接口时再引用游戏环境的 Newtonsoft.Json。以下插件可独立注册一个继承实验体的角色。

```csharp
using BepInEx;
using CUCharacterLib;

[BepInPlugin("example.wanderer", "Wanderer", "1.0.0")]
[BepInDependency("net.cucharacterlib")]
public sealed class WandererPlugin : BaseUnityPlugin
{
    private const string Id = "example.wanderer:main";

    private void Awake()
    {
        CharacterRegistry.Register(new CharacterDefinition
        {
            Id = Id,
            Template = "experiment",
            Name = new LocalizedText("旅人", "Wanderer"),
            Description = new LocalizedText("擅长远行。", "A tireless walker."),
            Stats = new CharacterStats
            {
                Strength = 10, Resilience = 12, Intelligence = 9,
                ResilienceGain = 1.2f
            },
            Modifiers = new CharacterModifierProfile
            {
                ArmorMultiplier = 1.25f,
                StaminaDrainMultiplier = 0.8f
            }
        });
        CharacterAbilities.Register(Id, "rest", () => new RestAbility());
    }

    private sealed class RestAbility : CharacterBodyAbility
    {
        private static readonly CharacterModifierProfile Recovery =
            new CharacterModifierProfile { PainRecovery = 0.5f };

        public override float IntervalSeconds => 1f;
        public override void TickInterval(Body body, float elapsed)
        {
            CharacterRecovery.Apply(body, Recovery, elapsed);
        }
    }
}
```

新开局选择旅人。无装备、无难度加成且出生保护结束后，肢体面板应显示 20% 防护。示例每秒额外减少 0.5 疼痛。若已在 `Modifiers` 设置相同恢复，移除示例能力以免重复计算。

### 身份与模板

| 标识 | 用法 |
|---|---|
| `Id` / `CharacterIdentity.CharacterId` | 全局唯一的角色种类，建议用插件 GUID 加短名。存档后保持稳定。注册忽略大小写，空 ID、未知底模、重复本地定义会被拒绝并记日志 |
| `InstanceId` | 一名角色实例的归属标识。同角色的两名玩家可以有相同 `CharacterId`，专属物品仍需按实例区分 |
| `SlotId` | 逻辑角色槽，默认等于 `Id`。与物品穿戴槽分开命名 |
| `Template` / `TemplateIndex` | `experiment`、`milky`、`dune` 对应原版 0、1、2。留空按槽解析，默认实验体。继承骨架、饮食和原版分支。保留 `Body.charType` 原值 |
| `TemplateId` | 自定义身体工厂或资源的标识。仅写这个字段不会替换原版出生流程 |

- `CharacterRegistry.ApiVersion` 为 1。`All` 枚举定义，`Registered` 监听注册，`TryGet` 和 `TryGetBySlot` 查询。`Register` 返回 void，排错时检查日志和查到的定义。
- `CharacterTemplateSlots.Register(slotId, baseTemplate)` 与 `TryGetBase` 管理逻辑槽。先注册槽，再注册角色。
- `CharacterTemplates.Register(templateId, factory, baseTemplate)` 或 `RegisterResource(templateId, resourcePath, baseTemplate)` 登记 `CharacterTemplateDefinition`。`TryGet`、`GetRegistered` 查询，`Spawn(templateId)` 显式生成对象。扩展负责接管生成、组件和骨架兼容、联网以及存档重建。
- `CharacterRuntime` 查询当前身体时用 `Is`、`TryGetId`、`TryGetDefinition`、`TryGetSlotId`、`GetSlotId`、`IsSlot`。定位玩家用 `GetActiveBodies(id)`、`GetPlayerBodies()`、`TryGetLocalBody`、`TryGetBodyForClientId`、`TryGetClientIdForBody`。权限判断用 `IsAuthoritative()`、`IsLocalBody(body)`、`IsMultiplayerActive`。专服上避免用主相机猜玩家。

### 定义里的其他字段

`CharacterTemplateDefinition` 的公开字段为 `Id`、`BaseTemplate`、`Factory`、`ResourcePath`。下表列出角色定义 `CharacterDefinition` 的常用字段。身体回调 `OnApply` 和 `OnClear` 的类型都是 `Action<Body>`。

| 字段 | 行为和限制 |
|---|---|
| `Stats` | `CharacterStats` 默认 Strength / Resilience / Intelligence 为 9 / 8 / 7。`StrengthGain`、`ResilienceGain`、`IntelligenceGain` 默认 1。初值用于新局，正常读档保留已成长属性 |
| `Name`、`ShortName`、`Description`、`Quirks` | `LocalizedText(中文, 英文)`，`Resolve()` 根据游戏语言取值。显示名可翻译，逻辑 ID 保持固定 |
| `VisualStyle` | 传入 Body，返回 `CharacterVisualStyle`，可分别设置 Body、Eyes、Tail 的 Color 乘色。只在启用时缓存肢体、脸和尾巴渲染器，排除物品。每帧只读计算，默认不改色，通道范围 0～1。换角时恢复颜色 |
| `PreventInjury` | 回调参数依次是身体、CharacterInjury、肢体。返回 true 阻止对应原版调用。Dismemberment 传入肢体，EyeLoss 和 Disfigurement 的肢体为空。各端使用同一条纯判断规则，不要在这里发物品或写存档 |
| `MedicalDisplayName` | 本地医疗面板种族名。按此字段、ShortName、Name 的顺序回退。联机名称栏只替换原版模板种族名，保留自定义昵称 |
| `MedicalHeadResolver` | 可选的无参函数，返回 `new MedicalHead(outline, fill)`。两张 Sprite 缺一就保留原图。切换查看对象时释放覆盖。由角色包缓存并销毁贴图，网络不传贴图或函数 |
| `Portrait`、`Tint`、`BodySpriteResolver` | 图鉴立绘、身体乘色、按原精灵名返回替换图。默认白色。扩展提供精灵、像素比例及兼容素材 |
| `Dialogue`、`PauseQuotes`、`DefaultDialogue`、`TalkReplacements` | `CharacterDialogueLine` 包含 `Key` 和中英字符串列表 `Chinese`、`English`，可用 `Resolve()` 取词。按游戏已有键接入，默认台词用于兜底，替换表按原文匹配 |
| `TalkerStyle` | `CharacterTalkerStyle.Color`、`FontSize`、`Font` 控制气泡。`CharacterTalkerStyles.ApplyTo(body)` 或 `ApplyTo(talker)` 重新应用。字体资源由角色包提供 |
| `OnApply`、`OnClear` | 套用和清除身份时回调。可重复进入，临时对象应配对释放。一次性发奖应记录状态 |
| `AlwaysUnlocked` | 默认 true。设为 false 后可通过 `CharacterUnlock.RegisterRule` 注册条件。`IsUnlocked` 查询并可记录达成，`MarkUnlocked` / `ResetUnlocked` 改标记，`Record` / `GetCount` 管理计数。`CharacterUnlockContext` 提供 CharacterId 与 Definition。数据在本机 PlayerPrefs，扩展需显式检查，不能当作服务器选角权限 |

图鉴由 `Menu.ShowPanel` 控制，默认开启。`Menu.PanelAnchorX` 和 `Menu.PanelAnchorY` 默认 0.665、0.72。Esc 或右键关闭图鉴，`Debug.LogMenuLayout` 默认关闭。装有 DDEN 时可通过配置桥调整。

龙裔 0.1.23 默认读取内嵌的 66×69 正面医疗图，沿用面板的伤情着色。外部皮肤可同时提供 `WoundView/headoutline.png` 和 `WoundView/headMiddle.png`，缺图或加载失败时整对回退到内嵌资源。只替换身体皮肤不会再自动生成医疗头像。使用 `new MedicalHead(outline, fill, fitToStock: true)` 可按图像与原图的像素尺寸比例调整显示区域。默认两参数构造保留原布局。

## 2. 属性、生命与增减益

将常驻值填入 `CharacterDefinition.Modifiers`。`EffectiveModifiers` 选用主机覆盖或本地配置。`CharacterModifiers.Get(body)` 再合并该身体的效果，返回值可能共享或缓存，请只读。默认倍率 1，额外恢复和加值 0，免疫关闭。

| `CharacterModifierProfile` 字段 | 库实际处理的范围 |
|---|---|
| `MoveSpeedMultiplier`、`JumpSpeedMultiplier` | 原版实际最大移速和跳速。外部直接改刚体速度的路径不在内 |
| `ArmorMultiplier` | 乘在 `Limb.GetArmorReduction()` 的正值结果上。面板百分比为 `100 × (1 − 1 / 最终倍率)`。基础 1 时，1.25 对应 20%，2 对应 50%。装备、难度、出生保护会改变结果。直接扣血不经过此公式 |
| `SkinHealMultiplier`、`MuscleHealMultiplier` | 缩放原版正向皮肤、肌肉愈合速率。零基础愈合需要额外恢复 |
| `HeatResistance`、`ColdResistance` | 0～1，减少体温在 37°C 以上继续升温或以下继续降温的变化。锁温、清中暑由扩展实现 |
| `HungerThirstRateMultiplier`、`HungerRateMultiplier`、`ThirstRateMultiplier` | 公共倍率分别乘饥饿、口渴倍率，作用于基础速率。食物营养和饮用效果另算 |
| `StaminaDrainMultiplier` | 缩放 HandleBody、Jump、Attack 内体力净消耗。单独改体力的物品和小游戏可能绕过 |
| `StaminaRecoveryMultiplier`、`EnergyDrainMultiplier`、`EnergyRecoveryMultiplier`、`BloodLossMultiplier` | 权威端按 Body.Update 前后净变化缩放。体力只处理净恢复，能量分正负，血量仅处理仍大于零的净损失。无法逐笔拆分同帧事件 |
| `ImpactArmorMultiplier`、`BiteArmorMultiplier`、`MeleeArmorMultiplier`、`ProjectileArmorMultiplier`、`ExplosionArmorMultiplier` | 按来源额外乘到护甲上。1 为原值，2 使经过该除数的伤害减半，正数限制到 0.1～10，非正数回退到 1。医疗面板仍显示基础护甲 |
| `HungerCapacity`、`ThirstCapacity` | 正有限值限制到 1～1000。默认 0 保留原版饥饿 125、口渴 250。同步修改 Eat 的饱腹判断与截断、HandleBody 的上限。设置口渴上限后 Drink 当次也限制正收益。原版警告、移动惩罚和 UI 刻度保持原值 |
| `SleepingRecoveryMultiplier` | 睡眠时缩放本配置的每秒恢复量，范围 0～10。手动 Apply 使用传入配置的倍率，默认 1 |
| `SicknessRecovery`、`HearingRecovery`、`TraumaRecovery`、`ShockRecovery`、`HemothoraxRecovery`、`StrokeRecovery` | 每秒减少反胃、听损、创伤、休克、血胸和中风值，最低到零 |
| `DryingRate`、`CleaningRate`、`ClawRecovery` | 每秒减少湿度与脏污、增加爪健康。爪健康最多恢复到 100 |
| `HugMoodMultiplier`、`HugReputationMultiplier` | 商人拥抱成功时分别缩放心情与声望正增量，范围 0～10。失败惩罚保留。多人只读取 Together 提交中的实际操作者，无法定位则跳过。普通心情倍率仍可继续影响结果 |
| `WeightCapacityBonus`、`WeightCapacityMultiplier` | 超重判定前按（原版负重上限 + 固定加值）× 独立倍率计算，倍率默认 1，正值限制在 0.1～10 |
| `BloodCapacityLiters` | 0 或非正、非有限值沿用原比例。正数限制到 0.5～50 L，按 5 L 基准设置 bloodScale。撤销效果或清除身份时恢复原比例。保留当前血量刻度，不改死亡阈值 |
| `LimbBleedRateMultiplier` | 肢体流血倍率。指定容量后，这条路径和 BloodLossMultiplier 各自再乘 5 / 容量，最终各限 0～10。龙裔只填 6 L，两条路径已分别得到 5/6，无需再手填。直接扣血、抽血和输血需单独核对 |
| `BloodRegenerationMultiplier`、`OxygenLossMultiplier`、`BrainDamageMultiplier` | 权威端按 Body.Update 内的净回血、净失氧和净脑损伤调整。仅处理更新后仍存活的身体，不能拦截致死伤或区分伤害来源 |
| `TraumaGainMultiplier`、`ShockGainMultiplier` | 同一更新内只缩放创伤与休克净增加值。上述倍率默认 1，范围 0～10，先于每秒额外恢复结算 |
| `NutritionMultiplier`、`FoodWeightMultiplier`、`HydrationMultiplier` | 权威端只缩放 Body.Eat 的正营养、正增重和 Body.Drink 的正补水，倍率 0～10。保留原版模板限制、饱腹上限、呕吐和物品流程。直接写字段的食物不经过这里 |
| `ImmunityBonus` | 周期检查后调整权威端免疫值与感染速度。免疫值限制在 0～200 |
| `SkinRecovery`、`MuscleRecovery`、`BleedingRecovery`、`BoneRecovery`、`PainRecovery`、`InfectionRecovery` | 每模拟秒对每个有效肢体增加皮肤和肌肉健康，减少流血、骨愈计时、疼痛和感染。骨愈到零调用 MendBone，感染清零可清标记。跳过断肢和义肢 |
| `BloodRecovery`、`BloodVolumeMax`、`OxygenRecovery`、`BrainRecovery` | 每秒恢复血容量、血氧和仍大于零的脑健康。BloodVolumeMax 默认 100，仅限制这条补血路径，其余恢复通常封顶 100。这条自动恢复路径不复活、不接回断肢 |
| `InternalBleedingRecovery`、`SepsisRecovery`、`RadiationRecovery`、`VenomRecovery` | 每秒减少内出血、感染性休克、辐射和毒素，最低到零 |
| `MoodFloor`、`NegativeMoodLossMultiplier`、`OrdinaryMoodGainMultiplier` | 心情下限默认 −100，损失与普通收益分开缩放。特殊奖励先实际加心情，再调用 `CharacterMood.AllowGain(body, 实际正增量)` 保留该部分。`Track(body)` 用于建立跟踪基准 |
| `NauseaImmunity`、`CorpsePenaltyImmunity` | 前者在 HandleBody 路径清反胃值，后者保护已覆盖的见尸、挖尸相关惩罚。食物中毒、任意心情事件和物种专属规则需要单独处理 |

`CharacterRecovery.Apply(body, profile, seconds)` 可在条件满足时手动结算正恢复，限存活身体、权威端和有效正时间。`CharacterModifiers` 还提供与上表同名的移动、跳跃、耐温、饥渴、体力消耗、心情查询，以及 `HasNauseaImmunity`、`HasCorpsePenaltyImmunity`。

读取血量用 `CharacterVitals.CapacityLiters(body)` 和 `CharacterVitals.BloodLiters(body)`。例如满容量 6 L 时，原版 bloodVolume 为 100、0、−100 分别表示 6、3、0 L。修改容量保留血量比例，不能把 bloodVolume 当作升数。

### 分类护甲与再生

`CharacterDamage.ArmorFactor(body, kind)` 返回额外倍率。下列方法中的 GetArmorReduction 读取会套用对应倍率。直接扣脑健康、强制断肢、装备磨损、其他模组自行扣血的途径没有统一换算。Together 重写或跳过原方法时，以实际经过的路径为准。

| CharacterDamageKind | 已接入的攻击入口 |
|---|---|
| Impact | Limb.ImpactDamage |
| Bite | SpiderHandler.DamageLimb 基类 |
| Melee | Together 的 DoPVPMeleeDamage |
| Projectile | TurretScript.Shoot 与 Together 的 Stolen_ShootApplyDamageLimb |
| Explosion | WorldGeneration.CreateExplosion |

`CharacterRecovery.TryRegrow(limb)` 由角色包在技能或定时能力里主动调用。只处理已同步、存活的自定义角色，单机或主机执行。先检查整条肢体链，含义肢、头部、要害或其他身体的部位时拒绝。原版 Reattach 会接回该肢端链上的所有缺失部分。不会生成新物品、自动恢复装备或复活，也没有默认再生时间。龙裔沿用体质超过 22 时预防断肢、失眼、毁容的规则。

### 临时效果示例

在权威端持有 `Body body` 的方法中调用。下例让走护甲路径的伤害在 8 秒内再减少 20%。

```csharp
bool applied = CharacterEffects.Apply(body, new CharacterEffect
{
    Id = "example.wanderer:guard",
    Attribute = nameof(CharacterModifierProfile.ArmorMultiplier),
    Operation = ModifierOperation.Multiply,
    Value = 1.25f,
    Duration = 8f,
    Stacking = EffectStacking.Replace,
    Persistent = false
});
```

- `Attribute` 只接受修正档公开的 float 字段，不能切换布尔免疫。`Value` 必须有限。相同身体最多 128 条，`MaxStacks` 默认 1，范围 1～128。检查 `Apply` 的返回值，用 `Stacks(body, id)` 计数，`Remove(body, id)` 删除同 ID 全部效果。
- 先加 `Add`，再乘 `Multiply`，然后覆盖 `Override`，最后 `Minimum` 设下限、`Maximum` 设上限。效果合并后仍受具体字段的处理范围限制。
- `Refresh` 默认只刷新已有第一条的时间，**改变数值用 Replace**。`Stack` 共享刷新时间，未满时增加一层。`Independent` 各层独立计时，满层拒绝。`Replace` 先移除同 ID 再写一条。
- `Duration` 用模拟秒，0 表示持续到移除，负数无效。`Persistent` 默认 true，关闭后仍可同步给拥有者，但不随存档保存。按等级派生的加成建议关闭持久化，在挂载、恢复、属性变化时重算。避免每帧重复发布。

## 3. 复用能力与 Body 更新

`CharacterAbilities.Register(characterId, abilityId, factory)` 注册行为。`RegisterFor(characterIds, abilityId, factory)` 复用到多个角色，`GetRegistered(characterId)` 查询。工厂每次返回新实例，冷却、上次等级和身体引用放在实例字段中。注册应在进图之前完成。

| 回调 | 合适的工作 |
|---|---|
| `CharacterAbility.OnAttached(body)` | 绑定后建立缓存和默认值。先读已恢复状态，避免覆盖旧进度 |
| `OnStateRestored(body)` | 存档或完整状态恢复后重建派生数据。可能紧跟挂载发生，需要允许重复执行 |
| `OnDetached(body)` | 还原自己改动的显示、解绑事件、释放引用 |
| `TickAuthority(body, deltaTime)` / `TickLocal(body, deltaTime)` | 权威逻辑与本地表现。与 Body 回调分开调度，同一项恢复只选一个位置 |
| `CharacterBodyAbility.BeforeBodyUpdate` / `AfterBodyUpdate` | 继承 CharacterAbility。读取 `CharacterUpdateContext.IsAuthority`、`IsLocal`、`DeltaTime`。前置之后记录能量、体力和血量基准，后置之前结算净变化、恢复和效果时间 |
| `OnLevelsChanged(body, previous, current)` | 权威端在 AfterBodyUpdate 前合并一次变化。CharacterLevels 包含 Strength、Resilience、Intelligence。挂载与读档重设基线，初始化逻辑放在 OnAttached 和 OnStateRestored。技能对象延迟就绪时首次按零基线通知 |
| `OnIntake(body, intake)` | 权威端在原版进食或饮水方法执行后通知。CharacterIntake 的 IsDrink 区分饮水，FoodType 是原版整数，饮水为 0。Nutrition、Weight、Hydration 是实际净变化，可能为零或负。回调不保证吃下成功，也不提供物品 ID。不要在回调里再次调用同一进食方法 |
| `IntervalSeconds` / `TickInterval(body, elapsed)` | 间隔默认 0，正值启用。权威端在 AfterBodyUpdate 后累计，到期只调用一次并传实际累计秒数。按 elapsed 结算可避免随帧率变化 |

Body 回调只处理已激活、存活、原更新执行且不在加载中的身体。客户端仅处理本地身体。更新中死亡或更换身份会跳过后置。回调无取消原版更新的返回值。避免每帧扫描世界、整包物品或发 RPC。

### 主动技能和附近玩家

加载时注册一次。下面是一个独立示例，施放时消耗 15 体力，20 个模拟秒内不能重复施放。示例不会给龙裔添加新按键。

```csharp
CharacterSkills.Register(Id, "mend", 20f, body =>
{
    foreach (var limb in body.limbs)
        if (CharacterRecovery.TryRegrow(limb)) return true;
    return false;
}, staminaCost: 15f, canUse: body => body.hunger > 20f);

// 在本地按键按下或按钮点击时调用一次
CharacterSkills.Request(Id, "mend", reply => Logger.LogInfo(reply.ToString()));
```

- `Register(characterId, skillId, cooldownSeconds, execute, staminaCost, canUse)` 要求正有限冷却和非负有限消耗。同角色同名操作拒绝重复注册。主机按发送者找到本人，核对角色实例、存活、清醒、同步、体力和冷却。canUse 只读，execute 只接收本人身体。返回 false 或抛错时撤销体力扣除与冷却，扩展自身的其他修改需自行处理。
- `Request` 使用原有 CharacterAuthority 通道。单机和房主同步返回结果，客户端返回是否发出请求，最终读回调里的 ok 和 reason。角色包自行绑定按键。不要每帧发包。
- `IsCoolingDown(body, skillId)` 判断是否冷却。冷却随实例保存、重连恢复，占一个效果名额。保留 `cucharacterlib.skill.` 前缀和内部 `$timer` 属性。通用 `CharacterEffects.Remaining(body, effectId)` 取最长剩余秒数，未找到为 0，永久效果为正无穷。权威端计时，拥有者只在收到状态时刷新数值，不应将客户端读数当作逐帧倒计时。
- `CharacterSocial.VisitNearby(source, radius, visit)` 仅权威端遍历已知玩家，返回调用次数。按二维世界距离筛选，排除本人和死亡身体，包含原版玩家。建议在 TickInterval 中调用。单独判断用 `InRange(source, other, radius)`。队伍、视线和是否允许增益由角色包判断。
- 动态外观可写成 `definition.VisualStyle = body => new CharacterVisualStyle { Eyes = body.sleeping ? Color.gray : Color.white };`。只改变显示，不改 AI 仇恨或碰撞。其他客户端无法读取玩家私有状态，跨端一致的外观应使用各端都能看到的身体数据。

### 公式与能力目录

- `CharacterCalculations.Register(characterId, key, calculation, scope)` 注册 `CharacterCalculation(context, baseValue)`。`CharacterCalculationContext` 提供 Body、Definition、SlotId、IsAuthority、IsLocal。`CharacterCalculationScope` 可选 Authority（默认）、Local、Both。`GetRegistered` 列出键，`Evaluate` 在无匹配或无权限时返回基础值。注册公式后还需在使用处主动调用。
- 要让拥有者读取权威结果，用 `EvaluateAndPublish(body, key, baseValue, out result)` 或 `Publish`，再用 `TryGetPublished` 查询。结果占用 `calc:` 前缀并随角色状态保存。仅本地预览无需发布。
- `CharacterCapabilities.RegisterAbility(id, abilityId, description)` 声明说明文字。`GetAbilities` 返回 `CharacterAbilityInfo`，`Get` / `GetAll` 返回 `CharacterCapabilityInfo`，包含 CharacterId、Name、IsPlaceholder、Template、AuthorityOperations、StateKeys、BoundItems、Abilities。登记说明不会执行技能。

## 4. 存档和联机

### 哪些数据会留下来

| 数据 | 保存和恢复方式 |
|---|---|
| 身份 | CCL 身体提供器 `net.cucharacterlib.character.v1` 保存 id、instanceId、slotId、templateId、template 和可选 states。原版仍保存模板与游戏属性 |
| 自定义进度 | `CharacterStates` 保存每个身体的 JSON 值。技能计数、解锁进度和自建计时器由扩展写入。CharacterSkills 的冷却自动保存。普通 C# 字段不会自动保存 |
| 增减益 | 持久效果保存当前剩余时间。非持久效果由扩展在恢复时重建。保留内部键 `cucharacterlib.effects.v1` |
| 专属物品 | CCL 物品提供器 `net.cucharacterlib.bound.v1` 保存绑定信息。物品本身依赖游戏和 CCL 的物品存读档 |
| 本机偏好 | `CharacterUnlock` 使用 PlayerPrefs，与角色实例进度分开 |

`CharacterStates.Declare(characterId, key)` 声明键供目录查询，`GetDeclaredKeys` 枚举。实际值用 `Set`、`Remove` 写入，`Get`、`TryGet` 读取。使用稳定且带命名空间的键，结构升级时在 JSON 中放版本号。读取后修改要再次 Set。避免把逐帧变化的数值写成网络状态。

本批状态推送、删除和快照都带实例标识。新实例不接收带有其他实例标识的旧状态。旧格式消息缺少标识时仍按角色 ID 兼容处理。

Together 同层重连时，主机把角色记录附在该玩家的断线快照上，恢复后向客户端同步。跨层和重新开服依赖玩家存档。旧档缺少角色记录时不按技能值猜测种族。升级或移除模组前备份存档。不要依赖 `OnApply` 反复重置技能、发开局物品或重解锁配方。

### 玩家自助重建角色

控制台提示为“重新读取存档中的有效身份信息，并重建”。

玩家进入联机世界后，在本人控制台执行 `cuchar_rebuild`。命令不带参数，房主也只能恢复自己。专服控制台不能代执行。每个身体每 5 秒最多读档一次。主机和客户端都要更新角色库。

命令注册为 Together 本地命令，管理员模式下也留在本人客户端。远程请求通过 `cucharacterlib.rebuild.v1` 发送空对象，主机按连接发送者双向核对 Body，不接受目标编号。命令不要求开启作弊，不调用作弊检查，也不读写成就禁用标记。已有的成就限制保持原状。

角色包可在按钮点击时调用 `CharacterRuntime.RequestSelfRebuild(message => UnityEngine.Debug.Log(message))`。回调收到的是用户提示，远程回复异步到达。接口不接受玩家、角色或路径参数。不要在 Update 中轮询。若本局尚未成功自动或手动保存，当前槽位没有有效记录时只返回提示，不创建存档、不套用身份、不发起角色同步。已有可读存档时读取该文件，无法判断之后的保存尝试是否失败。

仅使用当前槽位中该玩家的角色库记录。记录需要明确的选角标记 `selected=true`、兼容的版本、已安装的角色、有效实例 ID 和匹配的原版底模。命令不接受角色名和文件路径。目标已有相同实例时只重发同步，不回滚状态。实例冲突、无记录或缺少角色包时拒绝重建。旧档仍可正常加载已有身份并随断线快照恢复，但旧版未区分手选和属性推断，缺少选角标记时不允许手动重建。

### 从客户端请求一次操作

网络频道常量可通过 `CharacterAuthority.Channel` 和 `CharacterStates.Channel` 查询。存档提供器的 GetVersion、Capture、Restore 由 CCL 调用，角色包直接使用状态接口即可。

以下方法可放入上面的插件类。在 `Awake` 注册角色后调用一次 `RegisterMark()`，按钮中调用 `RequestMark()`。示例保存一个布尔标记，重复请求不会累计奖励。

```csharp
private const string Mark = "example.wanderer:marked";

private static void RegisterMark()
{
    CharacterStates.Declare(Id, Mark);
    CharacterAuthority.RegisterHandler(Id, "mark", (body, request) =>
    {
        if (!body.alive) return CharacterAuthority.Fail("dead");
        if (CharacterStates.Get(body, Mark)?.ToString() == "1")
            return CharacterAuthority.Ok();
        return CharacterStates.Set(body, Mark, new Newtonsoft.Json.Linq.JValue(1))
            ? CharacterAuthority.Ok()
            : CharacterAuthority.Fail("write-failed");
    });
}

private static void RequestMark()
{
    CharacterAuthority.Request(Id, "mark", null, reply =>
        UnityEngine.Debug.Log(reply.ToString()));
}
```

1. `RegisterHandler` 注册 `CharacterAuthorityHandler(Body, JObject)`。主机按发送者查找身体并验证角色。扩展仍需校验参数、目标、距离、物品归属、资源、重复请求和冷却。不要信任客户端自报的身份。
2. `Request` 在单机和主机本地直接执行。在远程客户端，返回 true 只表示请求已送出，业务结果看回调的 `ok`、`result`、`reason`。用 `Reply`、`Ok`、`Fail` 构造回复。`GetOperations` 查询，`UnregisterHandler` 注销。保留内部操作 `@bound.ensure`。
3. 身份选择、广播和握手使用 `cucharacterlib.select`、`cucharacterlib.state`、`cucharacterlib.hello`。权威操作使用 `cucharacterlib.authority.v1`，`ProtocolVersion` 为 1。`cucharacterlib.states.v1` 推送拥有者状态与快照。不要假设其他玩家持有完整私有状态。
4. CCL 静态同步可传名称、说明、模板、三维属性与修正档。`IsNetworkPlaceholder` 表示占位定义。代码、皮肤、物品资源、配方与能力工厂仍需各端安装。扩展使用角色库公开接口，避免反射内部玩家映射或另建重复频道。

## 5. 初始物品和专属合成工具

### 绑定前的只读查询

| 调用 | 何时使用 |
|---|---|
| `CharacterRuntime.TryGetInstanceId(body, out var instanceId)` | 读取已激活角色的实例 ID。客户端还未收到分配时返回 false，不会新建 ID |
| `CharacterRuntime.IsBodySyncReady(body)` | 检查身体是否已结束加载。联机时还要求 Together 的 NetBody 已有 syncBody。只表示同步对象可用，发物品前仍需检查权威端、存活和槽位 |
| `CharacterBoundItems.TryGetEquipped(body, itemId, out var item)` | 查询指定槽中已穿戴且本人可使用的绑定物品。不会补发、穿戴或修复耐久 |

库会在同步对象就绪后发放初始物品和常驻绑定物品。队列有时限，初始物品最多等待 15 秒，常驻绑定物品最多等待 20 秒。`SetTemporary` 在同步未就绪时不能发放临时物品，调用方需等就绪后再尝试。

**开局送普通物品**时，在 `StartingItems` 添加 `CharacterStartItem`，设置 `Id`、`Count`、`Condition`。新局按队列生成真实物品并尝试自动拾取。单条最多 50 个，非正数量跳过，耐久默认 1。它不提供所有权保护。

**角色自带工具**需要真实物品。先用 CCL 注册物品、可穿戴属性、专用穿戴槽和配方识别的工具品质，再执行以下代码。物品 ID 和穿戴槽必须与注册值一致。

```csharp
bool registered = CharacterBoundItems.Register(new BoundItemDefinition
{
    CharacterId = Id,
    ItemId = "example.wanderer:kit",
    SlotId = "example.wanderer:kit-slot",
    BindingId = "kit",
    Kind = BindingKind.Intrinsic,
    AllowCrafting = true,
    AllowIngredientConsumption = false,
    InfiniteDurability = true
});
```

| `BindingKind` | 适用场景与边界 |
|---|---|
| `Intrinsic`（默认） | 身体自带工具。按角色实例绑定，默认防手动卸下、缺失补发、换角清理 |
| `Soulbound` | 归属个人，允许手动卸下。本人卸下后不应把它当成丢失再发一份 |
| `RaceRestricted` | 匹配角色种类即可使用。允许手动卸下和转移，不按个人实例独占，关闭换角清理与已知缺失补发。首次 Ensure 仍可能创建物品 |
| `Temporary` | 不随普通队列发放。权威端用 `SetTemporary(body, itemId, true/false)` 发放或回收。持续时间与读档重建由能力决定 |

- 简写为 `Register(characterId, itemId, slotId)`。`BoundItemDefinition` 继承 `BoundItemRegistration`。每个 ItemId 只能登记一次，BindingId 默认取 ItemId，同一角色不同绑定请用不同键。`TryGetRegistration`、`GetRegistrations` 查询。
- `DesiredWearLimb` 默认 UpTorso，`Condition` 默认 1。`WearableVisualOffset` 为登记字段，当前发放逻辑未使用它调整显示。`PreventManualRemoval`、`RestoreWhenMissing`、`RemoveOnCharacterChange` 默认开启，部分种类会覆盖这些值。
- `Ensure(body)` 优先校验已穿戴物品和本人物品栏，遇到槽位冲突或目标肢体缺失会失败。客户端只为本地身体请求权威处理。套用和读档通过有限重试队列处理，打开身体面板可触发检查。库不修改 `Body.DropItem`，也不持续扫描地面物品。
- `AllowCrafting` 控制配方匹配，`AllowIngredientConsumption` 默认关闭，`InfiniteDurability` 默认开启，控制已覆盖的配方消耗路径。虚拟品质不会凭空产生合成能力，配方解锁、真实材料消耗和特殊工具逻辑由扩展负责。
- 自定义交互先调用 `CanAccess(实际操作者, item, BoundOperation.Use)`。`BoundOperation` 还包括 Pickup、Wear、Craft、Transfer、Store、Trade。未登记物品或空物品会放行，调用方先检查对象有效性。不要用当前穿戴者替代实际操作者。
- 已覆盖拾取、穿戴、使用、拖拽入口、交易、容器装入和部分配方操作，并按 Together 版本匹配触及、偷取、强制穿戴、投掷和入座方法。第三方直接移物、定制交易或缺少操作者的配方路径无法保证全覆盖。扩展应在权威端再次检查操作权限。

## 6. 发布前检查

- 使用本批配套的角色库和角色 DLL。联机两端分别查看自己、队友，再切回自己，确认种族、昵称、伤情颜色和头像都正确。读档和重连后检查容量与等级效果，确认饮食只结算一次。

| 场景 | 应检查的结果 |
|---|---|
| 新局、存读档、身体重建 | 初始物品不重复，升级属性保留，持久效果剩余时间正确，派生效果无重复层 |
| 两人选同一角色 | InstanceId 不同，互相拾取、穿戴、交易、合成时按绑定种类处理。测试断线重连、死亡和换角 |
| 房主、专服、远程客户端 | 一次请求只结算一次，本地展示与主机结果一致。缺少角色包时检查占位和回退 |
| 性能与兼容 | 空闲时无重复发物或持续发包。检查 BepInEx 日志中的注册失败、缺失资源、补丁失败和回调异常 |

历史实机基线为游戏 1.1.0、CCL 1.2.1、Together 5.5.9、QoL 1.1.9，覆盖早期选角、身份与多人槽位。新增效果、身体回调和实例归属仍需在目标版本上实机验证。编译和模拟测试无法替代双人专服验收。

仓库中的实现位于 `src/外部mod/CUCharacterLib`。从仓库根目录运行 `dotnet build src/外部mod/CUCharacterLib/CUCharacterLib.csproj -c Release -p:DeployOnBuild=false`。该库独立构建，角色包需另行编译。
