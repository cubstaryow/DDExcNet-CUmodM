# DS Tool Extension 变更记录

## v1.9.11 · 2026-12-22

**实机问题**：联机时拆除黎明重构钻机里的龙源心量卡，客机物品栏闪出心量卡后它又弹回钻机；单机正常。

**日志与根因**
- 专服日志反复出现：
  `SUS: caused error in Server receiver SERVER_ItemBatteryManipulation (159)` → `System.ArgumentException: The Object you want to instantiate is null.`，堆栈在 `Together.PlayerCamera_TryPerformInventoryAction_MultiplayerPatch.Server_ItemBatteryManipulation`。
- Together 5.5.9 的拆电池流程：客机发送 `SERVER_ItemBatteryManipulation` 并在本地调用 `item.battery.UnloadBattery(false)`（走 DS 的 `DawnDrillUnloadBatteryPatch`，能生成心量卡、物品栏先闪一下）；服务端处理器却用 `Object.Instantiate(Resources.Load(item2.battery.batteryType), ...)` 生成被卸下的电池。龙源心量卡是 CCL 自定义物品，没有 `Resources` 预制体 → `Resources.Load` 返回 null → 抛异常中断，服务端从未执行 `UnloadBattery(true)`，钻机仍保留心量卡；状态同步回来后客机刚卸下的心量卡被回滚、弹回钻机。
- 这是 Together 服务端处理器只支持原版 Resources 电池的限制；DS 的本地卸载补丁本身正常。

**修复（仅 DS 侧，未改 Together / 龙域武库）**
- 新增 `DawnDrillBatteryServerFix.cs`：在 Together 已加载时，用反射找到 `Together.PlayerCamera_TryPerformInventoryAction_MultiplayerPatch.Server_ItemBatteryManipulation(knetid, NetDataReader)` 并加 `Priority.First` 前缀。
- 前缀在 reader 的克隆上预读 `isLoad / targetSyncId / toolSyncId`（原 reader 不被消费，放行时原处理器照常读取）。只有 `isLoad == false`、目标物品为黎明重构钻机、`battery.batteryType == dden.loongnova.dragon-breath-cell` 且 `hasBattery` 时才接管；其它情况返回 true 原样放行（装载心量卡走服务端已有的 `DawnDrillLoadBatteryPatch`，不受影响）。
- 接管时复刻原处理器的校验与顺序：`ScavPlayer.TryGetPlayerAndNetBodyFromClientId`、`ItemSync.CheckIfBodyReachThisItem`（20 距离）、工具标签检查；用 CCL `CustomInstantiate` 生成心量卡（继承钻机耐久与收藏标记），`pb.body.AutoPickUpItem(cell)`，再 `battery.UnloadBattery(true)` 清空钻机状态；失败时保留钻机电池状态并写日志。
- `ItemSync` 是 Together 的 internal 类型，用反射调用 `TryGetItemSyncInfo(knetid, out SyncInfo)` 与 `CheckIfBodyReachThisItem(SyncInfo, Body, float, bool)`。
- `Plugin.Update` 在 `BeltShotgunNetwork.Available`（装了 CasualtiesMP）时每 5 秒尝试安装一次；成功日志 `patched: Together server battery manipulation (custom dragon cell unload).`。
- 版本 1.9.11（程序集 / 文件 1.9.11.0）；GUID、物品 id、配方、配置键、频道均未改。
- 验证：仓库与工作区清 `bin`/`obj` Release 重编 0 警告 0 错误；**尚未实机**。重启客机与专服后，卸下心量卡应不再出现 `SERVER_ItemBatteryManipulation` 异常，心量卡留在物品栏且钻机电池槽为空；联机两端一致。

## v1.9.10 · 2026-12-22

**实机问题**：客机同一次启动加载了 `DDEN LoongNova 1.2.8`（日志先于 DS），但 `DS Tool Extension 1.9.9` 启动时输出：
```
[Warning:DS Tool Extension] 龙域武库版配方依赖的物品不完整，黎明重构钻机配方回退普通版。
```
于是黎明重构钻机只注册了普通版配方。

**根因（对照 CUCoreLib 1.2.1 与龙域武库源码）**
- 龙域武库 1.2.8 的 `Registration.RegisterMaterials()` 确实调用了 `ItemRegistry.Register` 注册四个组件（`dden.loongnova.heavy-engineering-component`、`dden.loongnova.quantum-data-register`、`dden.loongnova.electromagnetic-drive-component`、`dden.loongnova.energy-component`），且 `LoongNovaPlugin.Awake` 无异常先完成。
- CUCoreLib 的 `ItemRegistry.Register(id, CustomItemInfo)` 先写入 CCL 自己的 `RegisteredItems[id]`，仅当游戏的 `Item.GlobalItems` 已存在时才 `InjectSingleItem` 写入其中；`Item.GlobalItems` 在 BepInEx 逐个加载插件的 `Awake` 阶段仍可能为 null／尚未注入。之后 CCL 的内容重载会再注入，但 DS 的判定只发生一次。
- DS 1.9.9 的 `AllItemsRegistered` 直接查 `Item.GlobalItems.TryGetValue(...)`；在注入之前查不到已由龙域武库注册的四个 id，便错误地判为“物品不完整”回退普通版。是否命中取决于加载时序，所以以前某些启动正常、这一把回退。

**修复**
- `Plugin.AllItemsRegistered` 改用 CUCoreLib 公开查询 `ItemRegistry.TryGetItemInfo(id, out ItemInfo info)`：先查 `Item.GlobalItems`，没有则查 `RegisteredItems`（`Item.GlobalItems` 可用时还会补注入）。这样同一轮先注册进 CCL 的龙域武库组件在注入前也能被识别。
- 依赖缺失时额外输出具体缺少的 id：`[DS Tool Extension] 龙域武库依赖物品未在 CCL 注册：<id>`；原来的通用回退警告保留。
- 未改动另一位协作者的 `DDEN.LoongNova` 源码；只修 DS 侧的依赖判定。配方内容、物品 id、GUID、配置键、网络频道均未改。
- 版本 1.9.10（程序集 / 文件 1.9.10.0）。
- 验证：仓库与工作区 Release 重建 0 警告 0 错误；**尚未实机**。重启后应看到 `已注册 …` 不再出现“物品不完整”警告，黎明重构钻机显示龙域武库版配方（LN 重型工程组件 / 量子数据寄存器 / 电磁动力构件 ×2 / 能源组件 + 龙化 200 / 黎明化 1）；若仍缺，会直接列出缺少的 id。

## v1.9.9 · 2026-12-18

一轮收尾：修掉审计清单中剩余的真 bug 与健壮性问题，并补齐文档。物品 id、cfg 键、网络频道名与玩法数值不变（自动装填的行为修正见 v1.9.8）。

**修复：语言切换刷新实际未挂载（1.9.7 所记修复无效）**

- `HarmonyX` 的 `PatchAll(Assembly)` 只处理带**类级** `[HarmonyPatch]` 的类型。1.9.7 把 `Locale_LoadLanguage_Postfix` 写在无类级注解的 `Plugin` 里，日志的 `patched:` 列表一直没有 `Locale.LoadLanguage`，所以切中英文不会刷新物品名与描述。
- 现改为独立的 `[HarmonyPatch(typeof(Locale), "LoadLanguage")] LocaleLoadLanguagePatch` 类（`Priority(100)` 后执行），调用 `Plugin.OnLocaleLoaded()`；旧 `Plugin` 内的方法改名并去掉注解。

**修复：关闭总开关/组件禁用后腿包仍减重 95%**

- `RegisterLegPack` 的 `ContainerProperties.EncumbranceReduction` 由 `0.05f` 改为 `BatteryEncumbranceMode.Unpowered(LegPackItemId)`（=1）。此前 `BatteryEncumbranceMode` 捕获的“原始倍率”是 0.05，关闭总开关或组件被禁用时还原成 0.05 而不是 1。启用时仍由组件按电量切 0.05/1，行为不变。

**修复：客机拖拽装填请求失败时回退成“耐久合并”**

