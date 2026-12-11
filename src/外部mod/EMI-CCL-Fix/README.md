# EMI-CCL-Fix

让 [EMI](https://github.com/Exmeow/EMI_for_CU) 正确显示 **CCL（CUCoreLib）自定义物品**的图标与合成路径。

独立外部模组，只依赖 CUCoreLib（软依赖），不需要安装 ET / DS / 龙域武库中的任何一个。

## 解决什么问题

装了大量 CCL 物品模组后，EMI 里会出现两种异常：

| 现象 | 原因 |
| --- | --- |
| 图鉴里 CCL 物品显示**深灰方块** | EMI 用 `Resources.Load<GameObject>(id)` 取图标，而 CCL 物品是运行时创建的，没有 Resources 预制体 |
| 合成树里 CCL 物品显示**「无生产配方」** | EMI 的 `ProducedCondition` 把所有 `LiquidItemInfo` 当液体容器处理，而 CCL 的 `CustomItemInfo` 正继承自它；非液体物品被算成「产出条件 0」，再叠加 `destroyAtZeroCondition = true` 就永远判定不兼容 |

## 做法

三个补丁，全部延迟挂载（EMI 可能比本模组晚加载）：

| 目标 | 类型 | 作用 |
| --- | --- | --- |
| `EMI.ResourceIconProvider.Get` | Postfix | 用 CCL 的 `CustomItemInfo.Icon` 替换图标与颜色 |
| `EMI.ItemConditionRules.ProducedCondition` | Postfix | 仅对 `CustomItemInfo` 且 `capacity <= 0`（固体物品）返回配方声明的 `resultCondition`；真正的液体容器保持 EMI 原逻辑 |
| `Recipes.SetUpRecipes` | Postfix（`Priority.Last`） | CCL 与 EMI 在同处（同优先级）注入/重建，本补丁在其后再触发一次 EMI 目录重建，保证索引里含 CCL 配方；每次进入世界都会重建 |

`Tick()` 每 5 秒重试挂载（上限 10 分钟，覆盖加载顺序差异）；EMI 缺失时静默跳过，不产生任何副作用。两个 Postfix 内部都会检查 `Enabled`，关闭开关后立即回落到 EMI 原生行为；切换开关还会清空 EMI 的图标缓存并重建索引，无需重启。

### 为什么只修固体物品

EMI 的 `ProducedCondition` 对「液体容器」按内容物比例算产出条件，这对真正的液体容器是正确的。CCL 的 `CustomItemInfo` 继承自 `LiquidItemInfo`，因此需要用 `capacity` 区分：

| 物品 | `capacity` | 处理 |
| --- | --- | --- |
| DS 折叠箱、子弹带等固体 CCL 物品 | `0`（未设置） | 修正为 `resultCondition`，修掉「无生产配方」 |
| EnhancedTools `liquidcentrifugev2` 等液体容器 | `1600` 等 | 保持 EMI 原逻辑，避免误判为无条件可生产 |

## 配置

DDEN 配置页（段 `EMI-CCL-Fix`），中英双语：

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `Enabled` | true | 启用/关闭兼容，切换即时生效（会刷新 EMI 图标缓存） |
| `DebugLog` | false | 输出挂载与条件修正日志 |

未安装 DDEN 时配置项仍写在 BepInEx 配置文件中，只是没有管理器界面。

## 构建

```powershell
dotnet build src/外部mod/EMI-CCL-Fix/source/EMI-CCL-Fix.csproj -c Release -p:GameDir="<游戏目录>"
# 直接部署：
... -p:DeployOnBuild=true
```

## 兼容性

- **软依赖 CUCoreLib**：没装 CCL 时本模组不做任何事；
- **不依赖 EMI 版本内部之外的东西**：只碰 EMI 的三个成员，若 EMI 改名则对应补丁静默失效（不影响游戏与其它模组）；
- 与 DDEN / ET / DS / 龙域武库无冲突（纯读取 CCL 数据）。

## 已验证 / 未验证

- ✅ 编译：Release 0 警告 0 错误（v1.0.1）；
- ✅ 静态验证：反编译确认开关判断、`capacity` 判据、有限重试、反射缓存均已编入；
- ✅ 单机（v1.0.0 实测）：CCL 物品图标正常、合成树可展开配方（DS / ET / 龙域武库物品均验证）；
- ⚠️ **v1.0.1 的行为变化尚未游戏实测**：开关双向切换、液体容器不被误伤、二次进入世界后重建，三项需要在游戏内确认；
- ⚠️ 联机：未单独验收（纯客户端渲染，不涉及网络协议）；
- ⚠️ EMI 未来版本若改动 `ResourceIconProvider` / `ItemConditionRules` 成员名，兼容会失效，需要跟进。