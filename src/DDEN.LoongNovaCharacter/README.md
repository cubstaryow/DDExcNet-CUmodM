# DDEN.LoongNovaCharacter · LoongNova 龙裔扩展角色

> 位于 `src/DDEN.LoongNovaCharacter/`（纳入仓库与 `CUmod.slnx`）。依赖 [CUCharacterLib](../外部mod/CUCharacterLib/README.md) **0.4.4+** 与 `DDEN.LoongNova`（`com.dden.loongnova`，当前核对源码 1.2.8）。

> **0.1.20（当前，依赖 CUCharacterLib 0.4.4+）**：彻底移除证明“借 Dune 模板”的尸体补丁——删除 `CorpseDigMoodPatch`、`CorpseSightMoodPatch`、`TogetherCorpseMpDuneHooks` 与扩展侧 Together 反射安装，改为在 `Content.Modifiers` 设 `CorpsePenaltyImmunity = true`，由库 `CharacterCorpseGuard` 对原版 `CorpseScript` 与 Together `CorpseScriptMultiplayerRewrite` 做字段快照回滚；**任何代码都不再把龙裔 `Body.charType` 临时写成 `2`**。食物/生肉（黄色肉块 `experimentflesh` 等）原本就是扩展 `FoodTraits` 的角色快照事务（捕获 → 原版 useAction → 回滚危害 → 肉食 +1.5 全额心情），不依赖 Dune 模板；本轮文档一并写明。只输出 dist，未实机。
> **0.1.19（依赖 CUCharacterLib 0.4.3+）**：逻辑优化与通用能力下沉——体力消耗 ×0.2、饥 ×1.6、渴 ×0.8、反胃免疫、心情下限 50、负面损失 ×0.5、普通正面保留 ×0.5 改为在 `Content.Modifiers`（`CharacterModifierProfile`）声明，由库自动补丁与 `CharacterMood` 执行；删除扩展内重复的体力/代谢补丁与 `MoodGuard`。龙裔专属规则（37°C 恒温、原液减半、肉食/击杀/营养/长老白名单、食物危害回滚、爪甲、单机无芯片等）保留。另修：龙爪恢复加 Finalizer（异常也还原共享 AttackInfo/爪甲）；原液饮用 Finalizer 清理每身体队列；拒绝工具冷却改 `ConditionalWeakTable` 不滞留已销毁身体；注册表跟踪列表剔除已离开角色；删除未安装的死代码 `CraftCommit` 上下文/未使用的 `QualityToken`/旧生食集合。只输出 dist，未实机。
> **0.1.18**：口味/代谢/联机补全——渴消耗 ×0.8、饥消耗 ×1.6；龙裔心情下限 50（双端钳制）、负面损失按 `Rules/NegativeMoodLossFactor`（默认 0.5）缩减；拒绝凡俗工具时清除 Together `Body_UseItemInHand_MultiplayerPatch` 的预测使用/广播状态，避免其他客机执行 useAction 或播放声音。0.1.17 的肉食加心情、0.1.16 的生物击杀、0.1.13 的尸体重写钩子、0.1.12 的进图发放沿用。
> **0.1.13**：补齐 Together 的 `CorpseScriptMultiplayerRewrite.OnDestroy / SlowUpdate / OnWillRenderObject` 龙裔 Dune 借用钩子（主机权威的尸体目击/挖掘惩罚不再扣龙裔心情）；0.1.12 的进图发放与右键禁用沿用。
> **0.1.12（依赖 CUCharacterLib 0.3.3+）**：龙裔特质物品改为 **进图/身份套用即发放**——由 `CharacterBoundItems.QueueEnsure` 在新档、读档恢复、换角色进入世界时调度，权威端直接发放并佩戴，客机只请求主机补发；不再依赖“主机打开物品栏”触发。右键不消失沿用 0.1.11 的 `usable=false / usableWithLMB=false / autoAttack=false`。
> **0.1.10 混种族**：联机逻辑全部按 `CharacterIdentity` 的 per-body `Traits.IsOurs(body)` 判定，不依赖全局物种；主客机一龙一非龙时只处理龙裔身体。用食包装进一步限定：权威端处理所有身体，客机只预测本地身体，避免非主机端改写远端身体副本。
> **0.1.9**：在 0.1.8 基础上完成全文件联机审查：用 `Item.SetupItems` 后置包装 `Item.GlobalItems[*].useAction`（GunsawGenetics 做法，不再反射 Together 内部）；尸体两个 Harmony 补丁增加 Finalizer，异常时也恢复模板 `charType`；移除 `HiddenTraits.Tick` 与 `BodyUpdateUnifiedPatch` 重复的每帧温度/体重/描边写入（统一由后者维护）；`BreathTool` 注册成功后才置已注册标记。爪甲仍由身体 Update 前后置保持 100，主机偷取攻击/撬锁不磨损。
>
> **0.1.1 优化适配已完成**（历史记录；原优化方案文档已随文档整理移除）：QualityToken 当时改为世界作用域禁用态哑元（0.1.19 已删除该无用遗留）、热路径反射缓存/零装箱、Body.Update 合并为单对前后置、权威端心情护栏、长老死亡判定与范围发放、原液按 Body 隔离与按量折算、SolidFoodNutrition 食物识别、皮肤资源内嵌 + `CUCharacterLib.BodySpriteResolver` 原生管线（本机/远端）、无芯片退出恢复、配置项接入。详见文末《0.1.1 优化适配记录》。

## 角色定义