- `BeltShotgun.cs` 客机分支原为 `return !BeltShotgunNetwork.RequestLoad(...)`：请求没发出去（归属/syncId/发送异常）时放行，而 `CanCombine` 补丁已放行 → 原版通用 `CombineItems` 把枪与子弹带互扣耐久。
- 现在客机分支无论请求成败都 `return false` 吞掉本次拖拽，失败只在 `DebugLog` 下记一行。

**修复：枪械拖拽装填（`BeltShotgunRules.LoadFromBelt`）的几个小毛病**

- `IsShotgun` 补上 `feedType == FeedType.Direct` 限制（只有直喂枪 `LoadMag` 才会逐发消耗散弹）。
- 可装判断与 `GunScript.LoadMag` 对齐：`roundsInMag >= magCapacity` 时，若已上膛（`racked`）且膛内为空（`RoundInChamber.None`）仍允许再装一发进膛（原先会少装这一发）。
- 以装填前后 `roundsInMag` / `roundInChamber` 是否变化确认真的装入，替代原来在 `UnloadItem` 之后恒为假的 `IsChildOf(belt.transform)` 判断；没装入的放回带子，不再掉地并误计 `loaded`。
- 移除外层重复的 `Sound.Play("gunloadshell")`：`GunScript.LoadMag` 每次成功已播一次，原先每拖一次还多播一声。

**健壮性**

- `DdenDocs()`：不再在 DDEN.Shared 晚加载时静默放弃；`DdenSummary` 读取时（此时 DDEN.Shared 必已加载）幂等补登记，成功后置 `_docsRegistered`。
- `DdenSummary`：总开关关闭时显示 `已禁用` / `Disabled`（1.8.1 曾声称补过但代码缺失），并补齐 `DdenText.En` 条目。
- `RegisterDawnDrillRecipe`：选用 LoongNova 版配方前校验 4 个 LN 物品 id（5 处引用）在 `Item.GlobalItems` 中；缺任何一个则告警并回退普通版。
- `LootPoolPatches.TargetMethod`：`ExplicitPools` 反射失败不再永久置「已解析」，每 5 秒最多重试一次（成功后锁定），告警只一次。
- `DsLootRules.IsTrader` / `IsContainer`：魔法数字改为 `DropPool` 枚举比较（语义不变）。
- `DrillLoopSound.LoadDawnClip`：失败按 `ClipRetryInterval`（5 秒）节流重试；缺失告警只报一次。
- `IcePlush.LoadClips`：去掉永久 `_loaded` 位；两个音效任一缺失或被卸载时按 `RetryInterval`（10 秒）节流重试。
- `AmmoBeltAutoReload.TryTransferAll`：静态调度跳过被禁用的组件（不移出 `All`，之后可恢复）。
- `MoveToBelt` 回滚：失败时一并恢复物品 `SpriteRenderer` 的 `enabled` 与 `sortingOrder`。
- `UnloadRoundInto`：删除对 int `box.rounds` 恒为假的 `float.IsNaN` 判断。
- `RegisterPromoMilk.useAction`：补 `Plugin.IsOn` 与 `item == null` 守卫（关闭总开关后不可再饮用）。
- `NetState.Reset`：无人调用的死代码，移除。

**性能 / 清理**

- 三个攻击 `useAction` 的 `swingSounds` 改用静态数组（`EmptySwingSounds` / `LasserSwingSounds`），不再每击 `new string[1]`。
- 等离子束发射器的 `LaserAnim` 缓存为静态 `GameObject`（`LoadLaserAnim`，空/被卸载时重取），不再每击 `Resources.Load`。
- 删除 7 处 `BatteryProperties.MaxCharge = 300f`：CUCoreLib 1.2.1 中该字段是遗留忽略字段，容量由 `Preset` 决定。

**文档**

- `README.md` 重写：补齐全部 12 件物品、黎明化品质、配方、掉落入口、安装目录（`figure/` + `audio/` + 两个 JSON）、电池与多人说明；修正等离子的过时数值（damage 40 / cooldown 0.1）。
- `AGENTS.md`：版本 1.9.9；不变量 5 改为与代码一致的「配置页按普通项显示（`experimental=false`）」。
- `CHANGE.md`：新增本条；清理 v1.8.0～v1.7.3 的重复段与 v1.2.3 标题里的乱码；并在下面「历史条目勘误」列出旧条目与代码不符之处。
- `EN.json`：`other.cqdawnification` 增补英文品质名 `Dawnification`（未在英文界面实测）。
- 此前记录勘误（历史条目保持原样，不篡改）：v1.9.7「促销牛奶盒语言切换已修」实际未生效（见本条首项）；v1.8.1「DdenSummary 已补已禁用/Disabled」当时未落地（本条补上）；v1.9.2 的 `custom` 基线 104 现为 105；v1.4.1 头盔配方 INT 15 现为 18；v1.9.0 的黎明钻机 `SpriteScale 0.5 / VisualOffset (0,0.12)` 现为 `0.7 / (0.56,0.64)`。

验证边界：Release 编译通过（0 警告 0 错误），部署后的 DLL 已反编译核对 `LocaleLoadLanguagePatch` 类与 `patched:` 列表；本轮**未做游戏内实测**：需要验证中英切换后物品名/描述即时刷新、关闭总开关后腿包负重恢复、客机拖拽装填、子弹带自动装填照常、英文界面「黎明化」显示。

## v1.9.8 · 2026-12-18

**修复：自动装填子弹进弹夹失效（1.9.3 回归）**

- `AmmoBelt.cs` `TryReload` 收集散弹时曾要求 `ammo.rounds > 0`。游戏原版只有弹夹与霰弹盒使用 `AmmoScript.rounds`（只在 `itemType == Magazine` 时赋值/计数）；散弹（`9mmround` / `556round` / `12gauge`，`itemType == Round`）的 `rounds` 恒为 0，原版 `AmmoScript.LoadRound` / `GunScript.LoadMag` 也从不读它。该条件让 `Rounds` 列表永远为空，`TryReload` 在 `mags.Count == 0 || rounds.Count == 0` 处静默返回。
- 自动收纳（`TryTransferAll` / `MoveToBelt`）不经过此条件，所以同期仍正常。
- 恢复 1.9.3 之前的判定 `ammo.itemType == AmmoScript.AmmoItemType.Round`。`UnloadRoundInto` 对 `boxof12gauge` 的 `box.rounds <= 0` 检查正确，保留。

**修复：同一颗散弹被多个弹夹重复装填**

- `mag.LoadRound(round)` 成功后 `Destroy` 延迟到帧末，同一帧内后面的未满弹夹会再次取到同一颗散弹、各加一发。
- 现在以 `mag.rounds` 是否实际增长确认已消耗，再从本轮 `rounds` 列表移除该项（`rounds.RemoveAt(r); r--;`），`loaded` 只统计真正装入的弹数。

验证边界：Release 编译通过（0 警告 0 错误）。游戏内待实测：穿着有电的子弹带，带内未满弹夹 + 同口径散弹，4 秒内自动装填生效，一颗散弹只补一发；两个未满弹夹 + 一颗散弹只涨其中一个；自动收纳照常。

## v1.9.7 · 2026-12-15

代码审计与修复（不改变玩法数值）。

**修复的缺陷**

