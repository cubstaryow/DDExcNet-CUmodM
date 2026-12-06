# EMI-CCL-Fix 变更记录

## v1.0.0 · 2026-12-06

- 独立模组，从 DS Tool Extension 1.7.9 与 EnhancedTools.Rewrite 的 EmiCompat 抽出通用逻辑。
- 图标：Postfix EMI 的 `ResourceIconProvider.Get`，用 `ItemRegistry.TryGetCustomInfo(id).Icon` 替换。
- 合成树：Postfix EMI 的 `ItemConditionRules.ProducedCondition`，`itemInfo is CustomItemInfo` 时返回 `result.resultCondition`，修掉「无生产配方」。
- 索引时序：`Recipes.SetUpRecipes` 以 `Priority.Last` 再触发一次 `EMI.CatalogCoordinator.Rebuild()`，避免 CCL 与 EMI 同优先级导致索引缺配方。
- 延迟挂载：EMI 晚加载时不写入 `PatchAll`（`TargetMethod()` 返回 null 会中断整批补丁），改为独立 Harmony + 每 5 秒重试。
- DDEN 配置页接入（L1 约定，零引用）：`Enabled` / `DebugLog`，中英双语。
- 已验证：DS、ET、龙域武库的 CCL 物品在 EMI 中图标与配方均正常。