| 项目 | 值 |
| --- | --- |
| 程序集 / 插件 GUID | `DDEN.LoongNovaCharacter.dll` / `com.dden.loongnovacharacter`（v0.1.0） |
| 角色 ID | `dden.loongnova.character` |
| 名称 / 短名 | `龙域武库 · 龙裔` / `龙裔`（EN: `LoongNova · Dragonkin` / `DRAGONKIN`） |
| 模板物种 | `experiment`（`Body.charType` 仍为 0，不扩展原生角色枚举） |
| 属性 | STR 12 / RES 12 / INT 12，成长倍率均为 1.5 |
| 图鉴立绘 | 使用龙主提供的「疑惑」幼龙云图（`assets/portrait.png`，781×612 RGBA 透明底，0.1.0 内嵌资源）；不依赖皮肤模组 |
| 玩家外观 | `Tint = Color.white`，不再叠自身染色。**直接读取** `BepInEx/plugins/CustomSprites/幼龙云` 下的 Body/Head PNG，加载为 PPU 8、中心枢轴的 Sprite，替换本地玩家身体的 Limb、TailScript 与 FacialExpression 贴图（文件名与游戏原版贴图名对应）；每 0.5 秒检查并重套，不调用也不依赖 `皮肤-SkinSyncMod` |
| 出发前语 | `出发前，祂只留下一句话：『吾已知晓汝之愿。』`（位于图鉴 Description）。**全台词覆盖**：原版全部 86 个单参数 `Locale.GetCharacter(string)` 键（含 `bleeding`/`bleedingheavy`）+ 8 类暂停语录 `GetPauseQuote` + 玩家头顶硬编码气泡 `..!`/`..?`/`...`/`AAAHHHHHH!!!` 均有专属中英台词；缺键时走 `DefaultDialogue` 兜底，不再回落原版 |

## 被动实现状态（0.1.0 原型；历史表，当前行为以交接单 / 0.1.19 摘要为准）

| 设定 | 实现方式 | 状态 |
| --- | --- | --- |
| 力量/抗性/智力 12、各项成长 1.5 | `CharacterDefinition.Stats`，经 CUCharacterLib 套用与存档 | 已实现 |
| 心智更加成熟 / 出发前语 | 图鉴文案与台词；无独立数值机制 | 文案实现 |
| **[嗜血]** 只吃生食提升心情；龙域武库其余心情增加、长老击杀可生效，其余不生效 | 每帧 `LateUpdate` 心情护栏：只放行（1）生食回调（见下）给予的心情、（2）LoongNova `NutritionPatches.Satisfied` 的恢复、（3）`ElderThornbackBehaviour.OnDestroy` 的长老击杀 +40；其余正向 `happiness` 增量在帧末回退到基线。生食 = 23 个原版生食/生肉/生植物 ID（见 `Traits.cs` 的 `RawIds`），每次生食额外 +1.5 心情；非生食食物不再提升心情（部分甜食/熟食原版会加心情，被护栏拦截）。 | 已实现（原型） |
| **[龙之体质]** 任何食物都可以吃且不会有负面作用 | 在 `Body.UseItem` 前后快照：食物导致的 `sicknessAmount`、`radiationSickness`、毒素、`septicShock`、内出血、脑损伤、肢体疼痛/流血/感染/皮肤肌肉损伤回升；心情不低于食用前；呕吐等间接表现未全部拦截。食物识别为原版 43 个固体食物 ID 白名单（不含新模组食物与液体）。 | 已实现（白名单范围） |
| **[龙之心智]** 免疫精神抹除 | 拦截 `MindwipeScript` 的 `Start` / `Update` / `WipeRoutine`：本角色身上直接销毁组件并清空 `Body.mindWipe`，不触发失忆、昏迷、INT 清零；液体 `mindwipe`、`braingrow`、LoongNova 生体抹除弹等走该组件的路径都被免疫。 | 已实现（原型） |
| **[龙化原液处理]** 原液饮用不触发负面效果，正常生效正面效果但减半；神经韧性减半为清除神经快速增长但不给防护 | 在 `WaterContainerItem.Drink` 记录本次饮用的 LoongNova 原液 ID，拦截 `RawDragonPlasmaEffects.ApplyDrink`（不呕吐、不进入未处理龙原浆后效），改为半量正面效果：<br>· 医疗：`DragonLifeBlessing` 60s、快速期 5s、延迟 5s（无指定肢体爆发治疗）；<br>· 循环：`CirculationSupport.Remaining` 30s，不触发结束后的强制恢复昏迷；<br>· 再生：`LimbGrowth` 时长 22.5s、每肢最多 1 条分支，无昏迷/血液代价（通过 LoongNova `DelayedRegrowth.Schedule`）；<br>· 唤醒：`NeuralAwakening.Remaining` 90s，不进入强制睡眠；<br>· 神经韧性：`brainGrowSickness = 0`，脑健康 +5（半量），**不给予 `NeuralResilience.Charges` 防护**。饮用原液算一次半量正面效果，不按饮用量缩放。 | 已实现（数值为原型折算） |
| **[吐息]** 自身可提供无限的可龙化 / 可熔炼 / 热源 | `RecipeItem.GetMatchingItem` 后置：本机玩家为本角色且配方缺 `loongnova.dragonization` / `loongnova.smelting` / `heatsource` 的非消耗品质工具时，返回一个隐藏的虚拟木质方块 `Item`；`RecipeItem.UseItem` 前置跳过该虚拟物品的消耗与磨损，因此三类品质无限供应、不消耗真实工具耐久。 | 已实现（制造品质匹配） |
| **[龙之爪]** 挖掘速度提升、伤害提升、无角质层磨损 | `Body.Attack` 前置：`unarmed` 攻击 `damage ×1.5`、`structuralDamage ×1.5`、`cooldown ×0.75`；后置把 `clawHealth` 恢复为攻击前值（不磨损）。 | 已实现（原型） |
| **[无芯片]** 人类不可为吾安装这种人造物…… | 仅**单机**：本地玩家为该角色时，插件把 `WorldGeneration.world.SetUnchipped(true)`（游戏自带的无芯片模式：关闭芯片相关 UI/辐射等世界规则）；多人世界状态以主机为准，未强制，以免影响其他玩家。 | 部分实现（仅单机） |
| **[适应之龙躯]** 体质超过 22 级：不下颚缺失、不眼睛缺失、不断肢，自身恢复/防御大幅强化 | `skills.RES > 22` 时：`Limb.Dismember` / `Body.RemoveEye` / `Body.Disfigure` 前置取消；同时清理已置位的 `disfigured`/`eyeGone`/`bothEyesGone` 标记（已断肢不会凭空长回）；`Limb.GetArmorReduction()` 结果 ×2.0（所有走原生护甲减伤的伤害减半）；每帧仅权威端强化恢复：肢体皮肤/肌肉 +2/s、疼痛 -6/s、流血/感染 -1.5/s、骨愈计时 -1/s（愈合后 `MendBone`）、血容量/血氧 +1/s、脑健康 +0.3/s、内出血/感染性休克/辐射/毒素 -0.5/s。 | 已实现（原型） |
| **龙胃（隐性）** 反胃程度永远不增加 | `Vomiter.Update` prefix/postfix 把私有 `vomitTime` 清零（无论 `sicknessAmount` 多高都不会累积到 60 的呕吐阈值）；直接调用 `Vomiter.Vomit()` 的其它来源不拦截（龙化原液的呕吐已被原液特性拦截）。 | 已实现（隐性） |
| **龙躯（隐性）** 内出血恢复极快、不会中风（不受 RES>22 限制） | 对本角色始终生效：权威端每帧 `internalBleeding -= 8/s`（不要求 RES>22）；`strokeAmount` 在 `Body.Update` prefix/postfix 与每帧 Tick 强制归零，避免达到中风阈值及后续症状。 | 已实现（隐性） |
| **[恒温物种]** 不受任何温度影响 | `Body.Update` 前后置与每帧 Tick 强制 `body.temperature = 37f`（机制不变）；图鉴 Quirks 为 `[恒温物种] 不受任何温度影响。` | 已实现（原型） |
| **自动解锁龙域武库全部配方** | 权威端每帧把 LoongNova `RecipeKnowledge` 组件字段写为 `Stage=2`、`SupplyCrate=true`、`Smelter=true`；反射 postfix `RecipeUnlocks.Allows(recipe, body)` 对本角色恒 `true`；`Recipe.get_visible` prefix 对本角色且属 LoongNova 的配方（结果 ID 前缀 `dden.loongnova.`，或 items 含 `loongnova.dragonization`/`loongnova.smelting`/`dden.loongnova.*` 特定材料）直接返回 `true`，绕过原版 INT 可见性门槛。 | 已实现（原型） |