1. **促销牛奶盒语言切换不生效**：`Locale_LoadLanguage_Postfix` 只更新了 11 个物品的文本，漏掉 `PromoMilkItemId`。补上后中英文切换对促销牛奶盒生效。
2. **`Chainloader.PluginInfos` 未判 null**：`RegisterDawnDrillRecipe` 里直接 `Chainloader.PluginInfos.ContainsKey(...)`，与 `Awake` 里的写法不一致。补上 null 检查，避免 BepInEx 未就绪时抛异常。
3. **`BlastHelmetLight` 耗电缺 NaN 守卫**：`Time.deltaTime / DrainSeconds` 若出现异常值会把 `condition` 推成 NaN。加 `IsNaN/IsInfinity` 与 `> 0` 判断。
4. **`DrillLoopSound.LoadDrillClip` 失败无节流**：音效缺失时每次 `Update` 都重新 `Resources.Load`。新增 `_drillClipMissing` + `ClipRetryInterval` 节流。
5. **`AmmoBeltAutoReload.ComputeWorn` 重复查找 Body**：每次 `IsWorn()` 都走 `GetComponentInParent<Body>()`。缓存 `_ownerCache`，并在 `Awake`/`OnDestroy`/`OnTransformParentChanged` 清空。
6. **`UnloadRoundInto` 未校验 `box.rounds` NaN**：补 `float.IsNaN` 判断。
7. **`BeltShotgunRules.LoadFromBelt` 重复处理**：`LoadMag` 在枪满/弹药不匹配时可能不消耗子弹，导致同一发在下一轮被重复处理。加 `IsChildOf` 检查。
8. **`LootPoolPatches.TargetMethod` 重复反射**：每次被 Harmony 调用都重新解析 `ExplicitPools`。加 `_sourcePoolsResolved` 缓存；解析失败时输出一次警告（此前静默降级）。
9. **`DawnDrillBatteryCompat.SpawnCustomItem` 未校验 condition**：`NaN`/`Infinity` 会让生成的电池耐久异常。加 `Clamp01` 与有限性检查。

**核查确认（未改动）**

- `DsLootRules` 的 `EntryChance`（÷0.4）与 `TryPick`（×0.4）在数学上互相抵消，实际概率 = 权重和 × 稀释率，无双重惩罚。
- 四处 `DrainCharge` 调用都在 `HasBatteryCharge(item)` 之后，`item.battery` 已保证非空。
- `DrillLoopSound.Evaluate` 的 `local == null` 已在入口判断。
- `NetState` 反射解析失败会按 5 秒间隔重试，不会永久锁死。
- `AmmoBelt` 的 `Containers`/`Items`/`Seen` 每次使用前都已 `Clear`。

验证边界：Release 编译 0 警告 0 错误。未做游戏内回归测试。

## v1.9.6 · 2026-12-15

**新增物品：促销牛奶盒 / Promo Milk（`promomilk`）**

1500 ml 牛奶容器，容量与性价比高于原版牛奶盒。

| 字段 | 值 |
| --- | --- |
| category | `water` |
| slotRotation | -45 |
| usable / usableOnLimb | true / false |
| capacity | **1500 ml** |
| defaultContents | `milk` × 1500 |
| autoFill | true |
| combineable | true |
| destroyAtZeroCondition | false |
| weight | 1.6（`scaleWeightWithCondition = true`，喝空降到 0.1） |
| value | 4 |
| rec | 5 |
| 贴图 | `figure/Promo Milk.png`（8×15，PPU 8） |
| 配方 | 无 |

与原版牛奶盒对比：

| 项 | 原版 `milk` | `promomilk` |
| --- | --- | --- |
| 容量 | 1000 ml | 1500 ml |
| 重量 | 1.5 | 1.6 |
| 价值 | 3 | 4 |
| 每 ml 价值 | 0.0030 | 0.0027（更实惠） |

满装 1500 ml 的饮用效果（按 `LiquidType.onDrink`）：补水 135、卡路里 45、蛋白质 6、体温 -3.75、快乐 +7.5。

**掉落**

与 `milk` 完全一致：不设 `DropPool` 与 `WorldSpawnPerChunk`，`UsesVanillaCategoryFallback` 返回 true，由 `ItemLootPoolPatch` 以 `SpawnFrequency = 1` 向 `water` 类别池追加 1 条（13 → 14 条），单件抽中率与出现频率等同原版。DS 自身的稀释机制只覆盖 `tool` / `container` / `utility` / `custom`，不介入 `water`。

**实现要点**

`CustomItemInfo` 继承自 `LiquidItemInfo`，因此直接支持 `capacity` / `autoFill` / `defaultContents`；CCL 会为液体容器自动补挂 `WaterContainerItem`，无需手动添加。

验证边界：Release 编译 0 警告 0 错误；游戏内生成、饮用、喝空、合并与中英文显示均已确认。未验证：联机多端液体同步、与其他液体容器的合并边界。

## v1.9.5 · 2026-12-15

**修复：改装防爆头盔插电池后不耗电**

原版 `LightItem` 只负责开关，不做电量结算：

```csharp
private void Update() => light.enabled = shouldEnable && !inContainer;
```

而原版全部灯类物品（`headlamp` 60 分钟、`flashlight` 66 分钟、`emergencylight` 10 分钟）都靠 `decayMinutes` 时间衰减，**游戏里没有「电池供电的灯」可参考**。头盔加了电池组件却从未扣电，所以插上电池后电量不降。

现在在 `BlastHelmetLight.Update()` 里按点亮状态扣电：

```csharp
if (_lit && _item.battery != null && _item.battery.hasCharge)
    _item.battery.DrainCharge(Time.deltaTime / DrainSeconds);   // DrainSeconds = 3600f
```

仅「戴着且在头上」时扣电；放背包或未戴不耗电。`DrainCharge` 内部用当前电池的 `maxCharge` 换算，因此三种电池续航天然不同：

| 电池 | 容量 | 续航 |
| --- | --- | --- |
| 小型 | 50 | 30 分钟 |
| 中型 | 100 | 60 分钟 |
| 大型 | 300 | 180 分钟 |

头盔 `Preset = Large` 使 `maxAllowedCharge = 300`，三种电池均可装入。中型 60 分钟与原版头灯一致。

**更换图标**

`figure/Modified blast helmet.png` 替换为新版贴图（18×14）。

**核查记录：闭合石果 → 石果的配方为原版自带**

尝试新增「闭合石果 + 可捶打 → 石果」配方（INT 7 / Food），实测游戏内显示为 **INT 1 / Materials**，与本模组设定不符。查明原因：

原版 `Recipes` 已有等价配方（`INT = 1`、`Recipes.RecipeCategory.Materials`、材料 `stonefruitclosed` + `new CraftingQuality("hammering")`、`destroyItem = false`）。

CUCoreLib 的 `RecipeRegistry.InjectSingleRecipe` 会按 `BuildRecipeKey` 去重：

```csharp
$"{result.id}|{result.amount}|{result.resultCondition}|{result.isLiquid}|{材料key}"
```

该 key **不含 INT 与 category**，且 `BuildIngredientKey` 会展开 `quality.amount`；由于 `CraftingQuality(string)` 的默认 `amount` 就是 `1f`，本模组的 `new CraftingQuality("hammering", 1f)` 与原版完全等价，key 一致，于是被静默跳过（`return false`，不写日志）。

结论：该配方**不重复实现**，直接使用原版。

补充核查：原版配方**会消耗耐久**。`RecipeItem.UseItem` 里：

```csharp
if (specific) item.condition -= minimumCondition;
else item.condition -= quality.amount / 工具品质等级;
if (destroyItem) Destroy(item.gameObject);
```

`destroyItem = false` 只表示「不销毁物品对象」，与耐久扣除无关；`minimumCondition = 0f` 是最低耐久门槛（任何磨损的工具都能用），也不是零消耗。原版实际扣除 `1 / 工具可捶打等级`：

| 工具等级 | 单次扣除 |
| --- | --- |
| 1 | 1.0（工具报废） |
| 2 | 0.5 |
| 3 | 0.333 |
| 5 | 0.2 |

若要实现真正零消耗，可把需求写成 `new CraftingQuality("hammering", 0f)`：`GetQualityThatMeetsCriteria` 用 `q.amount >= target.amount` 判断，`0` 会匹配任意可捶打工具，且 `quality.amount / q.amount = 0` 不扣耐久；同时该 key 与原版（amount = 1）不同，不会被 CCL 去重。代价是配方需求可能显示为「可捶打 0」。当前未采用，保留原版行为。

验证边界：Release 编译 0 警告 0 错误；游戏内实测三种电池续航与贴图正常（用户确认）。未验证：联机多端表现、取下电池后耐久归零的边界。

## v1.9.4 · 2026-12-09

只做资源优化，代码逻辑未变。

**黎明重构钻机音效大幅压缩**

