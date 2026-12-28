# EMI-CCL-Fix 变更记录

## v1.0.2 · 2026-12-26

代码审查修复与优化，无新增功能、配置键不变。

- **修复：没装 CCL 时“软依赖”会反噬 EMI。** 旧版在 EMI 存在时仍会挂载引用 CCL 类型的两个 Postfix；CCL 缺失时第一次调用就 JIT 抛 `FileNotFoundException`，把 EMI 原生的图标/产出条件判断也打断。现在挂载前用 `CclAvailable()` 反射确认 `CustomItemInfo.Icon/ID/capacity` 与 `ItemRegistry.TryGetCustomInfo(string, out CustomItemInfo)` 可用；不可用就不挂这两个 Postfix，只保留不引用 CCL 的目录重建。重试上限的日志也会区分“未检测到 EMI 或 CCL”和“只挂上一部分”。
- **修复：开关与目录重建后，已经打开的界面不刷新。** 旧版只清 EMI 的图标缓存并重建索引，已经建好的图鉴格子和合成树模型仍显示旧结果。现在新增 `RefreshEmiUi()`，反射调用 EMI 的 `CraftingTreeHud.Active.HandleRecipesRebuilt()`（清图标缓存、清模型、重绘图鉴/合成树），`Enabled.SettingChanged`、`SetUpRecipes` 重建后以及新挂上补丁后都会调用。
- **修复：固体 CCL 物品算出 `+Infinity` 时仍不可生产。** `capacity <= 0` 时 EMI 原算法是 `sum(defaultContents) / 0`：空的是 `NaN`，非空是 `+Infinity`。旧版 `if (__result > 0f) return;` 把正无穷当成有效条件而提前返回。现在所有 `capacity <= 0` 的 `CustomItemInfo` 都一律使用配方声明的 `resultCondition`；真液体容器（`capacity > 0`）和普通 `ItemInfo` 仍保持 EMI 原逻辑。
- **修复：液体图标可能被同 id 的自定义物品覆盖。** 图标 Postfix 现在先读 `ResourceKey.IsLiquid`，液体资源直接放行，保留 EMI 的液滴与颜色；字段布局不匹配时也不再只把颜色改成白色。
- **修复：`DebugLog` 关闭时真实异常完全静默。** 现在每类异常首次无条件记一条警告（含异常类型），`DebugLog` 只决定是否附完整堆栈。
- **优化：挂载与刷新。** 复用同一个 `Harmony` 实例；部分挂载成功会重置重试预算；只在挂载状态变化时打印“已挂载”，不再每 5 秒刷屏；目录重建方法与 HUD 反射成员只解析一次。
- **优化：DDEN 配置说明。** `DdenDocs()` 幂等，并由 `DdenSummary` 读取时补登记，覆盖本模组 `Awake` 早于 `DDEN.Shared` 加载时说明丢失的情况。
- **构建：** 移除 csproj 中指向旧位置 `plugins\CUCoreLib.dll` 的重复引用（CCL 现装于 `plugins\Together\`），统一使用仓库 `Directory.Build.props` 的 `$(CoreLibDll)`；Release 0 警告 0 错误。

验证边界：Release 清 bin/obj 重编 0 警告 0 错误；反编译确认上述分支已编入；离线探针对 1.0.1 / 1.0.2 实跑确认——无 CCL 时旧版 Postfix 抛 `FileNotFoundException`、新版 `CclAvailable()` 为 False 且不挂载；`capacity=0` 且 `defaultContents` 非空的固体物品旧版 `∞ → ∞`、新版 `∞ → 0.5`，液体容器与普通物品不变。**未进行游戏内实测**：开关即时重绘、无 CCL 时 EMI 原生行为、实际界面效果需在游戏里确认。

## v1.0.1 · 2026-12-07

代码审查与修复，无新增功能、配置键不变。

- **修复：关闭 Enabled 无效。** 两个 Postfix 原先不检查开关，挂载后关掉仍会改写图标与产出条件。现在补丁内直接判断 `IsOn`，关闭后立即回落到 EMI 原生逻辑。
- **修复：真液体容器被误判。** 原先对全部 `CustomItemInfo` 套用 `resultCondition`，会把真正的液体容器（如 EnhancedTools 的 `liquidcentrifugev2`，`capacity = 1600`）也算成「无条件可生产」。现只处理 `capacity <= 0` 的固体 CCL 物品，液体容器保持 EMI 原逻辑。
- **修复：目录重建只跑一次。** 原 `_rebuilt` 标志使 `Recipes.SetUpRecipes` 只有首次会重建 EMI 索引，二次进入世界时可能又缺 CCL 配方。现改为每次进入世界都重建。
- **修复：`DebugLog` 打不出物品 id。** `ItemInfo` 没有 `id` 成员，原先反射找不到而退化成类型名；改用 CCL 的 `CustomItemInfo.ID` 字段。
- **修复：首次 Tick 看不到 EMI 就永久不挂载。** 本模组 GUID（`com…`）排在 EMI（`exmeow…`）之前，首次 Tick 必然找不到 EMI。原先的「一次判定即锁定」会让功能完全失效；现改为每 5 秒重试、上限 120 次（10 分钟）。
- **修复：开关切换后图标不变。** EMI 缓存了 `IconVisual` 对象，改开关不会重算。现在 `Enabled.SettingChanged` 会清图标缓存并重建索引，双向即时生效。
- **优化：反射缓存。** `IconVisual.Sprite/Color` 字段、`ResourceKey.Id`、`CatalogCoordinator.Rebuild`、`ResourceIconProvider.Clear` 均缓存为静态成员，不再每次调用重新查找。
- **优化：异常留痕。** 原先 `catch { }` 完全静默；现由 `DebugLog` 控制、每类只记一次，便于排查又不刷屏。
- **优化：部分挂载可续。** 图标与产出条件分别记录挂载状态，先到的先挂、后到的继续补，不再一次失败就放弃。

实测边界：Release 编译 0 警告 0 错误，反编译确认上述分支均已编入。**行为变化需游戏内验收**：关闭/开启开关后图标与合成树是否正确切换；ET 的 `liquidcentrifugev2` 合成树是否仍按原逻辑显示；DS / ET / 龙域武库固体物品是否仍正常。

## v1.0.0 · 2026-12-06

- 独立模组，从 DS Tool Extension 1.7.9 与 EnhancedTools.Rewrite 的 EmiCompat 抽出通用逻辑。
- 图标：Postfix EMI 的 `ResourceIconProvider.Get`，用 `ItemRegistry.TryGetCustomInfo(id).Icon` 替换。
- 合成树：Postfix EMI 的 `ItemConditionRules.ProducedCondition`，`itemInfo is CustomItemInfo` 时返回 `result.resultCondition`，修掉「无生产配方」。
- 索引时序：`Recipes.SetUpRecipes` 以 `Priority.Last` 再触发一次 `EMI.CatalogCoordinator.Rebuild()`，避免 CCL 与 EMI 同优先级导致索引缺配方。
- 延迟挂载：EMI 晚加载时不写入 `PatchAll`（`TargetMethod()` 返回 null 会中断整批补丁），改为独立 Harmony + 每 5 秒重试。
- DDEN 配置页接入（L1 约定，零引用）：`Enabled` / `DebugLog`，中英双语。
- 已验证：DS、ET、龙域武库的 CCL 物品在 EMI 中图标与配方均正常。