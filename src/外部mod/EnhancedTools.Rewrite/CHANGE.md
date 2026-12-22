## 2026-12-06 · 移除内置 EMI 兼容

- 已抽出为独立模组 `EMI-CCL-Fix`（覆盖所有 CCL 物品），本模组不再内置 `EmiCompat.cs`。
- 之前一节的实现细节保留在下方，供排查参考（代码已移除）。


- 新增 `Source/EnhancedTools/EmiCompat.cs`：与 EMI 1.1.1 的兼容层，随 `Plugin.Update` 每 0.25 秒节流调用、每 5 秒重试挂载。
- **图标**：EMI 用 `Resources.Load<GameObject>(id)` 取图标，CCL 自定义物品没有 Resources 预制体，图鉴里显示深灰占位。现对 EMI 的 `ResourceIconProvider.Get` 打 Postfix，用 CCL 的 `CustomItemInfo.Icon` 替换（通过 `ItemRegistry.TryGetCustomInfo` 查询，不维护额外映射表）。
- **合成树“无生产配方”**：EMI 的 `ItemConditionRules.ProducedCondition` 把所有 `LiquidItemInfo` 当液体容器，而 CCL 的 `CustomItemInfo` 正继承自它，于是非液体物品被算成“产出条件 0”；再叠加 `destroyAtZeroCondition = true` 就永远判定不兼容，合成树显示“无生产配方”。现对 `ProducedCondition` 打 Postfix，`itemInfo is CustomItemInfo` 时用配方声明的 `resultCondition` 覆盖。
- **挂载时机**：EMI 比本模组晚加载，不能写进 `PatchAll`（`TargetMethod()` 返回 null 会抛 `HarmonyException` 中断整批补丁）。改为独立 `Harmony(ModGUID + ".emi")` 延迟挂载；EMI 缺失时静默跳过。
- 未修改任何既有配方、物品或存档字段；两种构建产物（standard / single）逻辑一致。

实测边界：Release 编译通过（0 错误）。图标与合成树的实际显示需在装有 EMI 1.1.1 的游戏中验收；EMI 版本变化后 `ResourceIconProvider` / `ItemConditionRules` 的成员名可能变化，届时图标或条件修正会静默失效（不影响 ET 本身）。
## 历史 · EMI 兼容（图标 + 合成树，已迁出）

- 曾新增 `Source/EnhancedTools/EmiCompat.cs`，Postfix EMI 的 `ResourceIconProvider.Get` 与 `ItemConditionRules.ProducedCondition`，并在 `Recipes.SetUpRecipes`（Priority.Last）触发 EMI 目录重建。
- 该实现为通用 CCL 兼容，已整体迁入独立模组 `EMI-CCL-Fix`；本模组不再包含相关代码。
## 2026-12-22 · v1.0.3：材料袋标签对齐原版、设计图加 material 标签

- 核对游戏 1.1.0 `resources.assets` 的原版 `materialpouch` 预制体：`Container.tagRestriction` 为 `material` + `bullet`（1.1.0 只是自动拾取跳过 `bullet`，手动放入仍可）。1.0.2 把 ETR 三个升级材料袋限制成仅 `material` 导致弹壳、小电池放不进去，本版更正。
- `Source/EnhancedTools/CustomItems.cs`：`improvedmaterialpouch`、`materialpouchadvanced`、`militarymaterialpouch` 的 `TagRestriction` 改为 `{ "material", "bullet" }`；`schematic` 的 `tags` 由 `cangetwet` 改为 `cangetwet,material`（设计图可放进材料袋）。物品 id / 名称 / 描述 / 配方 / 数值及其它容器限制未改。
- `Checks/original-contract.json`：`schematic` 的标签基线同步为 `cangetwet,material`。
- 版本 1.0.3：`Source/EnhancedTools/Plugin.cs`（BepInPlugin、ModVersion）、`Source/Properties/AssemblyInfo.cs`（1.0.3.0 / 1.0.3+fixed-recipe-slots）、`Source/Template/MyPluginInfo.cs`。
- 验证：`build.sh all` 通过（24,744 项配方断言、65 项激活检查；标准版与单文件版 0 警告 0 错误；Verify / VerifyDden / VerifySingleFile 均 PASS）；反编译产物核对三处 `TagRestriction = new string[2] { "material", "bullet" }` 与 `schematic.tags = "cangetwet,material"`。未启动游戏，尚未实机。