- `audio/DawnDrillLoop.wav`（2320 KB，48 kHz 立体声 16-bit）→ `audio/DawnDrillLoop.ogg`（331 KB，Vorbis q0.7）。
- 压缩依据：频谱分析显示该音效 8 kHz 以下占 99.29% 能量、12 kHz 以下占 99.98%，48 kHz 采样率严重超出实际需要。
- 质量验证（相对原版）：RMS -19.96 → -20.13 dB、帧数差 1024（Vorbis 块对齐，21 ms）、头部静音 0 ms、首尾跳变 0.1432 → 0.0336（比原版更平滑）、各频段幅度偏差 ±11% 以内。
- `DrillLoopSound.cs` 的加载路径由 `.wav` 改为 `.ogg`；加载失败仍回退到原版 `drillLoop`。

**成品体积**

- 插件总大小 2536 KB → **557 KB**（-78%）。

**未改动**

- 冰的两个音效保持 MP3 128 kbps 不变。实测其频谱 90% 能量在 4 kHz 以下（语音类内容），低码率 Vorbis 压缩会造成低频 +236%、中频 +459% 的严重失真；而可接受质量下 `Ice ice again` 无压缩空间（q0.35 时为原大小的 100%）。收益不足 5%，不值得损失听感。

## v1.9.3 · 2026-12-09

采纳外部代码审计（GPT 生成的 1.9.3 优化包）作为新基线。该版修复了 1.9.2 中 8 个真实缺陷，并保留全部既有功能。已编译验证（0 警告 0 错误）。

**联机（严重）**

- **`NetState` 解析失败永久锁定**：1.9.2 在一次找不到 `CasualtiesMP` 后即永久返回"非客机"，导致客机被误判为单机、本地执行主机权威操作。改为 `ResolveRetryInterval = 5s` 定期重试解析 + `StateRefreshInterval = 0.5s` 刷新状态；反射目标失效时 `ClearResolution()` 后允许重新解析。
- **补软依赖声明**：新增 `[BepInDependency("CasualtiesMP", SoftDependency)]` 与 `[BepInDependency("com.dden.loongnova", SoftDependency)]`，由 BepInEx 保证 Together / LoongNova 先于本模组加载，从根本消除加载顺序问题。
- **龙源心量卡取卡失败仍清空状态**：1.9.2 在 `SpawnCustomItem` 返回 null 时仍执行 `owner.condition = 0` 等清理，导致心量卡凭空消失。改为先生成、成功后才清空；失败时保留已安装电池并告警。
- **取卡拾取用错玩家**：1.9.2 用 `PlayerCamera.main.body`，主机处理远端请求时会指向主机自己。改为 `owner.GetComponentInParent<Body>()`，拾取到钻机真正所属的玩家。
- **霰弹枪请求**：新增包长校验（`reader.AvailableBytes < sizeof(ushort) * 2`）与客户端本地归属校验；距离判定改用平方距离。

**组件（中等）**

- **`BlastHelmetLight` 失败永不重试**：`_built = true` 曾位于 try 开头，资源缺失后永久失效。改为初始化成功后置位、失败按 `BuildRetryInterval = 5s` 重试，并清理失败的克隆对象；`Awake`/`OnEnable`/父级变化时重新识别穿戴者。
- **`DrillLoopSound` 循环音效残留**：组件因离开玩家槽位被禁用后 `Update` 不再运行，`AudioSource` 仍在播放。新增 `OnDisable` → `StopAudio()`；音效资源加载失败时按 `ClipRetryInterval = 5s` 重试；未持电时不发声。
- **`AmmoBelt` 重复扫描**：1.9.2 每个弹药带组件的 `Update` 都遍历整个 `All` 列表（N 个带 = N² 次）。改为静态调度器 `_nextTransferAll` + `TryTransferAll()`，全局每 10 秒只遍历一次。
- **`LootPool` 的 custom 判断漏过 AllTraders**：1.9.2 用 `IsTrader(source) && source != Trader3`，而 `IsTrader` 含 `AllTraders(112)`，`112 != 64` 为真导致漏过。改为精确匹配 `source == Trader1 || source == Trader2`。

**健壮性**

- 注册容错框架：`TryRun` / `TryRegisterItem` / `TryRegisterRecipe`，单个物品或配方异常不再阻断后续注册；物品注册失败时跳过对应配方，并检查配方依赖的 DS 物品是否都已注册。
- 掉落池只收录注册成功的物品：`RefreshRegisteredItems` + `FilterRegistered`，避免掉出不存在的物品 ID。
- 新增 `Plugin.HasBatteryCharge(Item)` 统一电池供电判断（钻机、黎明钻机、等离子束发射器、头灯共用）。
- 电池数值防御：`maxCharge` / `condition` 的 NaN/Infinity 检查。
- `IcePlush` 碰撞判定改用平方距离并受 `IsOn` 约束。

**构建工程**