### 已知限制与风险

- **隐藏效果与配方解锁（0.1.0 后追加）**：龙胃/龙躯/变温物种/配方解锁未实机验证。配方解锁在多人时要求主机/专服也装有本扩展（状态只在权威端写入，客户端通过 `Allows` 与可见性补丁显示全部配方），且不保证绕过原版制作时的 INT 失误惩罚，未实测。
- **未实机验证**：仅从新位置 `dotnet build` 0 警告 0 错误；未部署到游戏目录、未启动游戏。原理来自 `decomp/game-20261215` 与 `src/DDEN.LoongNova` 源码核对，补丁目标与联机表现需龙主实机验收。
- **立绘**：内嵌 `assets/portrait.png`（由龙主提供的图转换，保留透明通道与完整构图；原图备份 `assets/portrait_source.webp`），加载失败时才回落 Experiment 模板立绘。
- **外观（直读幼龙云皮肤资源）**：不调用 SkinSyncMod、不修改其配置、不依赖其安装。只使用该皮肤目录的 `Body/*.png` 与 `Head/*.png`：没有实现 `baseSizes.json` 的尺寸归一（按 PPU 8，SkinSync 默认同一尺寸规则）、配件/翅膀、血液叠加、主菜单/选角立绘、伤口面板与语音替换（`幼龙云` 目录目前本身也只有 Body/Head）。只处理本地玩家；每次 Tick 对未带 `LNC:` 前缀的肢体/面部贴图重套，身体重建后自动恢复。若资源目录缺失则保持模板外观并记一次日志；与其他皮肤模组同时启用时可能互相覆盖（本插件每 0.5s 会重套自己的版本）。联机远端外观未实测。
- **联机**：角色身份/属性/图鉴/存档/联机同步由 CUCharacterLib 负责；上述机制只检查 `CharacterIdentity.CharacterId`，主机、客机、专服都要安装本扩展与 LoongNova。恢复/心情护栏只应在权威端生效（恢复已限制；心情护栏与食物拦截目前在客机也会执行，联机同步可能以主机为准导致表现不一致，需实测）。
- **嗜血**只按原版食物 ID 分类生食；模组新增食物不会自动识别。非生食的正面心情被清零而非逐来源判断；龙域武库心情来源只接入了 `NutritionPatches.Satisfied`（当前 LoongNova 里唯一正向心情恢复）与长老击杀。
- **龙之体质**对呕吐、延迟回调（`DoTimedOp`）等间接负面效果未做拦截；主要即时数值伤害已回滚。
- **原液半量效果**为原型折算，不是 LoongNova 官方定义的半量算法：例如医疗原液缺肢体爆发治疗、循环不进入恢复昏迷、再生按半时长与单分支近似。
- **吐息**：配方解锁/知识检查（如 LoongNova 的 `RecipeUnlocks.HasSmelter`）仍可能要求先获得熔炉；本补丁只保证配方品质需求可由角色满足。隐藏虚拟物品为本地 `woodcube`，不进入背包/掉落。
- **无芯片**仅单机强制 `unchipped`；多人不生效。
- **适应之龙躯**：防御只放大 `GetArmorReduction()` 路径；未走该函数的伤害不减免（由强恢复部分补偿）。已断肢不回补；失明/缺颚仅清标志。RES 判定为 `skills.RES > 22`。
- 专属立绘未接入；`Portrait` 为空时 CUCharacterLib 用模板立绘着色。

