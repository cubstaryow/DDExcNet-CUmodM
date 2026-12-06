# EMI-CCL-Fix — 协作者说明

独立外部模组，L1 接入（不引用 `DDEN.Shared`，配置走反射约定），参照 [ET修复约束](../ET-Fix/AGENTS.md)。

## 硬规则

1. **只碰 EMI 与 CCL 的公开/私有成员，不改游戏与 EMI 的其它行为**；三条补丁的目标与方法名必须集中在此目录内可查。
2. **补丁必须延迟挂载**：EMI 可能比本模组晚加载，写进 `PatchAll` 会因 `TargetMethod()` 返回 null 抛 `HarmonyException`，中断整批补丁（DS 1.7.8 踩过）。
3. **图标只用 `ItemRegistry.TryGetCustomInfo(id).Icon`**，不要自己维护 id→图标表；CCL 已保存图标。
4. **条件修正只对 `CustomItemInfo` 生效**：普通 `ItemInfo` 的 `ProducedCondition` 必须保持 EMI 原逻辑，否则会改变原版物品行为。
5. **目录重建加 `Priority.Last`**：CCL 与 EMI 都在 `Recipes.SetUpRecipes` 的 Postfix 且同优先级，顺序取决加载次序；不排在最后就可能索引不到 CCL 配方。
6. **保持配置键稳定**：`Enabled` / `DebugLog` 是已发布身份。

## 验证清单

- [ ] 装 CCL 物品模组（DS / ET / 龙域武库任一）后，EMI 图鉴图标正常、合成树能展开配方；
- [ ] 不装 CCL 时插件加载无报错、无副作用；
- [ ] 不装 EMI 时静默跳过，日志无异常；
- [ ] 反复进出世界不重复挂载（`_installed` 守卫）；
- [ ] 原版物品的 EMI 行为无变化（条件修正只命中 `CustomItemInfo`）。

## 已知边界

- EMI 若改动 `ResourceIconProvider` / `ItemConditionRules` 的成员名，兼容会静默失效，需要跟进；
- 纯客户端渲染，不涉及网络协议；联机未单独验收。