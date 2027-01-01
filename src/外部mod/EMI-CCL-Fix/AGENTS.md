# EMI-CCL-Fix — 协作者说明

独立外部模组，L1 接入（不引用 `DDEN.Shared`，配置走反射约定）。

## 硬规则

1. **只碰 EMI 与 CCL 的公开/私有成员，不改游戏与 EMI 的其它行为**；三条补丁的目标与方法名必须集中在此目录内可查。
2. **补丁必须延迟挂载**：EMI 可能比本模组晚加载，写进 `PatchAll` 会因 `TargetMethod()` 返回 null 抛 `HarmonyException`，中断整批补丁（DS 1.7.8 踩过）。
3. **图标只用 `ItemRegistry.TryGetCustomInfo(id).Icon`**，不要自己维护 id→图标表；CCL 已保存图标。
4. **条件修正只对 `CustomItemInfo` 且 `capacity <= 0` 生效**：普通 `ItemInfo` 与真正的液体容器（`capacity > 0`，如 ET 的 `liquidcentrifugev2`）必须保持 EMI 原逻辑，否则会把液体容器误判为无条件可生产。
5. **目录重建加 `Priority.Last`，且每次 `SetUpRecipes` 都要重建**：CCL 与 EMI 都在 `Recipes.SetUpRecipes` 的 Postfix 且同优先级，顺序取决加载次序；不要用一次性标志锁死，二次进入世界会重新触发。重建后还要调用 EMI 的 `CraftingTreeHud.Active.HandleRecipesRebuilt()`（反射）刷新已经建好的图鉴/合成树，只重建索引界面会留着旧模型。
6. **保持配置键稳定**：`Enabled` / `DebugLog` 是已发布身份。
7. **开关必须双向即时生效**：补丁内要检查 `IsOn`；`Enabled.SettingChanged` 需清 EMI 图标缓存（`ResourceIconProvider.Clear`）、重建索引并调用 `HandleRecipesRebuilt()` 重绘已经打开的界面，否则改开关界面不刷新。
8. **不要因首次看不到 EMI 就停止重试**：本模组 GUID（`com…`）排在 EMI（`exmeow…`）之前，首次 Tick 必然找不到 EMI。
9. **CCL 是软依赖，挂载前必须确认 CCL API 可用**：`CclAvailable()` 反射校验 `CustomItemInfo.Icon/ID/capacity` 与 `ItemRegistry.TryGetCustomInfo(string, out CustomItemInfo)`。没装 CCL 或版本不匹配时不要挂载引用 CCL 类型的 Postfix——方法 JIT 会抛 `FileNotFoundException`，把 EMI 原生的图标/配方判断一起打断。`Recipes.SetUpRecipes` 的目录重建补丁本身不引用 CCL 类型，可以常驻。

## 验证清单

- [ ] 装 CCL 物品模组（DS / ET / 龙域武库任一）后，EMI 图鉴图标正常、合成树能展开配方；
- [ ] **关闭 `Enabled` 后图标回到深灰、合成树回到「无生产配方」；重新开启后立即恢复**（验证开关双向）；**已经打开的图鉴/合成树也要立刻重绘**，不是只对重新打开的界面生效；
- [ ] **ET 的 `liquidcentrifugev2`（液体容器，`capacity = 1600`）合成树行为与单独装 EMI 时一致**（验证没有误伤液体容器）；
- [ ] **只装 EMI、不装 CCL**：插件加载无异常，EMI 的图标/合成树保持原生行为，日志无 `FileNotFoundException`；
- [ ] 固体 CCL 物品的 `defaultContents` 非空（EMI 会算出 `+Infinity`）时，仍按 `resultCondition` 判定；
- [ ] 液体资源的液滴图标不被同 id 的自定义物品图标覆盖；
- [ ] 二次进入世界后 CCL 配方仍在（验证每次 `SetUpRecipes` 都重建）；
- [ ] 不装 EMI 时会在 10 分钟后停止重试，日志有一行说明；
- [ ] 反复进出世界不重复挂载（`_iconHooked` / `_conditionHooked` 守卫）；
- [ ] `DebugLog` 关闭时，真实异常仍会留一条警告（每类一次）；
- [ ] 原版物品的 EMI 行为无变化。

## 已知边界

- EMI 若改动 `ResourceIconProvider` / `ItemConditionRules` 的成员名，兼容会静默失效，需要跟进；
- 纯客户端渲染，不涉及网络协议；联机未单独验收。