## 构建

### 0.1.0 启动修复

- `DragonClawAttackPatch` 的 Harmony 跨 prefix/postfix 状态参数必须命名为 `__state`（此前误写为 `__claw`，Harmony 在 `PatchAll` 时抛 `Parameter __claw does not contain a valid index`）。已改名修复。
- `Plugin.Awake` 已把 Harmony 安装与 `CharacterRegistry.Register` 拆到两个 try/catch：即使某个补丁安装失败，角色仍会注册，CUCharacterLib 的入口不会因此消失；补丁失败日志会写明 `Harmony patch installation failed`。

从仓库根目录：

```powershell
dotnet build src\外部mod\CUCharacterLib\CUCharacterLib.csproj -c Release -p:DeployOnBuild=false -p:UseSharedCompilation=false -p:NuGetAudit=false -nodeReuse:false
dotnet build src\DDEN.LoongNovaCharacter\DDEN.LoongNovaCharacter.csproj -c Release -p:DeployOnBuild=false -p:UseSharedCompilation=false -p:NuGetAudit=false -nodeReuse:false
```

产物：`src\DDEN.LoongNovaCharacter\bin\Release\DDEN.LoongNovaCharacter.dll`。安装时把该 DLL 放入客户端与专服的 `BepInEx/plugins/` 子目录（同时需要 CUCharacterLib、DDEN.LoongNova、CUCoreLib、Together）。本扩展没有编译期硬引用 LoongNova 程序集，状态类型/内部方法全部通过反射按名称访问（`Traits.cs`）。

## 代码结构

- `Content.cs`：角色定义、内嵌立绘加载、中英文案与全量台词（86 个 GetCharacter 键 + 8 条暂停语录 + 4 个头顶气泡替换 + DefaultDialogue 兜底）。
- `Plugin.cs`：注册角色、Harmony 安装、Update（单机无芯片/适应之龙躯/隐性龙躯恢复）；心情护栏与体力/代谢已交由 CUCharacterLib 的修正档与 `CharacterMood` 执行（库 `LateUpdate`）。
- `AppearanceTicks.cs`：直接读取 `CustomSprites/幼龙云` 的 PNG 资源并替换本地玩家肢体/尾巴/面部 Sprite，不依赖 SkinSyncMod。
- `HiddenTraits.cs`：龙躯隐性内出血恢复、LoongNova `RecipeKnowledge` 全解锁与 `RecipeAccess.IsLoongNovaRecipe`。
- `Traits.cs`：`Traits`（身份/权威/LoongNova 反射桥）、`DragonTuning`（配置值→修正档）、`FoodTraits`、`DragonBodyTicks`。
- `Patches.cs`：食物事务（`FoodTraits`：生肉/黄色肉块等危害回滚 + 肉食加心情）、心情允许来源（肉食/营养/长老/生物击杀调用库 `CharacterMood`）、精神抹除、龙爪、适应之龙躯、原液饮用、反胃/呕吐、撬锁爪甲、拒绝凡俗工具、龙胃、恒温/体重/爪甲维持。尸体惩罚已移交库 `CharacterCorpseGuard`（`CorpsePenaltyImmunity`），本文件不再有尸体补丁或 `charType` 写入。

## 0.1.1 优化适配记录

按当时优化适配方案实施（历史记录，当前状态见顶部 0.1.19 摘要与 [交接状态单](../../docs/character-mod-handoff.md)）：