- 资源引用修正为仓库平铺结构（`figure\`、`audio\`、`zh-CN.json`、`EN.json`）。
- 统一使用仓库 `Directory.Build.props` 的 `GameDir` / `ManagedDir` / `BepInExCoreDir` / `BepInExPluginsDir` / `CoreLibDll`，不引入第二套 `GameRoot` / `DS.Local.props` 配置机制。

**保留的既有功能**（逐项核对无缺失）

黎明重构钻机（攻击 300/结构 325/距离 5/INT 17/rec 15/耗电 0.0025:0.003）、黎明芯片（缩放 0.3/物品栏 3.333/重量 0.3/价值 60/INT 14）、黎明化品质（`dawnification`）、龙域武库版配方（LN 三组件 + 电磁动力构件 ×2 + LN 能源组件 + 龙化 200）、material 掉落池（`MaterialChance = 0.001`，仅 Trader1/2）、龙源心量卡装卸、按物品区分的循环音效。

验证边界：Release 编译 0 警告 0 错误（用 Together 5.5.7 引用）。**尚未游戏实测**：联机客机判定、多弹药带并发、取卡失败路径、头盔重试、trader 分布。

## v1.9.2 · 2026-12-08

新增材料「黎明芯片」，并把黎明重构钻机的配方分化为龙域武库版与原版。

**新增物品：黎明芯片（`dawn.dawnmicrochip`）**

- 分类 `custom`、标签 `material`，重量 0.3、价值 60、识别 INT 14。
- 可交易（`untradeable = false`），无使用功能。
- 自带 1 点自定义品质「黎明化」（`dawnification`），通过 `LocaleRegistry.RegisterCraftingQuality` 注册显示名。
- 贴图 25×25：场景 `SpriteScale = 0.3`，物品栏 `InventoryIconScale = 3.333`（乘积 = 1.0）。
- 无合成配方，仅商人出售。

**商人出售机制（复用 DS 的 CCL 稀释入口）**

- 芯片保持 `DropPool.None` + `WorldSpawnPerChunk = 0`：不进 CCL 的类别池与显式池，因此**不会被箱子、尸体或世界散落抽到**。
- 在 `LootPool.cs` 新增 `material` 分支（对应原版 `custom` 类别）：新增 `MaterialChance = 0.001` 与 `MaterialEntries` 表；`Eligible` 对 `custom` 只放行商人，并**排除 `DropPool.Trader3`**（= `TraderScript.character == 2`，即 dune）；`BaselineEntries("custom") = 104`。
- 结算沿用现有公式：`EntryChance = min(1, 总和 × Dilution / 0.4)`，命中后仍过 40% 门槛。`custom` 池未稀释时 `Dilution = 1.0`，故 **0.001 × 1.0 / 0.4 × 0.4 = 0.1%** 的实际出货率，比腿包/子弹带（0.25%）稀有 2.5 倍。
- 好处：与 DS 其它物品共用同一套稀释保护，其它模组往 `custom` 池塞物品时会同步稀释，无需维护两套逻辑。

**黎明重构钻机配方分化（INT 17 不变）**

- **龙域武库版**（检测到 `com.dden.loongnova` 时）：实验性钛合金钻机、实验性等离子束发射器、LN-重型工程组件、LN-量子数据寄存器、LN-电磁动力构件 ×2、LN-能源组件、龙化性质 200、黎明化性质 1。
- **原版**（未装 LoongNova）：保留原有材料（厚钛板 ×2、大电池 ≥25%、导线 ×2、电路板 ≥80% ×2、加工铜 ×2），**新增黎明化性质 1**；工具门槛固定为可捶打 4 + 可切割 4，**不再随 EnhancedTools 切换为工程化/可改造**。

验证边界：Release 编译 0 警告 0 错误。**尚未游戏实测**：黎明芯片的商人出现率与图标大小、黎明化品质在合成界面与物品详情的显示、两套配方按 LoongNova 有无的切换。

## v1.9.1 · 2026-12-08

合并外部代码审计（GPT 生成的 1.8.1 修复包）中经复核成立的 8 项改进，并修复此前源码编辑遗留的编码损伤。已游戏实测通过。

**联机安全**

- **霰弹枪请求节流**：按玩家 `Body` 的 `ConditionalWeakTable` 弱引用节流，0.35 秒一次，且在解析包体与查找同步对象**之前**执行，畸形/高频包不能强迫主机重复做事。
- **归属校验加严**：要求弹药带与霰弹枪都位于请求者的 `Body` 层级（`GetComponentInParent<Body>()`），不再仅校验距离。
- **syncId 前置校验**：客机发送前用 `checked` 强转并拒绝 0 与相同值，避免无效包占带宽。

**数值与状态防御**

- **负重原始值保存**：`BatteryEncumbranceMode` 记录接管前的 `encumberanceMult`，关闭功能或组件失效时精确还原（原为硬编码 `1f`）。
- **NaN/Infinity 防御**：`AmmoBeltRules.Fits` 校验物品重量、单体上限、已装重量、总容量四项，任一异常即判定装不下。
- **掉落判定防御**：`TryPick` / `Pick` 增加 `IsInfinity` 检查。
- **电池判断统一**：`BatteryEncumbranceMode` 改为 `hasBattery && hasCharge`，与自动装填、头灯一致。

**资源加载**

- **冰玩偶音效重试**：仅在两个音效都加载成功时置 `_loaded`，否则每 10 秒重试一次，警告只报一次（原为无条件置位，资源缺失即永久失效）。

**源码卫生**

- 修复 `LootPool.cs` 6 处中文注释乱码、`AwardChance` 常量注释与代码粘连。
- 移除 `AmmoBelt.cs` 的 UTF-8 BOM。
- 全部 12 个 `.cs` 文件现为无 BOM、无坏字符、引号配对。

**未采纳的审计建议**（复核后判定为倒退或与现状重复）

- 移除 `_lastAllFull` 扫描缓存 —— 该缓存修的是「弹匣装满后再也不补」的缺陷。
- 移除 `AmmoBeltAutoReload.All` 静态列表 —— 多弹药带遍历依赖它。
- `LootPool` 内联 `IsRemoteClient` —— 已统一在 `NetState`，不应重复实现。
- `MultiplayerRole` 的 fail-closed 语义 —— 联机插件存在但角色 API 读不到时按客机处理；虽更安全，但 Together 改 API 时会导致自动装填/掉落静默失效，经确认保持 `NetState` 现有放行策略。

验证边界：Release 编译 0 警告 0 错误；**已游戏实测**（联机霰弹枪装填与节流、负重倍率与还原、龙源心量卡装取、冰玩偶音效重试、黎明钻机全部功能）。

## v1.9.0 · 2026-12-07

新增物品：黎明重构钻机（`DawnReconstructionDrillRig`），实验性钛合金钻机的升级型号。

**物品属性**

- 分类/标签 `tool`，重量 3，价值 60，识别 INT 15。
- `onlyHoldInHands`、`usableWithLMB`、`autoAttack` 开启，`usableOnLimb` 关闭。
- `destroyAtZeroCondition = false`（耐久归零停止工作而非销毁）。
- 贴图 `figure/Dawn Reconstruction Drill Rig.png`（64×60），`SpriteScale = 0.5` 使显示尺寸接近原钻机（30×30×1.0）。
- `VisualOffset = (0, 0.12)`：手持时略微上移。
- `DropPool.None`：不掉落，仅可合成（配方待补）。

**攻击数值**

- `damage 300`、`structuralDamage 325`、`attackCooldownMult 0.1`、`distance 5`、`knockBack 80`、`cooldown 0.1`、`volume 0.6`、`rotateAmount 2`。
- `staminaUse 0`、`piercing/physicalSwing/doAttackAnim` 均为 false、`attackAnim` 为 null、`swingSounds` 空数组。
- `metalMoreDamage = true`：同为等离子切割器的对金属十倍伤害特性。

**电池与耗电**

- `SpawnWithBattery = false`：出厂不带电池。
- 每次攻击耗电：普通电池 `0.003`，龙源心量卡 `0.0025`。
- 新增 `DawnDrillBattery.cs`：原版 `BatteryItem.LoadBattery` 会拒绝 `maxCharge > maxAllowedCharge`（Large 预设上限 300），龙源心量卡容量 1000 会被拒；该补丁只对黎明钻机放行龙源心量卡，其它电池仍走原版校验。

**音效**

- 复用 `DrillLoopSound`（2D、本地音量 1、他人 0.5、范围 12 格、评估 0.2s、渐入渐出 3/1.3、停止音调 0.2）。
- `LoadClipFor` 按物品 id 选择音效：黎明钻机用 `audio/DawnDrillLoop.wav`，钛合金钻机沿用原版 `drillLoop`；专属音效缺失时回退到原版并告警。

**音效设计说明**

- `audio/DawnDrillLoop.wav` 以原版 `drillLoop` 为底（权重 0.62），只做辅助增强，不做任何周期性振幅调制。
- 分析发现原版"钻机感"来自 150 Hz 基频的完整谐波序列，且振幅恒定（RMS 稳定在 0.100），因此本音效的所有新增层要么取自原版自身频段（100–340 Hz 低频重量 0.20、2.4–5.2 kHz 金属锐度 0.18），要么精确落在 150 Hz 谐波网格上（2250 Hz 纯音，为第 15 次谐波，权重 0.09），外加 6–9 kHz 微量高频气息（0.045）。
- 响度对齐原版（RMS -20.0 dBFS，峰值 -9.0 dBFS，原版为 -9.2）。
- 此前的失败方案已全部废弃：v7–v12 的"从零合成"因引入周期调制而出现螺旋桨/吹风机/风扇听感；v14–v17 的高频科技层（8.2–9.8 kHz 纯音、金属谐振群）被判定刺耳；v18 的低沉能量嗡鸣（75–300 Hz 谐波叠加）经试听后未采用。最终定为纯增强版（原版为主 + 四层辅助）。

**双语文本**

- `zh-CN.json` / `EN.json` 各新增 `DawnReconstructionDrillRig` 与 `...dsc` 两键（共 20 键）；中英名称为「黎明重构钻机 / Dawn Reconstruction Drill Rig」。

验证边界：Release 编译 0 警告 0 错误。音效方向已由用户试听确认（"以原版为底 + 辅助增强"）。**尚未游戏实测**：物品生成与外观、攻击数值与耗电、龙源心量卡装载、循环音效播放。

## v1.8.1 · 2026-12-07

代码审查与漏洞修复，配置键与物品 id 全部不变。

**严重**

- **`Awake` 把物品注册与 `PatchAll` 放在同一个 try 里**：注册阶段任何异常都会让补丁完全没挂上（白名单、掉落、组合全部失效）。现改为**先挂补丁、再注册物品**，两者独立 try，互不影响。
- **`ContainerItemCache` 用 `Cache.Add`**：`ConditionalWeakTable` 在并发 Add 同一 key 时抛 `ArgumentException`（`CanHoldItem` 可能在物理线程触发）。改用 `GetValue`，天然幂等。
- **客机请求缺少归属校验**：`BeltShotgunNetwork.ServerLoad` 只校验可达距离，伪造 syncId 可让主机操作他人或地上的物品。新增 `OwnedBy` 校验（必须在请求者的手上、槽位或身体层级内）。

**中等**

- **自动装填的「全满」缓存永久跳过**：原逻辑用 `childCount` 作缓存键，但弹夹装填后 `rounds` 变了而 `childCount` 不变，导致装满后再也补不上。现在只在确认全满时置位，本轮装填过就清空。
- **`MoveToBelt` 先移出父级再判容量**：`CanHoldItem` 失败时物品已经被 `SetParent(null)` 掉到地上。改为先判容量；并加异常回滚到原父级。
- **`UnloadRoundInto` 资源泄漏**：`LoadItem` 抛异常时实例化的子弹不会被销毁。改用 try/finally 统一回收。
- **`BeltShotgun.CanCombine` 补丁没检查开关**：关闭 `Enabled` 后拖拽仍被接管。补上 `Plugin.IsOn`。
- **`BatteryEncumbranceMode` 组件早于 Item/Container 挂载**：`Awake` 里 `GetComponent` 拿到 null 后永不重试。改为按需解析；并在 `OnDisable` 还原 `encumberanceMult`，避免容器复用时残留自定义值。
- **`BlastHelmetLight.Build` 失败后永不重试**：`_built = true` 写在 try 之前。改为成功才置位，失败按 5 秒间隔重试；`Light2D` 缺失时销毁克隆体。
- **`IcePlush` 音效加载失败后永不重试**：`_loaded` 无条件置位。改为失败后 5 秒重试窗口。

**轻微 / 优化**

- **联机判定重复实现两份**（`AmmoBelt` 与 `DsLootRules` 各一份，都遍历全部程序集）：抽出 `NetState.IsRemoteClient()` 单一实现，带 5 秒缓存与一次性类型解析。
- **`LootPoolPatches` 的 `__state` 无对应 Postfix**：冗余参数，移除；并给 `DropPoolRegistry` / `ExplicitPools` 缺失补上明确警告。
- **`Container.CanHoldItem` 与 `LoadItem` 判定重复**：抽出 `AmmoBeltRules.Fits`。
- **开关判定写法不统一**：新增 `Plugin.IsOn` / `Plugin.IsDebug`，替换全部 `X != null && X.Value`。
- **`DrillLoopSound.OnEnable` 的 `if (slot == null)` 条件**：父级已变但 `slot` 非空时不刷新，改为无条件 `RefreshSlot()`。
- **`DdenSummary` 不反映开关状态**：补「已禁用 / Disabled」，并补齐英文翻译条目。
- **`Enabled` 运行中切换无反馈**：物品注册在 `Awake` 完成无法热插拔，现订阅 `SettingChanged` 并明确提示「补丁立即生效，物品注册需重启」。

验证边界：Release 编译 0 警告 0 错误。**本轮全部为静态审查 + 编译验证，未做游戏实测**；需要实测确认的项：子弹带自动装填与收纳、霰弹枪拖拽装填（含客机请求）、头盔头灯、负重倍率、冰玩偶音效。

## v1.8.0 · 2026-12-06

- 移除内置 EMI 兼容（`EmiCompat.cs`、`ItemSprites` 图标表、`RegisterSprite` 调用），统一由独立模组 EMI-CCL-Fix 负责。

## v1.7.9 · 2026-12-06

- 新增 EMI 兼容：图鉴/合成树里的 DS 物品显示真实图标（9 个），并修正 CCL 物品被 EMI 判为「无生产配方」的问题。
- 修复上一版把 EMI 补丁写进 `PatchAll` 导致 DS 全部补丁未挂载：EMI 比 DS 晚加载，`TargetMethod` 返回 null 会中断 `PatchAll`；现改为 Tick 内延迟挂载并重试。
- CCL 在 `Recipes.SetUpRecipes` 注入配方、EMI 在同处重建索引，二者同级；DS 以 `Priority.Last` 在其后再触发一次 EMI 目录重建。
- 诊断：打印配方统计（总数/DS 配方数）与 EMI 查询失败明细。

## v1.7.3 · 2026-12-02

- 适配 CUCoreLib 1.2（编译验证，无破坏性变更：`DropPoolRegistry.TryGetRandomItemId` 签名与 `ExplicitPools` 字段均未变）。
- 合并三个电量负重组件为 `BatteryEncumbranceMode`，按物品 id 查表（腿包 0.05/1、子弹带 0/0.4、重力箱 0/0.5）。
- 白名单与 `LoadItem` 补丁加 `HarmonyPriority(Priority.First)`，避免 Together 的 `FixInvDrag` 抢先接管 `CanHoldItem`。
- 拆分 `AmmoBeltPatches.cs`（规则、补丁、容器缓存）与 `AmmoBelt.cs`（自动装填/转移），删除未使用参数与 using。

## v1.7.4 · 2026-12-06

- 物品图标登记表（ItemSprites）与 EMI 图标替换。

## v1.6.1 · 2026-12-04

- 便携折叠箱配方（INT 14，实用页）：可折叠工具箱、废料块、废料管 ×2、废料板 ×3、细绳 ×2、木板 ×2、生化流体 25mL、可切割 2；ET 版为可改造 2，普通版为可捶打 2。
- 便携折叠箱加入动态 CCL 稀释入口的 container 类别，权重 0.004。

## v1.6.0 · 2026-12-04

- 新增第八件物品：便携折叠箱（Portablecollapsiblebox）
  - 折叠工具箱的扩容版：容量 12u / 单件 5.5u / 负重倍率 0.25；
  - 重量 3.5u、价值 45、识别度 9、腐坏 600 分钟（空箱与静止不腐坏）；
  - onlyHoldInHands = false：可放进背包/背部位；耐久归零销毁；
  - 贴图 figure/Portable collapsible box.png（24×24，ppu 8）。

## v1.5.1 · 2026-12-03

- 可折叠工具箱新增配方（INT 13，实用页）：工具箱、废料管 ×2、废料板、木块、木板 ×2、可切割 2、可捶打 2。
- 加入动态 CCL 稀释入口的 container 类别，权重 0.005。

## v1.5.0 · 2026-12-03

- 新增第七件物品：可折叠工具箱（Foldabletoolbox）
  - 分段铰接的工具箱，容器 8u / 单件 5u / 负重倍率 0.35；
  - 重量 3.7u、价值 40、识别度 7、腐坏 540 分钟（空箱与静止不腐坏）；
  - onlyHoldInHands = false：可放进背包/背部位（原版工具箱只能手持）；
  - 耐久归零销毁；贴图 figure/Foldable toolbox.png（32×15，ppu 8）。
## v1.4.9 · 2026-12-03

- 新增 Magazine Merge 兼容：把自动装填子弹带拖到霰弹枪上，一次性把带内 12 号霰弹压进枪。
- 联机支持（参考 Magazine Merge 的请求-执行模型）：客机发送带子与枪的 syncId（频道 dstool.belt.loadgun.v1），主机按 syncId 反查、校验类型与 6 格可达性后执行，状态由 Together 同步回客机。
- 未安装 CasualtiesMP 时不注册频道，Together 类型仅在调用时才解析，单机不受影响。
## v1.4.7 · 2026-12-02

- 修复冰玩偶配方不出现：RegisterIceRecipe 此前未被 Awake 调用；配方分类改为 Utilities（玩偶属实用类）。
- 语言切换刷新补全子弹带、改装防爆头盔、冰（此前只刷新钻机/等离子/腿包）。
- 清理：删除与 LootPool 重复且无人调用的 LootSourceEligible。
- 性能：掉落 Entries 改静态数组（不再每次抽取分配枚举器）；子弹带容量容差提取为常量；IsWorn 加缓存；AutoReload.Update 合并时间判断。
- 修正 Update 注释的扫描间隔描述（1 秒 → 3 秒）。
## v1.4.6 · 2026-12-01

- 自动装填子弹带增加电量门槛：无电池或没电时停止自动装填与自动收纳（此前无电池也会工作）。
- 判定用 BatteryItem.hasBattery && hasCharge，穿戴与主机/单机前提不变。
## v1.4.5 · 2026-12-01

- 冰玩偶获取方式：
  - 配方（INT 6）：冰敷包（不消耗）＋ 流体 250 ＋ MP3 播放器；
  - 加入动态 CCL 稀释入口的 utility 类别，权重 0.005（环境池 57 项时不稀释，扩充后按 B/N 递减）。
- 说明：直摇已于 1.4.3 移除，本次掉落仅走稀释入口。
## v1.4.4 · 2026-12-01

- 新增第六件物品：冰（ice）玩偶，数值同原版毛绒玩偶（utility、belttool、重量 0.15、识别度 6、耐久归零销毁），价值 1，32×32 贴图；
- 发声 99% 播 audio/Ice ice ice.mp3、1% 播 audio/Ice ice again.mp3；手捏与落地撞击（相对速度 > 2）都会触发；
- 资源目录调整：贴图文件夹 images → figure，新增 audio 存放音频；csproj 同步复制规则。
## v1.4.3 · 2026-11-30

- 加入动态 CCL 稀释入口（同 DDEN.LoongNova 的 ArsenalLootPool）：按原版基准条目数 tool 22 / container 17，实际池更大时按 B/max(B,N) 稀释，命中后再过 40% 出货门槛；
- 保留直摇作为兜底：入口未命中时仍按固定概率（钻机/等离子 0.5%、腿包/子弹带 0.25%）替换，不受池大小稀释；
- 入口与直摇都只在主机/单机执行。
## v1.4.2 · 2026-11-30

- 掉落改为只保留直摇，取消保底虚拟占位池（此前保底 1/(N+1) × 25% 在 N 小时命中率过高）；
- 概率：钻机 0.5%、等离子束发射器 0.5%、特种腿包 0.25%、自动装填子弹带 0.25%（按类别分组）。
## v1.4.1 · 2026-11-30

- 改装防爆头盔配方（INT 15）：
  - ET 版：防暴头盔、头灯、厚钛板、加工铜、电路板（≥80%）、一捆导线 ×2、柔性玻璃 ×2、生化流体 40mL、可改造 4、可切割 2；
  - 普通版：防暴头盔、头灯、厚钛板、加工铜、电路板（≥80%）×2、一捆导线 ×3、柔性玻璃 ×3、生化流体 50mL、可切割 2、可捶打 2。
## v1.4.0 · 2026-11-30

- 新增第五件装备：改装防爆头盔（Modifiedblasthelmet）
  - category custom、重量 1、价值 60、识别度 12、不可交易；
  - 穿戴 Head / hat，护甲 3、受击不损耐久（wearableHitDurabilityLossMultiplier = 0）、耐久归零不销毁；
  - Large 电池（300）自带，顶部头灯：克隆原版 headlamp 的 Light 子物体（保留 prefab 位置与旋转），由 LightItem 按电量开关，左右朝向随身体镜像；
  - 图标 images/Modified blast helmet.png，中英文本已补齐。
## v1.3.17 · 2026-11-29

- 等离子束发射器数值：damage 30 → 40，cooldown 0.07 → 0.1；
- 性能：IsRemoteClient 反射结果缓存 5 秒；TryTransfer 复用组件已缓存的 Item/Container；容器数组与弹夹/子弹列表改为静态复用；子弹 prefab 缓存；
- 性能：钻机音效距离判断改用 sqrMagnitude；SweepAll 间隔 1 秒 → 3 秒；电池减重检查 0.5 秒 → 1 秒。
## v1.3.16 · 2026-11-29

- 直摇也按类别分组：tool 位只出钻机/等离子，container 位只出腿包/子弹带（此前直摇不分类，工具位可能直接出腿包）。
## v1.3.15 · 2026-11-29

- 掉落判定与 DDEN.LoongNova 对齐：保底 Prefix（1/(N+1) 虚拟占位 + 25% 中奖）+ Postfix 直摇；
- 概率：钻机 0.02、等离子束发射器 0.02、特种腿包 0.015、自动装填子弹带 0.015。
## v1.3.14 · 2026-11-29

- 性能：转移不再遍历 Item.allItems，子弹带组件注册静态列表按需遍历；
- 性能：CanHoldItem/LoadItem 用 WeakTable 缓存 Container→Item 引用；
- 性能：装填在上次扫描弹夹全满且 childCount 未变时跳过（增删物品自动恢复）。
## v1.3.13 · 2026-11-28

- 修复补丁未生效：Harmony PatchAll 改为扫描整个程序集（此前只扫描 Plugin 类，独立补丁类全部未挂上）；
- 白名单只保留 id 锁：移除 TagRestriction 与每 2 秒定期清理；
- 转移扫描跳过子弹带自身容器，装满 180 颗后不再重复遍历带内子弹；
- 容器容量判定容差 0.05u，容量仍显示 9u。
## v1.3.12 · 2026-11-28

- 子弹带容量保持 9.0（界面显示 9u），容量判定加 0.005u 容差，解决“显示剩 0.05u 却放不进最后一颗鹿弹”的浮点问题。
## v1.3.10 · 2026-11-28

- 拆 12 号霰弹盒改为直接生成子弹并装入子弹带（不再走 UnloadRound/AutoPickUpItem），避免子弹掉一地或被拾取到主机身上。
## v1.3.9 · 2026-11-28

- 容器白名单改三层拦截：原生 TagRestriction（bullet/belttool）+ Container.LoadItem Prefix + 每 2 秒弹出误放的非白名单物品；
- 不再单独依赖 CanHoldItem 补丁（此前被其它模组容器补丁绕过导致任意物品可放入）。
## v1.3.8 · 2026-11-28

- 白名单改为 Harmony Prefix 直接接管 Container.CanHoldItem（同 DDEN.LoongNova 的 BatteriesOnly），返回 false 跳过原方法，避免被其它模组的容器补丁覆盖；
- 自动装填间隔 2 秒改为 4 秒。
## v1.3.7 · 2026-11-28

- 修复白名单失效：弱表缓存只缓存“命中”的子弹带容器，不再缓存否定结果（CanHoldItem 早于组件添加时误判，导致任意物品都能放入）。
## v1.3.6 · 2026-11-28

- 修复客机自动收纳失效：转移改为遍历所有穿戴中的子弹带，按各自主人的容器处理（主机/单机执行），客机子弹/弹夹也能被收进子弹带。
## v1.3.5 · 2026-11-28

- 性能：AmmoBeltCanHoldPatch 用弱表缓存“容器是否子弹带”，CanHoldItem 高频调用不再反复 GetComponent；
- 性能：TryTransfer 复用静态 List/HashSet，每轮转移不再重新分配集合。
## v1.3.4 · 2026-11-28

- 掉落改为保底池机制（同 DDEN.LoongNova 的 ArsenalLootPool）：
  - 在 CCL TryGetRandomItemId 前以 1/(普通条目+1) 概率“虚拟占位”，命中后按 25% 概率从加权条目中选一个；
  - 权重：钻机 20%、等离子束发射器 20%、特种腿包 15%、自动装填子弹带 15%；
  - 保留常规直摇（每次合格抽取 20/20/15/15）；
  - 仅主机/单机执行。
- 腿包与子弹带配方 INT 改为 15。
## v1.3.3 · 2026-11-28

- 自动装填子弹带配方（INT 14）：
  - ET 版：子弹带、钛棒 ×2、加工铜、电路板（≥80%）、一捆导线、柔性玻璃 ×2、生化流体 40mL、工程化 1、可改造 4、可切割 2；
  - 普通版：子弹带、钛棒 ×2、加工铜、电路板（≥80%）×2、一捆导线 ×2、柔性玻璃 ×3、生化流体 40mL、可切割 2、可捶打 2。
## v1.3.2 · 2026-11-28

- 自动收纳扩展：除了三种子弹，手枪弹夹（smallmagazine）与步枪弹夹（riflemagazine）也会从槽位/穿戴/其他容器转移到子弹带。
## v1.3.1 · 2026-11-28

- 自动装填优化：childCount 未变时跳过扫描；每 2 秒检查一次；找到未满弹夹后只装一发；
- 新增弹药转移：每 10 秒把玩家其他容器里的三种子弹转移到本子弹带（主机/单机）；
- 两者都要求子弹带穿在身上（bandolier 槽）执行，未穿戴时不做任何处理；
- csproj 增加 UnityEngine.Physics2DModule 引用（转移时访问 rb.simulated）。
## v1.3.0 · 2026-11-28

- 新增第四件装备：自动装填子弹带（Autoreloadingammobelt），实验性容器：
  - 容量 9.0、单件 0.55（步枪弹夹 0.5 可放入）、无电池负重倍率 0.4、有电池 0；
  - Large 电池（300），不随电池爆炸、耐久归零不销毁；
  - 可穿戴 UpTorso / bandolier，视觉偏移 8；
  - 只收三种子弹（9mmround/556round/12gauge）与手枪/步枪弹夹（smallmagazine/riflemagazine），Container.CanHoldItem 后置白名单校验；
  - 容器内弹夹每 1 秒自动装填一颗同口径子弹（仅主机/单机执行）；
  - 图标暂用原版子弹带贴图占位，正式贴图待补。
## v1.2.13 · 2026-11-27

- 稀有度改为概率替换（同 DDEN.LoongNova 的 LootPoolPatches）：三件物品 DropPool=None 移出类别池，改为 CCL TryGetRandomItemId 后置 Postfix，命中才替换；
- 概率：实验性钛合金钻机 20%、实验性等离子束发射器 20%、实验性特种腿包 10%；只在商人/容器类来源且 category 为 tool/utility/container 时参与；
- 移除 SpawnFrequency（稀有度）配置与相关 DdenDocs/双语条目（份数不再适用）。
## v1.2.12 · 2026-11-25

- 稀有度改为与 EnhancedTools 一致：三件物品去掉显式 DropPool，改走 CCL 默认类别池（SpawnFrequency=1 份，与原版同类物品同池），解决空投仓/胶囊容器 1/3 高概率；
- 移除 CorpseSpawn 配置（默认类别池无法按来源控制尸体）；SpawnFrequency（稀有度）保留，改完需重启。

## v1.2.11 · 2026-11-25
- 配置项中文显示名与实验性标记：启用/日志（正常色），尸体刷新/稀有度（实验性色），label 随中英切换翻译。

- DDEN 配置页新增两项：CorpseSpawn（是否从尸体低概率刷新，默认关）、SpawnFrequency（战利品池份数，1-20，默认 1=最稀有），注册时生效（改完需重启）。
- 全部配置项在 DDEN 显示正常颜色（不再实验性），DdenDocs 逐项提供 功能/问题/方案 说明；
- 补全中英双语覆盖（配置描述 + DdenDocs 文本 + 标题/状态）。

## v1.2.10 · 2026-11-25

- 修复与 JDI-DDEN 的 DDEN 配置键冲突：cfg section 由 General 改为 DS Tool Extension（DdenDocs 全局以 section/key 为键，General/Enabled 冲突导致 JDI 的条目被覆盖为实验性）。
- 旧 cfg（General/Enabled、General/DebugLog）回到默认值（Enabled=true、DebugLog=false），功能无影响。

## v1.2.9 · 2026-11-25

- 稀有度定稿：三件物品去掉世界散布（WorldSpawnPerChunk 移除），改为仅从 ContainerCrate/DropCapsule/CapsuleContainer 与三个商人池低概率获得（SpawnFrequency=1，最稀档）；不含医疗箱/食品箱/尸体。

## v1.2.8 · 2026-11-25

- 三件物品设置低概率世界生成（WorldSpawnPerChunk=0.001，不再注入随机战利品池），降低刷新率。

## v1.2.7 · 2026-11-24

- 性能：DrillLoopSound 静态缓存 drillLoop clip；Update 在静默时早退；物品不在玩家槽位时禁用组件，Plugin 每 1 秒兜底重新检查（Parent 变化未触发也能恢复）。

## v1.2.6 · 2026-11-23

- 性能优化：DrillLoopSound 缓存 InventorySlot/本地 Body，状态每 0.2 秒评估一次；BatteryEncumbranceReduction 每 0.5 秒检查一次，减少每帧 GetComponent 与容器字段写入。

## v1.2.5 · 2026-11-23

- 循环音效调试日志改为配置开关（General/DebugLog，默认关闭），减少长期游玩时的日志开销。

## v1.2.4 · 2026-11-23

- 多人音效调整：本地玩家手持钻机正常播放；其他玩家的钻机在 12 米内以 0.5 音量播放，远处静音。

## v1.2.3 · 2026-11-23

- 修复多人下客机使用钻机时主机也会播放钻机循环音效的问题：只让本地玩家手里的物品发声。

## v1.2.2 · 2026-11-23

- 实验性特种腿包增加双配方（INT 14）：
  - ET 版：特种腿包、钛板 ×3、钛棒、加工铜、电路板（≥80%）、一捆导线 ×2、柔性玻璃 ×2、塑料块 ×2、生化流体 35mL、工程化 1、可改造 4、可切割 1；
  - 普通版：腿包、钛板 ×5、钛棒 ×2、加工铜 ×2、电路板（≥80%）×2、一捆导线 ×2、柔性玻璃 ×3、塑料块 ×2、生化流体 45mL、可切割 1、可捶打 1。

## v1.2.1 · 2026-11-23

- 实验性特种腿包减重改为：没电/没电池不减负重，有电池且有电时减 95%（`encumberanceMult = 0.05`）；
- `Container.EncumbranceReduction` 不再作为减重来源（组件每帧覆盖）。

## v1.2.0 · 2026-11-23

- 新增第三件装备：实验性特种腿包（`Experimentalspeciallegpack`）：
  - 容器容量 11.5 / 单件 4.5 / 基础减负 0.05；装 Large 电池（300）；
  - 与重力袋一致：有电时容器负重倍率 0，没电/没电池恢复 1；不爆炸、耐久归零不销毁；
  - 可穿戴（ThighF）、护甲 0.35、受击耐久损失 0.15；无品质；
  - 图标：`images/Experimental special leg pack.png`。

## v1.1.1 · 2026-11-23

- 实验性等离子束发射器增加配方（INT 17，同钻机）：
  - 普通版：等离子切割器、加工铜、中型电池（≥25%）、电路板（≥80%）、一捆导线 ×4、铁钉 ×2、厚钛板、钛板 ×2、生化流体 50mL、可捶打 1、可切割 1；
  - ET 版：可捶打 1 → 工程化 1，可切割 1 → 可改造 4，其余不变。

## v1.1.0 · 2026-11-23

- 新增第二件装备：实验性等离子束发射器（`Experimentalplasmaemitter`），等离子切割器升级版；
- 钻机配方材料调整：加工铜 → 厚钛板（`titaniumslab`）、废料块 → 钛棒（`titaniumrod`），普通/ET 两版同步；
- 等离子束发射器数值：damage 30 / structural 30 / metalMoreDamage / attackCooldownMult 0.4 / distance 6.5 / cooldown 0.07，耗电为切割器一半，保留肢体切割；
- 图标：`images/Experimental plasma emitter.png`。

## v1.0.2 · 2026-11-23

- 增加双配方（INT 17，同增强钛镐）：
  - 普通版：重型钻机 ×1、加工铜 ×1、中型电池（≥25%）×1、电路板（≥80%）×2、一捆导线 ×3、铁钉 ×1、废料块 ×1、生化流体 50mL、可捶打 1、可切割 1；
  - ET 版（装 EnhancedTools 时）：可捶打 1 → 工程化 1，可切割 1 → 可改造 4，其余材料不变。
- 按 `com.a4kk.enhancedtools` 是否存在二选一注册；加载顺序由软依赖保证。

## v1.0.1 · 2026-11-23

- 第一件装备：实验性钛合金钻机（`ExperimentalTi-alloydrill`），CCL 自定义物品；
- 数值：damage 125 / structuralDamage 150 / attackCooldownMult 0.3 / distance 4.5 / cooldown 0.12 / rotateAmount 6 / 重量 4 / 价值 60；
- 耗电为重型钻机的一半（`DrainCharge(0.00119047625)`），Large 电池（300）；
- 循环音效 `drillLoop`（重型钻机同款，手持且攻击时播放）；
- 中英文本走 `zh-CN.json` / `EN.json`；
- DDEN L1 接入：实验性标记 + `DdenLocalize` 双语。


































