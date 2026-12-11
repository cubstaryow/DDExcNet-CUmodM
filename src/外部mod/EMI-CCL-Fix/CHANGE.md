# EMI-CCL-Fix 变更记录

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