- **P0-1 QualityToken 止损**：不再 `Utils.Create("woodcube")` + `DontDestroyOnLoad`。改为在当前 `WorldGeneration.world` 生命周期内 `Instantiate` 原版木块，立即 `Item.enabled = false`（阻止 `Item.Start` 加入 `Item.allItems`）、禁用渲染器/碰撞/刚体、`SetActive(false)`、`HideFlags.HideAndDontSave`、移出 `Item.allItems`；`QualityToken.Maintain()` 在世界切换或回主菜单（world == null）时销毁，插件 `OnDestroy` 兜底清理。冗余 ID `dden.loongnova.dragonization` 已移除。`GetMatchingItem` 通过 `RecipeAccess.CurrentCraftingBody()` 取当前制作身体；额外反射 patch `Together.CraftCommit.Commit` 设置主机代判远端身体的上下文（未实机验证）。
- **P0-2 热路径**：`Traits` 启动期/首次命中缓存 LoongNova 程序集、Type、FieldInfo、Body/Limb `GetStatus<T>` 泛型方法；`Vomiter.vomitTime` 改用 `AccessTools.FieldRefAccess<Vomiter,float>` 零装箱；`Body.Update` 三个补丁合并为 `BodyUpdateUnifiedPatch` 一对 Prefix/Postfix，非龙裔通过 `CharacterRuntime.Is`（CUCharacterLib O(1) 身份索引）早退；`RecipeKnowledge` 改为 `Traits.Register` 首次登记 + `RecipeUnlocks.Allows` / `Recipe.get_visible` 命中时 `HiddenTraits.EnsureRecipes` 一次性写入，不再每帧反射轮询；`RecipeAccess.IsLoongNovaRecipe` 使用 `Dictionary<Recipe,bool>` 缓存。
- **P0-3 联机/权威**：`MoodGuard`（Track/AllowGain/Enforce）仅权威端生效；长老心情改在 `ElderThornbackBehaviour.OnDestroy` 中校验 `WorldGeneration.world != null`、`BuildingEntity.health <= 0`，仅权威端对 45u 内所有活跃龙裔发放/放行 +40（含远端身体）；`FluidDrinker` 从单一静态队列改为 `Dictionary<Body, Queue<string>>` 按身体隔离，按饮用量折算（100mL = 标准半量基准，`dose = Clamp(amount/100, 0.05, 2)`），仅权威端应用并调用 `MedicalEffects.PushHealth`。**注射路径 `ApplyInject` 有意保持原版完整后效**（原设定只要求饮用；未来如需半量注射可另加）。
- **P1-4 食物**：`FoodTraits.IsFood` 在原版 ID 白名单基础上反射对接 LoongNova `SolidFoodNutrition.TryValue(Item, out float)`（IL 数据流识别），覆盖其它模组固体食物；生食 = 原版白名单 + 配置 `Rules/ExtraRawFoodIds` + “ID 含 raw” 规则 + 未处理食材品质（`produce`/`foliage`）规则。`FoodSnapshot` 改为静态复用缓冲（无每次进食数组分配），回滚字段新增 `bloodVolume`、`stamina`、`energy`。
- **P1-5 外观**：`assets/skin/Body/*.png` 与 `Head/*.png`（34 张幼龙云贴图）作为内嵌资源打进 DLL，默认即用；`AppearanceTicks` 变为资源解析器（`AppearanceTicks.Resolve`），由 CUCharacterLib `CharacterDefinition.BodySpriteResolver` 在本地与联机远端身体套用/重建时调用，删除每 0.5s 扫描；跳过 `Item` 子树；配置 `Appearance/SkinDirectory` 可指定外部皮肤目录覆盖；`OnDestroy` 统一释放动态创建的 Texture2D/Sprite。
- **P1-6 无芯片**：单机龙裔强制 `unchipped` 前记录原状态；切回非龙裔或插件销毁时恢复，避免残留污染。
- **P2-7 文案/配置**：台词全部重写为龙裔专属版本，覆盖全部 86 个单参数 `Locale.GetCharacter(string)` 键、8 个 `Locale.GetPauseQuote` 类型（normal/labescape/cargoembedded/combat/combatelder/dying/happy/depressed）及 `Talker.Talk` 的 4 个硬编码气泡；缺键使用 `DefaultDialogue` 兜底。新增 BepInEx 配置：`Appearance/SkinDirectory`、`Rules/AutoUnlockRecipes`、`Rules/UnchippedInSinglePlayer`、`Rules/ExtraRawFoodIds`。

**本轮未完成/保留项**：DDEN `DdenBridge` L1 配置页接入、纯规则类与单元测试尚未补齐；`AlwaysUnlocked` 与图鉴面板分辨率自适应在 CUCharacterLib 中仍为后续项；所有改动仅完成 Release 构建与资源核对，必须实机回归（尤其 Together 主机代判、CraftCommit 上下文、原液联机同步、远端龙裔外观）。

## 0.1.1 后续反馈修正

- **挖掘/看见尸体**：`CorpseScript.OnDestroy`（挖掘/打碎）与 `CorpseScript.OnWillRenderObject`（首次看见）加入龙裔快照回滚：不扣除 `happiness`，不增加 `sicknessAmount`/`eyeScareTime`（与原版沙丘一致；对话仍走龙裔专属 `breakcorpse`/`seecorpse` 等）。敌人/动物尸体原本就不扣心情。
- **生肉/生食反胃**：除 `FoodTraits.After` 回滚 `sicknessAmount` 与 `DragonStomachPatch` 清零 `vomitTime` 外，新增 `FoodTraits.EatingBodies` 与 `Vomiter.Vomit()`/`VomitBlood()` 前置拦截：龙裔在进食回调期间不触发直接呕吐（针对 `browncap`、`funguschunk` 等会直接调用 `Vomit()` 的生食）；普通非进食来源的呕吐不受影响。
- **体力消耗降至原版 20%**：`Body.HandleBody`（移动/行动持续消耗）、`Body.Jump()`（跳跃/蹬墙跳）与 `Body.Attack`（攻击体力消耗）用前后差值快照缩放；只在体力下降时按 `before + (after-before)*0.2` 结算，恢复量不变。其它离散来源（如特定食物/药物直接扣体力、小游戏扣体力、锻炼动作）未纳入此次 20% 规则。
- **体重基准 55kg**：每帧及 `Body.Update` 前后设置 `body.weightVisualOffset = 5f`；游戏显示公式为 `weightOffset*0.34 + 50 + weightVisualOffset`，故基准显示 50→55kg（体重偏移、代谢和负重仍按原版 `weightOffset` 机制，不改变物理重量）。其它单位（如磅）随游戏设置换算。
- **体力低 vs 疲劳**：游戏 `Talker.Update` 的 `exhausted`（<25 体力）与 `exerted`（<55 体力）由 **stamina** 触发，而 `tired`/`verytired` 和 `tired` Moodle 由 **energy（疲劳）** 触发；此前是吾把 `exhausted` 译成了「需要睡眠」，造成语义混淆。已将 `exhausted` 改为「气力见底了……让吾歇口气，缓一缓。」，疲劳台词（`tired`/`verytired`）仍保留休息相关表述；未改动游戏原版体力/疲劳两套数值机制。

## 吐息品质 / QoL+Together 合成适配修正（0.1.1 内）

**问题根因**（日志与源码核对）：旧实现用隐藏哑元 `woodcube` + `RecipeItem.GetMatchingItem` 后置返回虚拟物品；即使 `GetMatchingItem` 被调用（日志曾出现 token 创建），也存在两个硬伤：
1. QoL 的 `ReachableItems.MatchIngredients`（以及 EMI/QoL 合成 UI）会重新按真实可达物品池匹配，并校验真实 `Item` 的品质与数量；隐藏哑元不在池中、没有品质字段，所以 UI/自动合成仍判定缺失。
2. Together 联机/主机 `CraftCommit.TryClaim → BuildClaims` 要求每个匹配项都有 `ItemSync` 同步信息；虚拟哑元没有 `netId`，`BuildClaims` 返回 null，无法形成 claim，主机/联机直接判 `Missing`。

**改法**：放弃虚拟哑元，注册一个**真实的 CCL 自定义工具物品** `dden.loongnova.character-breath`（显示名「龙裔特质 / Dragonkin Trait」），并装备在龙裔专属槽位：
- `ItemRegistry.Register` 定义为零重量（`weight=0, scaleWeightWithCondition=false`）、**工具**（`category="tool"`、`tags="tool"`、`Tool = new ToolProperties{...}`、`usable=true`、`usableWithLMB=true`、`autoAttack=true`；近战/结构伤害 12、冷却 0.4、耗体力 0.3）、不可交易、不自然生成（`DropPool.None`、`WorldSpawnPerChunk=0`）、`destroyAtZeroCondition=false`；品质列表为 `loongnova.dragonization 100000`、`loongnova.smelting 500`、`heatsource 500`。
- **自定义装备槽**：`wearable=true`、`desiredWearLimb="UpTorso"`、`wearSlotId="dragonkin_breath"`（不与原版任何装备槽冲突）、`wearableVisualOffset=-1000`（佩戴后本体贴图藏在身后不遮挡外观）；不再占用普通背包栏位。
- **物品贴图**：使用 LoongNova 的「龙」物品贴图——优先 `AssetLoader.GetCachedSprite("dden.loongnova.dragon")`（即 `src/DDEN.LoongNova/images/dragon_cloud.png`），缺失时回落内置的同一张 `assets/dragon_cloud.png`；图标与 `WornSprite` 均使用它。
- 龙裔登记/身体重建/每帧 `BreathTool.Maintain()`：调用 `Body.WearWearable(item)` 把物品挂到 `UpTorso` 的自定义槽位；若旧存档里该物品还在背包，会自动从背包移到装备槽；找不到物品时用 `CustomInstantiate.InstantiateReturn` 创建后佩戴；每帧把 `condition` 恢复为 `1`，制作扣除的微小耐久下一帧回满，三类品质无限。真实物品会正常进入 QoL `ReachableItems` 池（`GetAllItemsThorough` 包含 `GetAllWearables`）与 Together `ItemSync` 同步池，`CraftCommit.BuildClaims` 能拿到真实 `ItemSync` 并完成 claim/结算。
- **仅自身可用 + 丢弃回收重发（临时容器式，不 hook 丢弃）**：移除了 `Body.DropItem` / `DropWearable` 的拦截，龙裔可以正常把物品丢出。物品按 `Item -> 所属龙裔 Body` 绑定；`BreathTool.Maintain()` 每帧检查：仍在所属龙裔身上（装备或背包）则保留并回满 `condition`；一旦离身落到地面/他人处，立即销毁地面那份，再由 `EnsureEquipped` 给龙裔补发并装备一件新的。`Body.DoPickupCheck`、`AutoPickUpItem`、`PickUpItem`、`WearWearable`、`UseItem` 均前置限制为所属龙裔本人（`BreathOwnerRules`），其他角色不能拾取、佩戴或使用；掉落物另由每 0.25 秒一次的 `Item.allItems` 清扫兜底。身份清除 `OnClear = BreathTool.RemoveFrom` 销毁所属物品并释放槽位。
- 旧 `QualityToken` 虚拟木块补丁（`GetMatchingItem`/`UseItem` 后置与 `CraftCommit.Commit` 上下文）已移除，不再依赖那些被 QoL/Together 绕开的路径。
- 说明：联机时由主机/本地权威端创建并同步；客机独立创建是否被 Together 识别为 synced 物品尚未实机验证。旧存档首次载入本版本时会自动把旧背包里的吐息物品移到装备槽（没有则新建）。若躯干肢体缺失导致无法佩戴，会回落到背包并持续重试。

## 0.1.1 内后续：龙裔特质（五品质）/ 反胃对齐沙丘 / 体温描述

- **龙裔特质五品质**：物品显示名改为「龙裔特质 / Dragonkin Trait」（内部 id 仍为 `dden.loongnova.character-breath`，避免旧存档/同步断链）；除 `loongnova.dragonization 100000`、`loongnova.smelting 500`、`heatsource 500` 外，新增 `hammering 100000`（可捶打）与 `cutting 100000`（可切割）；仍为真实自定义工具物品、零重量、自定义槽位 `dragonkin_breath`、图标 LoongNova `dragon_cloud.png`。
- **反胃对齐原版沙丘**：`Body.HandleBody` 后置对龙裔执行 `sicknessAmount = 0f`（与沙丘 `charType == 2` 在 `HandleBody` 顶部清零等效）；配合既有 `vomitTime = 0` 与进食回调内 `Vomit()` 拦截，饮用/食物不再积累反胃。**没有复制沙丘在 `Body.Eat` 中 `charType==2 && foodType==2 → Vomit + return` 的禁食限制**：本角色模板仍是 `charType=0`，`Body.Eat` 不走沙丘分支，`FoodTraits` 仅给生食加心情、对其它食物做回滚，不做任何可食性拦截，所以果实、叶片、餐食照常可食（生食仍 +心情）。
- **种族描述体温**：图鉴 Quirks 改为 `[恒温物种] 不受任何温度影响。`；英文 `[Homeotherm] Unaffected by any temperature.`。不动机制：仍通过 `body.temperature = 37f` 恒温来免疫温度类增益/减益，实际固定温度仍为 37°C，仅描述不写数值。

## 0.1.1 内后续：龙裔特质检查改为玩家面板事件驱动

- **日志根因**：`BreathTool.Maintain()` 原先在 `Plugin.Update` 每帧执行；角色刚生成、Together 尚未建立 `SyncBody` 时调用 `Body.WearWearable`，触发 `KrokV5Optimization.ChangeSync.Note / Together.ItemSync.ItemGetContainerInfo: NetBody has no SyncBody!` 与 `KrokV5Optimization.BagPlace.Publish` 异常刷屏（栈均指向 `BreathTool.EnsureEquipped → Maintain → Plugin.Update`）。
- **改法**：彻底移除逐帧 `Maintain()` 与 `Item.allItems` 每帧扫描。新增 `PlayerPanelOpenPatch`（后置于 `PlayerCamera.ToggleWoundView`）：仅在玩家面板由关闭→打开时调用 `BreathTool.OnPlayerPanelOpened()`；其中先检查 `Traits.Authority()`（单机/主机/专服权威端才执行），随后只在这里做一次 `CleanupDropped()`（保留仍在所属龙裔装备/背包里的特质，销毁已丢到地面/他人处的旧件），再对本地龙裔 `EnsureEquipped()` 发放并佩戴新件，最后 `UpdateWearables()` 刷新装备栏。
- **结果**：生成、读档、每帧更新、战斗、合成都不再触发特质物品检查或发放；丢到地面的旧件会在下一次打开玩家面板时被权威端清理，并给龙裔补发一件新的。
- **丢弃即时回收（0.1.1 内追加）**：新增 `BreathDropItemPostfix`（`Body.DropItem(Item)` 后置，`DropItem(int)` 会内部转到它）与 `BreathDropWearablePostfix`（`Body.DropWearable(Item)` 后置），只观察不拦截：原版丢弃动作完整执行后，若丢出的是龙裔特质且为权威端本地龙裔，`BreathTool.OnItemDropped` 立刻 `Destroy` 地面那份并调用 `EnsureEquipped` 补发/佩戴新的，同时刷新 `UpdateWearables`。打开面板的检查仍保留，用于处理旧地面件与兜底。客机本地的丢弃不会本地补发（仍由权威端/面板检查处理）。
- **联机发放修复（0.1.1 内追加）**：此前 `OnPlayerPanelOpened` 在客机因 `Traits.Authority()==false` 直接返回，主机又只查自己的 `PlayerCamera.main.body`，两人 MP 时客户端龙裔永远拿不到特质（日志中只有 `network state: server=False client=True`，无任何 `breath-equipped` 记录）。现新增 CCL 网络频道 `dden.loongnova.breath.v1`：
  - 主机/专服在 `BreathTool.RegisterNetwork()` 注册 sender-aware `MultiplayerBridge.RegisterServerHandler(Channel, OnServerEnsureRequest)`；通过 CCL `MultiplayerApi.TryGetBodyFromClientId`（反射内部方法）把发送者 clientId 映射到对应的远端龙裔 `Body`，执行 `CleanupDropped()` + `EnsureEquipped(body)`（主机权威端用 `CustomInstantiate` 生成真实物品并 `WearWearable`，由 Together 同步到客机），返回 `{ok:true}`。
  - 客机打开玩家面板或丢出自己的特质时，`MultiplayerApi.RequestServer(Channel, {"action":"ensure","reason":"panel|drop"}, callback)` 请求权威端检查/补发；回包回调刷新 `PlayerCamera.UpdateWearables()`。
  - 主机本地玩家仍走 `OnPlayerPanelOpened` 的本地权威检查；主机对远端龙裔的丢弃也由 `OnItemDropped` 直接回收重发。**主机与客机都必须安装新版 DLL**（权威端必须有该 handler 与注册的物品）。
- **开箱（撬锁）爪甲与疼痛反馈**：原版 `LockpingMinigame.Update` 在撬锁卡住超过 0.5 秒时 `handSlot.limb.pain += 20f` 且非义肢 `clawHealth -= 15f`。新增 `LockpickClawWearPatch`（`LockpingMinigame.Update(List<RaycastResult>)` 前后置，仅对龙裔快照 `clawHealth`）：把撬锁造成的爪甲耐久下降恢复为原值（等同无磨损），**不改动 `pain += 20f`、皮肤/肌肉/出血等疼痛与失败反馈**；`Body.Attack` 已有的爪甲无损逻辑保持，开箱流程仍会因疼痛而有代价。

## 0.1.2：迁移到 CUCharacterLib 0.2.0 角色能力 API

- **物品注册仍直接对接 CCL**：`BreathTool.Register()` 保留 `ItemRegistry.Register` 的龙裔特质 `CustomItemInfo`（五项品质、工具属性、图标），随后调用 `CharacterBoundItems.Register(Content.CharacterId, Id, SlotId, "UpTorso", -1000, 1f)` 申报为角色绑定物品。
- **生命周期全部交由基准库**：`BreathTool` 中旧的物品追踪、归属守卫补丁、面板补丁、丢弃后置、`dden.loongnova.breath.v1` 网络频道、对 CCL 内部 mapper 的反射已全部删除；这些现在由 CUCharacterLib 的 `CharacterAuthority`（`cucharacterlib.authority.v1`，内置 `@bound.ensure`）+ `CharacterBoundItems` 统一管理，任何自定义角色都可复用。
- `Plugin.Awake` 不再调用 `BreathTool.RegisterNetwork()`；`Content.Create()` 不再设置 `OnClear = BreathTool.RemoveFrom`（库在清除角色身份/换角色时会自动清理绑定物品）。扩展不再保留任何 CCL 内部反射（只留 `MultiplayerBridge.IsAvailable/IsRunning` 公开判断用于单机无芯片条件与 LoongNova 名称反射）。
- 通过 `CharacterCapabilities.RegisterAbility` 登记龙裔能力目录（嗜血、龙之体质、龙之心智、原液化、龙爪、无芯片、适应之龙躯、恒温、沙丘式反胃免疫、体力/体重、尸体心情免疫）；库的 `CharacterCapabilities.GetAll()` 可总览全部自定义角色的声明能力/权威操作/状态键/绑定物品。
- 以上内容已取代本节之前关于 `dden.loongnova.breath.v1` / `BreathTool.OnPlayerPanelOpened` 等旧实现位置的描述；历史记录保留作追溯。

## 0.1.3：龙裔不屑于使用凡俗工具/枪械

- **只拦手持主动使用路径**：新增 `DragonkinRefusesMundaneToolsPatch`（前置 `Body.UseItemInHand`）。当龙裔当前 `handSlot` 持有的物品是**非龙域武库的工具/枪械**时，跳过其 `useAction`，改为调用原版 `Body.DoUnarmedAttack` 用龙爪攻击/挖掘。
- **判定**：`item.id` 以 `dden.loongnova.` 开头，或 CCL `ItemRegistry.TryGetOwnerModGuid` 为 `com.dden.loongnova` / `com.dden.loongnovacharacter` → 豁免；原版天然 `claws` 物品豁免；其余满足 `tags` 含 `gun`/`tool`、`category == "tool"` 或 `Stats.autoAttack == true` 的即视为禁用手持工具/枪械（十字镐/各种镐、砍刀、铲、锯、钻、步枪/手枪/霰弹枪/自制枪等）。触发时日志记录一次 `refusing mundane held tool/gun`。
- **完全不改的路径**：`Body.UseItem`（背包拖拽使用/药品）、`useLimbAction`（医疗面板/肢体处理）、`Body.Attack` 本身（爪子与龙域武库工具仍正常）、拾取/切换/穿戴/丢弃/存档。拿着禁用人造工具时仍能自由持有，只是 LMB 攻击/挖掘/开枪会变成龙爪攻击。

## 0.1.4：取消攻击并说台词 / 龙之傲慢 / 台词引号

- **取消而非回落龙爪**：`DragonkinRefusesMundaneToolsPatch` 不再调用 `DoUnarmedAttack`；手持非龙域武库工具/枪械按下攻击/挖掘/开枪时，整个 `UseItemInHand` 被取消（不挥爪、不开枪、不进入攻击冷却），并通过 `Body.talker.Talk` 说 `吾不屑于使用人类的小玩意`（英文 `I disdain these little human trinkets`，游戏内台词不加双引号、无句尾句号）。同一身体 2 秒内只重复显示一次，避免按住攻击键时逐帧重置气泡；日志记录 `attack cancelled and quote spoken`。
- **龙之傲慢**：图鉴 Quirks 新增 `[龙之傲慢] 不屑于使用人类工具，即使祂的力量被世界压制。`（英文 `[Draconic Pride] Disdains human tools, even when His power is suppressed by the world.`），并在 `CharacterCapabilities` 登记 `draconic-pride`；`mundane-tool-refusal` 能力描述同步为取消攻击并说台词。
- **标点规则**：游戏内台词（`BuildDialogue` 86 键、`DefaultDialogue`、`PauseQuotes`、`TalkReplacements` 以及拒绝攻击时的气泡）不加双引号，且通过 `SpeechZh/SpeechEn` 去掉末尾的 `。` / 单个 `.`（问号、感叹号、省略号保留）；图鉴描述里幼龙云直接说的话加双引号，例如 `[龙裔特质] “吾为龙族，为何需要使用效率低下的工具？”`；第三人称描述（Description、`[龙之傲慢]` 等）不加双引号，句号照常。
