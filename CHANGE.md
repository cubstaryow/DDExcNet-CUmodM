## 2026-12-19 · CUCharacterLib 与 ExText 入库、API 文档

- 将 `decomp/CUCharacterLib` 迁入 `src/外部mod/CUCharacterLib/`（版本 0.1.4、GUID `net.cucharacterlib` 不变），加入 `CUmod.slnx` 的 `/src/外部mod/` 与 `src/AGENTS.md` 目录表，并补充 `README.md` / `AGENTS.md`；不进入 `DDExcNet.slnf` / `DDEN.Build.slnf` 默认构建，也不随 DDEN 套件发布。`ExText` 仅为测试夹具，保留在本地 `decomp/ExText`，不纳入 src/解决方案/仓库。
- 新增 [CUCharacterLib API 文档](docs/cucharacterlib-api.md)：注册 API、数据模型、图鉴 UI、配置与 DDEN L1 桥、运行时/存档/联机行为、限制与构建说明；`docs/README.md` 与 `docs/character-lib-plan.md` 已登记入口。
- 验证：`CUCharacterLib` 从新位置 Release 构建 0 警告 0 错误；`dotnet build CUmod.slnx -c Release` 全解决方案构建成功（0 警告 0 错误）；新文档相对链接检查无缺失。未启动游戏、未重新部署游戏目录（游戏内继续使用已部署的 0.1.4 构建）。

## 2026-12-19 · 自建角色库可行性调研（仅文档）

- 新增 [自建角色库 CUCharacterLib 调研与架构方案](docs/character-lib-plan.md)：比较生态内已有通用库/物种框架（CUCoreLib、ScavLib、ScavSetLib、GSR 通用框架、Gunsaw Genetics、Sawian Constructor、CasUnkGetSomePersonality 等），记录“模板物种 + 身份叠加”架构、公开 API 草案、选角 UI 三方案、联机边界、CCL 依赖与存档风险、MVP 里程碑与待龙主拍板项。
- 仅在 `docs/` 增补文档并更新索引；未改源码、未构建、未启动游戏、未部署。

## 2026-12-19 · 自定义角色可行性调研（仅文档）

- 新增 [自定义角色（第四角色）方案](docs/custom-character-plan.md)：核对游戏本体、Together 5.5.9、CUCoreLib 1.2.1、LoongNova 与 SkinSyncMod 的角色路径，结论为无现成角色注册接口、可用 Harmony 补丁实现；记录路线 A（原生第四角色）、路线 B（皮肤式复用）、联机适配清单、存档降级设计与未实测项。
- 仅在 `docs/` 增补文档并更新索引；未改源码、未构建、未启动游戏、未部署。

## 2026-12-18 · 套件整理：文档校准、离线检查与本地化校对

- **文档**：`README.md` 重排为 DDExcNet 套件主页，各组件平权介绍；`docs/README.md` 修正索引与死链；新增根 `AGENTS.md` 简短入口；`docs/workflow.md` 按现行套件发布流程重写（`DDExcNet.slnf` 8 项、`DDEN.Build.slnf` 14 项、`package-suite.ps1 -Version`，旧 `release.ps1` 不再作为套件流程）；`docs/features.md` 去掉历史版本流水与重复示例，修正当前组件范围；`docs/development.md` 改为全量离线检查清单（CoreCLR 与 Windows .NET Framework 分开）并更新目录／构建说明；`docs/component-versions.md`、`docs/perf-tracker.md`、`docs/release-page.md`、`docs/localization-plan.md` 修正过时表述；`docs/description-audit.md` 标注为历史记录。
- **离线测试与死代码**：删除 `tools/CoordinationTests`（仅 bin/obj 残留）、`tools/InventoryRetryTests`（已移除客机背包同步重试补丁的孤儿夹具）、`tools/DamageRepairTests`（仅检查已无生产调用的队列／身份索引辅助类型），并连同删除已无任何引用的 `src/DDEN.MPfix/FrameWorkQueue.cs` 与 `NetworkObjectIndex.cs`。其余 34 个检查／工具经核对保留；`LoongNovaExoTests`、`LoongNovaFluidCheck` 与各 netfx 夹具补进文档入口。
- **本地化**：管理器 `config.scope`／`desc.Language` 修正语言范围说明，英文统一 Shared component 与 DDArsenal；MPfix 健康原因接入本地化、`seed-only` 标签改为「仅首次与变化时跟随」、电池协同状态提示支持英文、性能备注改为「按核对间隔检查」；LoongNova 修正作业僚机配方材料／「未满的水罐」／空投舱命名／龙源心量卡英文名（Dragonheart Energy Card）与多处中英术语，清理未引用键；PerfTracker 清理 8 条旧键并改「清空重启」英文为 `Clear & restart`；Enhanced 补译「切换后等待几秒再比较」并清理旧键；Support／reducer 清理旧键；ExText 补「无效角色存档路径」；关于页中英文加入幼龙云语气彩蛋。
- **验证**：`DDExcNet.slnf`、`DDEN.Build.slnf` Release 构建均 0 警告 0 错误；离线检查通过：`ManagerLocalizationTests` 1479、`ManagerPolicyTests` 75、`MPfixSafetyTests` 292、`LoongNovaTests` 347105、`PerfTrackerTests` 165570、`PerfEnhancerTests` 421、`RuntimeReadinessTests` 44、`TemplateRecoveryTests` 16。未运行游戏、未部署、未打包、未推送。

## 2026-12-18 · 套件 1.10.1 发布：问题修复与兼容性强化

- **版本**：管理器 2.1.5、Shared 2.0.5、MPfix 1.9.5、LoongNova 1.2.8、SaveEditor 2.0.3-beta、ModLoader 0.1.4-alpha、Support / SteamBridge 0.1.10-alpha、Isolation 0.1.2-alpha、ModManager 1.0.2；ServerManager 1.0.3-beta、性能跟踪器 2.3.3 / 增强 0.2.3-alpha、UnitListMgr 1.0.0-beta、reducer 0.4.1-alpha 未改动。管理器 `ModuleVersionCatalog`、各 csproj / `BepInPlugin` 与离线检查断言同步更新。
- **MPfix 新增 MP 自定义电池兼容（CustomBatteryCompat）**：固定开启、不可关闭；`CustomBatteryCodec.cs` / `CustomBatterySyncFix.cs` 把任意模组的自定义电池映射到保留字节槽位并恢复电池信息，检测到其他模组提供同类兼容时自动协同或让位。包含配置展示锁定与状态提示。
- **管理器关于页**：`HiddenFromAbout` 统一过滤旧名 `morethreadonmp` 与独立发布的医疗面板再着色器 `medicalpanelreshader`，行数与滚动高度计算同步。
- **龙域武库（v1.10.0 之后累计）**：新增通用作业僚机（照明、自动拾取与废料合并、哨兵模式、货舱）及配方；医疗安瓿新增多类龙原液配方，治疗与后效加入骨折愈合；龙翼腰带、战术护目镜支持穿戴栏角标／中键切换模式；龙翼腰带、微空间补给箱等修复；存档机制迁移到 CUCoreLib 接口（`MultiSlotSaveCompat.cs` / `MultiSlotSaveRules.cs`）；`RelicFacility` 梯子联机同步、`PulseVisual` 僚机射击特效。
- **专服 / Steam 转接 / 隔离 / ModLoader**：Support 适配 QoL 1.1.9 契约兼容与 Together `UsesSlotLayout`，不再按 MP 构建白名单直接拒绝；SteamBridge 构造函数不再直接拒绝未核对 MP，校验改在使用处；Isolation 放宽 Unity 引擎版本判定；ModLoader 兼容 BepInEx 5.4.23.5 与 5.4.23.6。
- **存档编辑器 / 模组管理器**：存档编辑器列出多人存档包内扁平 `.sv` 玩家快照（`SaveCodec.cs` 同步）；ModManager 1.0.2 改进压缩包安装与导入导出预览，替换旧版时清理旧路径重复文件，DDEN 整包导出替换原有启用模组集合。
- **文档与打包**：同步 README、docs/release-page.md、component-versions.md、development.md、features.md；恢复并更新 docs/release/INSTALL.md（package-suite.ps1 作为专服包 README）。产物：`dist/DDEN-Suite-v1.10.1.zip`、`DDEN-Perf-v1.10.1.zip`、`DDEN-ServerManager-v1.10.1.zip`、`DDEN.ModManager-v1.0.2.exe`、`DDEN-Suite-v1.10.1-Nexus.zip`、`DDEN-LoongNova-v1.10.1-Nexus.zip`，清单 `dist/MANIFEST-v1.10.1.txt`，发布说明 `dist/RELEASE-v1.10.1.md`。
- **验证（2026-12-18）**：`DDExcNet.slnf` Release 构建 0 警告 0 错误；ModLoader、ServerManager 及依赖、ModManager 单文件发布均成功。离线检查通过：ManagerLocalizationTests 1537、ManagerPolicyTests 75、MPfixSafetyTests 292、EditorTests 542、LoongNovaTests 347126、ModManagerTests 91、ModInterceptionTests 221（netfx）、ServerSupportTests 52（netfx）、QolContractCheck 15/15、HostAuthorityTests 40、DamageRepairTests 11647、PerfTrackerTests 165570、PerfEnhancerTests 421、UnitListTests 411、RuntimeReadinessTests 44。`SteamBridgeTests` 仍卡在本地回环 `bounded loopback completion`（环境问题，与本次改动无关）。发布包内 DLL 与 Release 构建逐字节一致，SHA256 与清单一致。未启动游戏，真实联机与界面表现待实机验收。

## 2026-12-14 · 材料收纳箱 v1 数值调整与改名

- `dden.loongnova.material-storage-crate` 改名「龙域武库-材料收纳箱v1」（EN `DDArsenal-Material Storage Crate v1`），贴图沿用工作区新增的 `material-storage-crate.png`（22×18，与旧图同尺寸，加载参数不变）。
- 数值：配方智力需求 INT 18 → **14**；容量 20u → **24u**（`MaterialCrateCapacity`）；减重率 20% → **50%**（`EncumbranceReduction = 0.5`，原 0.2）；单件上限改为 **2u**（`MaterialCrateMaxItemWeight`）；新增穿戴防护 **10%**（`wearableArmor = 0.1`，参考 ETR `militarymaterialpouch` 的 `wearableArmor` 字段）。重量 2u、12 小时腐坏、穿戴栏位 `thighback`/`ThighB` 不变。
- 刷新：保持 `DropPool.None`、`WorldSpawnPerChunk = 0`、`untradeable = true`，且未加入任何补给箱/掉落池，仅可合成获取。
- 文案：`materialCrateCard` 与 `materialCrateRecipe`（中英）同步为新数值与 INT 14。
- 验证：Release 构建 0 警告 0 错误；`LoongNovaTests` **PASS 346206**。已部署（SHA256 前缀 `7099DC0E`），dist 同步更新 `dist/LoongNova-v1.2.5-20261214/` 与 `dist/DDEN-LoongNova-v1.2.5-20261214.zip`。游戏内数值/防护/贴图表现待实机确认。

## 2026-12-14 · 材料收纳箱改为可穿戴（对齐材料袋栏位）

- `dden.loongnova.material-storage-crate`（龙域武库-材料收纳箱）由 `wearable = false` 改为可穿戴：`desiredWearLimb = "ThighB"`、`wearSlotId = "thighback"`、`wearableVisualOffset = -5`，与原版材料袋 `materialpouch` 的穿戴栏位与视觉偏移一致；CCL 会按 `wearable=true` 自动挂 `Wearable` 组件，未设 `WornSprite` 时穿戴上使用物品图标。
- 验证：Release 构建 0 警告 0 错误；`LoongNovaTests` 全量 **PASS 346206**。已部署（SHA256 前缀 `32A284AE`），dist 同步产出 `dist/LoongNova-v1.2.5-20261214/` 与 `dist/DDEN-LoongNova-v1.2.5-20261214.zip`。游戏内穿戴表现待实机确认。

## 2026-12-10 · 狙击炮三种矢量 HUD 与管理器下拉选单

- **`DDEN.Shared` / `DDExcNet.CUmodM` 真实枚举下拉选单**：新增 [DdenDropdown.cs](src/DDEN.Shared/DdenDropdown.cs) 并接入 `DdenUI.ConfigRow` / `DrawTooltip`，为所有 Enum 与 `AcceptableValueList` 配置项提供不裁剪浮动下拉菜单（支持键盘 `Esc` 先关下拉再关面板、中英双语描述分离）。
- **`DDEN.LoongNova` 蓄能狙击炮三种矢量 HUD**（配置 `HUD/CannonHudStyle`，默认 **A · 精密工业导轨仪**）：
  - **A · 精密工业导轨仪（`RailGauge`）**：左侧「膛内 + 备弹」双联切角弹槽 + 纯矢量 7 弹种/空壳图标，右侧 24 格蓄力光栅（`0.7s` / `1.0s` 刻度、实时游标、纯矢量倍率格与功能弹恒定样式）。
  - **B · 准星伴随双弧仪（`ReticleArc`）**：跟随鼠标准星的左右对称收束双弧、动态 4 向准星与微距双弹壳轮廓指示（主菜单/UI 悬停时自动隐藏）。
  - **C · 龙域棱晶核心翼（`HexCore`）**：六边形主膛核 + 右上备弹副六边形 + 对称展开能量翼（超过 `1.0s` 点亮二次增幅翼、满蓄外扩脉冲六边环）。

## 2026-12-10 · Together 5.5.8 兼容核对与龙域武库多存档位保存修复

- **Together 5.5.8 兼容核对与标记更新**：核对 `CasualtiesMP 5.5.8.0`（MVID `a7ff0e26-0642-4ca2-92d6-660abe5130ce`）与随附 `LiteEntitySystem 1.2.2.0`（MVID `c220114e-f2e2-485b-b00b-aec422ac9195`）及 `CUCoreLib 1.2.0.0`、`QoL Unknown 1.1.6`。
  - `DDEN.Shared.DdenGate.ExpectedMp` 更新为 `5.5.8`，`AcceptsMpVersion` 放行 `5.5.5 / 5.5.6 / 5.5.8`；`DDExcNet.CUmodM` 配置说明同步。
  - `DDEN.SteamBridge.MpAdapter.ReviewedBuild` 与 `DDEN.ServerManager.Support` 补充 Together 5.5.8 MVID、`LiteEntitySystem 1.2.2.0` `DedicatedLesOrder` 守卫支持，以及中英文支持文本。
  - `PerfEnhancerTests` 更新 5.5.8 缺失 `HeaterMultiplayerRewrite.Tick` 与 `ChunkSleep.Tick / EnsureRenderers / WakeFreshChunks` 槽位及 10 个对端诊断目标的 IL `CodeSize` 校验；`MPfixSafetyTests` 与 `SteamBridgeTests` 同步适配 5.5.8 与 QoL 1.1.6。
- **修复 `DDEN.LoongNova` 龙源心量卡等物品数据在 Together 5.5.8 多存档位保存时丢失**：
  - 新增 `Integration/MultiSlotSaveRules.cs` 与 `Integration/MultiSlotSaveCompat.cs`，通过软反射修补 `CUCoreLib.Networking.MultiplayerBridge.GetKrokMpSaveScope` 对 Together 5.5.8 `mp_host_save`（HostTransfer）、`mp_debug_save/<DebugMapName>`、`PinFolder` 及主机单机镜像目录的识别，避免 `SaveCoordinator` 判定为 `Unsupported` 而跳过 `IItemSaveProvider` 读写。
  - 适配 QoL 1.1.6 的 `MultiplayerSaveBundle.GetLiveMpSavePath`（跟随 `SessionSaveFolder` / `mpsavefolder`）、`SaveHostBundle`（将主机个人 `save.sv` 的 `CUCoreLib.items/body/limbs` 合并入槽位根 `save.sv`）与 `CuCoreLibTransitionCompat.CaptureBodyState/RestoreBodyState`（在客机多槽位快照中也读写 `CUCoreLib.items`）。
  - 验证：Release 编译 0 错误 0 警告，重点离线合同与单元测试通过；真实游戏内 Together 5.5.8 多存档位往返尚待实机验收。

## 2026-12-06 · 核对 CUCoreLib 1.2（CCL 更新）→ 兼容

- 目标：本机新装的 `CUCoreLib.dll` **1.2.0.0**，MVID `2aca967c-4e2a-4021-851f-08956ef2062e`，1,332,224 B（旧版 1.1.0.0 / `1afc0720-3c12-4604-87cd-a913865c58b9` / 1,222,144 B 存档于 `artifacts/together-version-compare/5.5.5/`）。
- 方法一（编译期）：新增 `tools/ApiSurfaceDump` 导出 public API 快照，1.1 = 1104 项、1.2 = 1414 项。逐项 diff 只有 **1 项消失**：`CUCoreLib.Data.CustomLiquidTileInfo.Texture : String`（1.2 改为 `HighResImage : Texture2D`）；新增 311 项。全仓搜索 `CustomLiquidTileInfo／VisualSprite／HighResImage` **零引用**，该破坏项不影响 DDEN、也不影响冻结中的外部模组。
- 方法二（运行期反射面）：DDEN 通过反射用到的类型与成员在 1.2 元数据里全部仍在 —— `Registries.ItemRegistry`、`Registries.ConsoleCommandRegistry.Register`、`Helpers.CustomInstantiate`（`GetOrCreateTemplate` 等）、`Networking.MultiplayerBridge`（`RegisterClientHandler／RegisterServerHandler／Broadcast／SendToServer／RequestServer` 签名不变）、`Networking.MultiplayerApi`、`Networking.MultiplayerSyncRegistry`、`Patches.ItemRegistryPatches.ApplyCustomItemRuntime`、`Patches.KrokMpCompatibilityPatches／QoLUnknownCompatibilityPatches`。
- 方法三（真编译）：12 个项目以**本机 1.2 的 dll 为编译输入**全部 Release 0 错误、0 警告 —— Shared、管理器、MPfix、物品工具、存档工具、龙域武库、跟踪器、跟踪器增强、减速器、ModLoader、SteamBridge、专服 Support。
- 离线检查：`RuntimeReadinessTests` PASS 44、`UnitListTests` PASS 411、`LoongNovaTests` PASS 347,480、`MPfixSafetyTests` PASS 102、`ManagerLocalizationTests` PASS 1,501、`ManagerPolicyTests` PASS 75、`HostAuthorityTests` PASS 40、`DamageRepairTests` PASS 11,647、`DedicatedLesTests`（netfx）PASS。
- 唯一未过：`SteamBridgeTests` 卡在本地回环 `bounded loopback completion`（LiteNetLib UDP 回环，5 秒内没连上），与 CCL 无关，属网络／环境问题，记在这里待复测。
- 文档同步：`docs/cucorelib-api.md` 增加 1.2 核对结论与 diff 明细；`docs/development.md` 核对目标改为 Together 5.5.6 + CUCoreLib 1.2；`docs/release-page.md` 前置改为 CUCoreLib 1.2（1.1 兼容）。未启动游戏，联机实测仍待验收。
## 2026-12-06 · 龙域武库独立制作分栏（CCL 1.2 CraftingTabRegistry）

- 接入 CCL 1.2 的 `CraftingTabRegistry.Register(string id, Sprite icon, string displayName, string description)`：新增 `Content/CraftingTabRegistration.cs`，用 `dden.loongnova` 这个 id 注册一个分栏，名称/描述取 `module`（龙域武库／DDArsenal）与 `summary`，图标复用 `dragon_cloud.png`；返回值就是 `Recipes.RecipeCategory`（自定义分类从 5 起，排在原版 5 类之后）。
- 所有龙域配方统一归入该分栏：`AddRecipe` 默认分类改为 `CraftingTab`；`ArsenalRecipes.Create()` 与 `BalancedRecipes.Create()` 在注册前统一覆写 `recipe.category`；熔炼炉的 `SmelterRegistration` 也改用同一分类。原先 `(Recipes.RecipeCategory)1/2` 的强回复用不再影响分栏归属。
- 兼容与回退：通过反射查找 `CUCoreLib.Registries.CraftingTabRegistry`，旧版 CCL 或注册失败时 `CraftingTab` 保持原版“工具”分类（配方仍可见，只是不分栏），并在日志留一条 warning；CCL 的 `categoryTab` 字段会按 id 同步配方分类，跨端一致。
- 验证：Release 构建 0 警告 0 错误；`LoongNovaTests` 全量 **PASS 347492**。已部署（SHA256 前缀 `B9A89BF6`）。游戏内标签条渲染与点击切换待实机确认。

## 2026-12-06 · 结构生成跳过结局实验室；哔哔机补句

- 遗留设施/中继站的**自动生成跳过结局实验室层**：原版在 `biomeDepth == 11` 生成 `Special/EndLab`（`WorldGeneration` 的同层分支），`RelicFacility` 现在在该层不 Claim、不生成（`EndLabDepth = 11`，`Update` 与 `GenerateLayer` 各一道判断）；手动命令 `dden-maintenance [种子]` 不受影响，仍可在任何层手动放置。
- 哔哔机指令列表追加 4 条：`...使用.扳手.敲死长老...`、`...保持镇静.吾在看着汝...`、`...向前走.切莫回头...`、`...指令加护...`，列表共 18 条（内嵌 `Locales/beeper-lines.txt`，外部 `LoongNova-BeeperLines.txt` 仍可覆盖）。
- 验证：Release 构建 0 警告 0 错误；`LoongNovaTests` 全量 **PASS 347480**。已部署（SHA256 前缀 `2A3D2C5D`），游戏内需实机确认第 11 层不再出现自动设施。

## 2026-12-05 · 魔法哔哔机文本重做（幼龙云语气 + 动态列表）

- 删除全部与“嘉豪”相关的显示文本：`jiahaoLine0/3/4/5/8/12` 等 15 条旧指令从中英文本表移除，控制台与物品描述里本就没有嘉豪字样，无需处理；代码标识符（`Jiahao*` 类名、物品代号）保留，不显示给玩家。
- 开机序列固定三条、不走列表：`jiahaoBoot0 = ...SYSTEM INIT...`、`jiahaoBoot1 = ...READY...`、`jiahaoBoot2 = ...CLEAR...`（中英同文），每次穿戴按此顺序播种，之后每 12 秒一条。
- 随机指令改为**动态读取列表文件**：内嵌 `Locales/beeper-lines.txt`（14 条幼龙云语气句子），可用 `BepInEx/plugins/DDEN/LoongNova-BeeperLines.txt` 覆盖（每行一句，`#`/`//` 开头为注释），每 5 秒比对文件时间，改完几秒内生效；列表为空时回退内置三条。随机仍避免与上一句重复，间隔 45–75 秒，停机后只播开机序列。
- 代码侧：`JiahaoPrescripts` 改为纯索引数学（`BootCount=3`、`Count(lines)`、`BootKey(line)`、`RandomLine(previous, lines, choose)`），新增 `nova/BeeperLines.cs` 负责磁盘/内嵌读取与缓存；`JiahaoOutfit` 按行号解析文本（开机走本地化键、其余走列表），联机广播仍只传行号。
- 验证：Release 构建 0 警告 0 错误；`LoongNovaTests` 全量 **PASS 347480**（`JiahaoChecks` 的随机/边界断言已按新签名更新）。
- **未部署**：构建时游戏仍在运行，DLL 被映射锁定。`dist/` 现为 v1.9.3 正式发布产物（`DDEN-*-v1.9.3*.zip`、`MANIFEST-v1.9.3.txt`），本轮未向其追加临时包。

## 2026-12-05 · 专服 Support 标记兼容 QoL 1.1.6

- 核对方式：新增 `tools/QolContractCheck`（Cecil 静态核对），对已安装 `QoL Unknown 1.1.6` 逐项检查专服 Support 反射用到的 15 个成员，**PASS 15/15**：`SaveSaveMenuPatcher.RefreshSlots／DoSaveCore／DoLoadCore`、`MultiplayerSaveBundle.StageSingleplayerSlotAsHostBundle`、`MultiplayerCompat.TryGetExpectedHostPersistentPlayerId／TeleportClientsToHostAfterDelay／TryTeleportClientsToHost／TryCaptureHostWorldgenState`、`TimerMenuPatcher.GetIGT／GetRTA`、`ModManagementSettings.CaptureLoadedMods`、`SeedManager.InputString／CurrentSeed／SeedFormatVersion`、`SaveSystemPatcher.LoadedFromMenu`。
- 方法签名同形核对：`DoSaveCore(String, Int32)`／`DoLoadCore(String, Int32)`（前缀只取 `__0`）、`StageSingleplayerSlotAsHostBundle(String, String, SaveMetadata)`、`TryGetExpectedHostPersistentPlayerId() → String`、`TryCaptureHostWorldgenState(out String) → Boolean`、`TeleportClientsToHostAfterDelay(Single)`／`TryTeleportClientsToHost()`，与现有前后缀、终结器签名一致，无需改挂钩逻辑。
- 构建身份闸门：QoL 1.1.6 的 MVID 为 `5ea3cb5d-6f49-4b39-b234-4693418f5c9d`，原代码只认 1.1.5 的 `00541570-251e-48b6-bb5f-335d505c5a9a`，会以「QoL／MP 构建未核对」停用适配。现改为白名单 `ReviewedQolBuild`（1.1.5 + 1.1.6），启用日志会打印「QoL 1.1.6 · 版本号 · MVID」；MP 侧仍是已核对的 5.5.6（MVID `bc7fb9ce-a635-410e-87b8-006459d9580a`）。
- 版本：Support 0.1.5-alpha → **0.1.6-alpha**；页面说明改为「QoL 1.1.5／1.1.6 与 MP 5.5.5／5.5.6」。
- 验证：`dotnet build` Release 0 错误；`tools/ServerSupportTests`（netfx 夹具）**PASS 35**；`tools/QolContractCheck` **PASS 15/15**；未启动游戏，专服实机保存／读档仍待验收。
## 2026-12-05 · LoongNova 动态储罐联机倒空与选槽同步修复

- 根因：Together 的倒空是「拖到倒空区 → 松手后一次性发剩余总量」，主机用 `CalculateDrain` 按整罐比例扣；客机选中的是哪一槽要等 0.35 秒去抖才发，且桥接消息与 Together 原生消息不在同一有序通道，主机按旧槽／错误槽结算；拖到一半切槽时，两个槽的累计量会一起算到后选的那槽。
- 倒空改为**携带液体 ID 的专用请求**：客机在倒空区间内记录 `WaterContainerItem.Drain` 实际扣量（按液体 id 合并，单包上限 5000mL），经 `dden.loongnova.fluid.v1` 用 `RequestServer` 发给主机并等确认（失败每秒重试）；主机只扣该 id（`CalculateDrainSingleLiquid`），再用 `SyncInfo.WriteObjectIntoPacket` 同步状态，且**不改动玩家选的槽**。主机侧在原生 `Server_DrainWaterContainer` 作用域内把 `CalculateDrain` 结果清零，避免重复扣／错扣。
- 选槽同步改用带发送者重载注册，并按 `ItemSync.CheckIfBodyReachThisItem` 鉴权（手持或可触及的地面／容器物品，与原版一致，不再只认随身物品）；空字符串表示清除选择；选择包带确认与重试，丢包后不会长期停在旧槽。倒液／喝／敷肢体／注射前仍在同一帧强制 flush 当前槽。
- 原生接收器缺失时客机**不预测倒空**（宁可不倒，也不在主机侧静默丢液），并按 2 秒间隔重试安装，规避插件加载顺序问题。
- 验证：`dotnet build` Release 0 警告 0 错误；`tools/LoongNovaFluidCheck` **PASS 14/14**（新增 `WaterContainerItem.Drain` 前后缀、`FluidDrainSync+DragScope` 前缀绑定检查，并用真实 `CasualtiesMP.dll` 反查 `Server_DrainWaterContainer` 及 `BeginNative/EndNative` 签名）；`LoongNovaTests` **PASS 347491**（新增断言：倒空按液体记录、主机只扣指定液体、主机发布状态且不改选槽、选槽走确认重试）。未启动游戏，双端实测待验收。
- 已部署：`BepInEx/plugins/DDEN/DDEN.LoongNova.dll` = `bin/Release` 产物（SHA256 前缀 `BDD56FA1`，575,488 B）；旧版 `C9654EA1` 备份为 `artifacts/deploy-backup-20261205/DDEN.LoongNova.C9654EA1.dll.bak`；`dist/LoongNova-v1.2.5-20261205/` 与 `dist/DDEN-LoongNova-v1.2.5-20261205.zip` 同步更新。游戏内与双开仍待实测。

## 2026-12-05 · 新增外部模组 DDEN.zpix

- 新增 `src/外部mod/DDEN.zpix/`：把 DDEN 管理器界面渲染为 zpix 像素字体，单 DLL 发布。
- 字体通过 AssetBundle 承载（zpix.ttf 写入 Font 资产 `m_FontData`，并补 `m_Container` 索引）；LZMA 压缩 1.59 MB 内嵌 DLL，解压后缓存复用。
- 挂载优先走 `DdenUI.SetFont`，旧版 Shared 回退反射；图集 `FilterMode.Point` 保证像素锐利，字体重建后自动重套。
- 配置页提供「启用 / 调试日志」两项，中英双语，开关即时生效且可逆（同时还原 `GUI.skin.global font`）。
- 已验证：单机字体生效、开关即时切换、英文无残留；未验证：联机、极端 UI 缩放。
## 2026-12-05 · DdenUI 字体接口

- 新增 `DdenUI.FontOverride` 属性、`SetFont(Font)` 与 `ClearFont()` 方法：外部模组可把自定义字体注入 DDEN 管理器界面。
- `Make`/`MakeField` 创建样式时自动套用当前字体，并登记到内部列表；`SetFont` 会立即刷新已创建的全部样式。
- 纯新增成员，现有依赖 DDEN.Shared 的插件无需重新编译。
- 配套发布外部模组 `DDEN.zpix`（像素字体 zpix 注入，AssetBundle 载体，单 DLL）。
## 2026-12-04 · LoongNova 多槽流体容器

- 新增 `dden.loongnova.fluid-carrier`（LN-多槽流体罐）：共享 3000mL 总容量、最多 5 种液体并列存放。槽位直接用原版 `WaterContainerItem.stack` 的每条 `LiquidStack` 表示，因此**“全部槽位参与合成”是原版行为**——`RecipeItem.GetMatchingItem/UseItem` 本来就逐条匹配、逐条扣减，且液体容器不进 `Recipe.GetItemsForRecipe` 的排他表，同一条配方可由同一个容器同时供多种液体。
- 拖动容器时滚动鼠标滚轮切换选中槽位，提示复用原版 `PlayerCamera.radialText`。依据：Assembly-CSharp 里没有 `mouseScrollDelta`/`IScrollHandler`/`OnScroll`，滚轮空闲；无 `InputSystem` 程序集，走旧版 `Input`；悬停信号由 `PlayerCamera.HandleWhileDragging` 写入 `InvButton.hovered`。指针落在 `ScrollRect`（合成面板）时让路，不抢列表滚动。
- 定向转移：`Body.CombineLiquids` 前缀在源容器为本物品且有选中槽时，改用原版已有的 `CalculateDrainSingleLiquid` 只扣该槽，目标槽位满时拒绝而不是吞掉液体；拖动快倒（expanddesc）走同一路径。饮用/抹肢体/注射三处原版按比例混合扣减，改为只作用于选中槽，`Inject` 仍按原版算法补注射病与血液黏度，优先级 `Low` 以便 Together 的注射记账先跑。
- 灌入按槽位上限收：`WaterContainerItem.AddLiquid` 前缀（`Priority.First`）保留合并/追加语义，最多并存 5 条。必须抢先，是因为 Together 自带的 `KrokV5Optimization.FixLiquidWalk` 把该方法整个 prefix 成 `return false`。
- 选中槽只是运行期的一条液体 id（`ConditionalWeakTable<Item,string>`），不写存档、不注册 SaveProvider。联机时客机改槽经 `dden.loongnova.fluid.v1` 通道告知主机，主机在自己的物品副本上写入同一选中项，否则 Together 的倒液结算会让客机的“选槽倒”退化成按比例倒。
- 注册沿用 CCL：`CustomItemInfo`（`capacity` 触发 CCL 自动挂 `WaterContainerItem`，模板复用原版 `waterbottle` 以保留液体填充视觉），图标暂用原版水瓶，配方为 水壶×1 + 废料板×2 + 线缆束×1 + 锤击（INT 8），模块物品页加入条目（40→41）。中英文案与 `LoongTextCatalog` 键已补齐（含配方页文案）。
- 配方追加位置受既有硬约束：`SpatialChecks` 断言 `RegisterRecipes` 内只有 4 次建配调用且以 `RegisterSpatialRecipes` 收尾（原 18 条索引是存档身份）。因此新配方不写进 `RegisterRecipes`，改为同 owner scope 内的 `RegisterFluidRecipes()` 在其后调用，索引只追加不挤位。
- 验证：`dotnet build` Release/Debug 零警告零错误；`tools/LoongNovaFluidCheck` 用真实 `Assembly-CSharp.dll` 比对六个补丁的目标方法存在性、参数名与参数类型，Debug/Release 均 PASS 6/6；`LoongNovaTests` 全量 **PASS 347354**（含本地化键集合、占位符一致性、物品目录条目、配方索引断言）。过程中被校验挡下并修掉三处：本地化校验器写死 3 个格式参数（扩成 12 个样本参数）、新物品缺 `fluidCarrierRecipe` 键、配方插在中间导致索引挤位。
- 已部署：`BepInEx/plugins/DDEN/DDEN.LoongNova.dll` 与 Release 产物 SHA256 一致（前置备份 `artifacts/deploy-backup-20261205/DDEN.LoongNova.dll.bak`）。未启动游戏。
- 待实机验收：滚轮切槽手感与提示文案、倒出/饮用/注射的实际扣减、5 槽上限与 3000mL 条件条、与 Together 双端的选槽一致性。已知原版限制：多槽容器收不到“液体产物”回填（`RecipeResult` 要求 `stack.Count == 1`，会落到 craftingbottle）。

- 修「输入液体翻倍」：HarmonyX 的 `WritePrefixes` 是 **所有 prefix 依次执行、把返回值按 `And` 累积**，最后才决定跳过原方法，**不存在提前中断**。因此上一版把 `AddLiquid` 用 `Priority.First` 自己实现（并 `return false`）时，Together 自带的 `KrokV5Optimization.FixLiquidWalk`（同方法 prefix）仍会执行并再加一遍。现改为前后配对守卫：前缀只记「该液体是否已存在」，后缀在 `stack.Count > MaxSlots` 时回滚这次新增的那条并把返回值归零，加液动作交回原版/Together，不再双写。
- 转移滑条颜色取**选中槽液体自身的颜色**（`LiquidType.color`），不再用整罐混合液的平均色；`LiquidTransfer.Update` 后缀覆盖原版赋值。
- 物品信息新增槽位行，样式对齐原版液体行（同色域 `<color=#…>`、同 `<sprite index=21>` 液体图标、同 mL 单位）：`槽位 2/3（上限5）· 当前 生化流体 120mL`，由 `ItemHoverDescription` 后缀插入到原版重量行之前。
- 选中槽改为**随存档保留**：运行期缓存之外写进 CCL 物品自定义数据（键 `fluidSelected`，走 `cucorelib.itemRuntime`），读档后回到同一槽；客机改槽仍经 `dden.loongnova.fluid.v1` 通知主机，节流只压频率、不丢最后一次。
- 总容量改为 **5000mL**（5 槽共享）；图标改用原版水罐 `waterjug`（3000mL 大罐）贴图。自定义水罐贴图到位后放进 `src/DDEN.LoongNova/images/` 再切 `LoadSprite(...)`；内容校验会核对内嵌资源，所以未提供前不写死文件名。
- 总容量改为 **5000mL**（5 槽共享）；显示名改为「龙域武库-动态储罐」（EN `DDArsenal-Dynamic Storage Tank`），**游戏内物品 ID 保持带前缀** `dden.loongnova.fluid-carrier`，只有贴图文件名按重绘习惯去前缀：`images/fluid-carrier.png`。
- 贴图来源：用 UnityPy 从 `resources.assets` 导出原版 `waterjug`（10×15，另有 `waterjuginner` 作参考）写成 `images/fluid-carrier.png`，供直接覆盖重绘；世界尺寸仍按原版水罐参考宽高换算，换图不用改参数。该文件是游戏原图，已在 `.gitignore` 排除（`artifacts/` 另存一份 `refs/waterjug-original.png`），重绘完成覆盖同文件后解除忽略再提交。
- 槽位行改为**描述首行**并与心量卡/营养储备同一套样式：统一走 `EquipmentStatusText.Line`（`<color=…>` 由 tone 决定、图标 15 有选中／16 空），前置 `原描述` 两行空行；文案改为纯文本 `槽位 2/5（上限5）· 当前 生化流体 120mL`（空罐显示 `槽位 0/N（上限5）· 空`）。原先插在重量行之前的做法已移除。
- 修「倒入超出槽位的液体后，来源空了、储罐没加」：根因是原版 `CombineLiquids` **先扣源再加目标**，目标加不进去时液体凭空消失（上一版用 `AddLiquid` 后缀回滚只会让缺口留在源侧）。现改为**任一侧是储罐就整体接管**：逐种计算「能进多少」，目标没有空槽且不含该种液体时**跳过这种且不扣源**，再按实际转出量扣源、加目标，守恒；`AddLiquid` 的回滚守卫随之删除，避免再次出现「先扣后加失败」的缺口。
- 自动吸取加保护：罐内已占满 5 槽时 `AutoFill` 返回 false，避免从混合液池吸出第 6 种；加液动作仍交回原版/Together，不与其 prefix 双写。
- 槽位清单改为**逐槽一行、颜色取该液体自身颜色**（不再用 `EquipmentStatusText` 的电量/容量 tone 色），有液体才列出的槽位；当前选中那行加「▶」前缀并把颜色提亮（与原版“液体名用原色、括号用半透色”的取色习惯一致）。空罐显示一行灰色 `槽位 0/5（上限5）· 空`。
- 储罐改为**不自动吸取**：注册时 `autoFill=false`，掉在地上或拿在手上都不会吸收周围流体；原来的 `get_AutoFill` 上限补丁随之移除（少一个补丁，行为靠数据定义）。
- 贴图按重绘稿对齐像素：`fluid-carrier.png` 已换成 16×16 版本，加载时沿用原版水罐的 `pixelsPerUnit` 并显式 `pixelWidth: 16`，使新图 1 像素 = 原版 1 像素的世界尺寸（不做非整数倍缩放）；`preserveFrame` 保留整框，避免透明边被裁掉后位移。该图已解除 `.gitignore` 忽略，作为原创资源入库。
- 选中槽**自动续槽**：原来选中的那条被倒空/合成消耗后 `Selected` 返回 null，`CombineLiquids` 前缀拿到 null 就直接不做事——表现为「一次倒空之后整罐再也倒不出东西」。现改为自动落到第一个仍有液体的槽位并写回选择（含读档后没有记录的情况），倒空一槽会顺延到下一槽继续倒，全空才停。
- 转移滑条同步收口：原版 `ml` 按「整罐总量 × 滑条比例」算，选槽后会大于该槽实际量；现在后缀把它夹到该槽可倒量并改写滑条旁数字，避免「显示 300、实倒 120」。
- 「倒空容器」（把储罐拖到地面倒掉那条路径）改为**只倒选中槽**：原版这里走 `CalculateDrain` 按比例扣整罐，现在后缀把它换成 `CalculateDrainSingleLiquid(选中液体, 请求量)`，其余槽位一分不动；该槽倒空后 `Selected` 自动续到下一个仍有液体的槽继续倒，全空才停。
- 容器内容物渲染接入原版能力：`CustomItemInfo.LiquidMask` 顶替 `WaterContainerItem.fillSprite`，由 `LiquidFillMaterial` 按 `_FillAmount`（= 总量/容量）纵向裁剪、用液体平均色着色；遮罩 `images/fluid-carrier-mask.png`（16×16，仅右侧视窗区域不透明、保留原半透 alpha）与主图同尺寸同构图，液体只出现在视窗内。
- 内容物层保持**原版顺序**（`fillRenderer` 在主图之下，`sortingOrder - 1`），不做提升：主图视窗本身带 alpha，液体从玻璃色下面透出来。此前尝试的“把填充层提到主图上方”已撤销。
- 「倒空容器」（把储罐拖到地面倒掉）语义定为**一次只倒当前选中槽，倒空即停**：`Selected` 改成严格读（选中的液体不在罐里就返回 null），`CalculateDrain` 后缀在 null 时给出全 0 列表让 `Drain` 什么都不做；需要继续倒下一槽就**重新拖动**，拖动入口（0.3s 无调用判为中断）才 `EnsureSelection` 落到下一个仍有液体的槽。转移/喝/注射这类单次动作仍用 `EnsureSelection`，不受影响。
- 顺带补了拖动提示的空态文案：真正空罐显示「空容器」，有液体但未选槽显示「未选槽位 · 滚轮切换」。
- 配方与产出渠道定稿：INT **18**；材料 水罐（不满）×1、LN-计算芯片×2、LN-龙息物质×1、LN-空间膜片×2、柔性玻璃×4、钛棒×1、可龙化 100 单位。一次性补给箱奖励池加入该物品，权重 **5**（与腰带/营养储备/熔构/护盾同档），池子由 12 组 63 权重变为 13 组 68 权重，`DisposableSupplyChecks` 的白名单断言同步更新。
- 「水罐（空的）」用 `RecipeItem(0){specific="waterjug", noMaxCondition=true}` 匹配：原版 waterjug 默认满水，`noMaxCondition` 要求它 `< 0.991` 才算匹配，即空罐或半罐；换成严格的“必须全空”只需再收紧条件。
- 修「背部挂载斜着」：`Body.PickUpItem` 会把插槽内物品按 `Stats.slotRotation` 摆放；我们从 waterjug 抄的 `-45°` 只因原版水罐是 `onlyHoldInHands`（进不了背包）才没暴露，本物品可进背包就斜在背上。改为 `slotRotation = 0`。
- 同时把物品世界尺寸改回**对齐原版水罐**（`PixelsPerUnit = 图宽 / 参考世界宽`）：此前按“16px 1:1”加载，世界尺寸比原版大 60%，塞进可见容器会越界。若要严格 1 像素 = 1 像素，贴图应改成 10×15。
- 重量改为线性 0.5u（空）→ 4.5u（满）：原版 `totalWeight` 在 `scaleWeightWithCondition` 时是 `Lerp(0.1f, weight, condition)`，空值硬编码 0.1，故新增 `Item.get_totalWeight` 后缀按液量插值；`Stats.weight` 同步设 4.5。
- 物品描述末尾换行追加「可通过鼠标滚轮切换」（EN: `Switch slots with the mouse wheel.`）。
- 修「一次批量倒入可突破 5 槽」：`Pour` 的目标侧原来在循环里逐种判 `stack.Count < MaxSlots`，而加液发生在循环之后，循环内条数不变 → 源里有几种新液体就全放行（4 种目标 + 5 种新液体可一次变 9 种）。现改为**先按源栈顺序取“能放进去的前 x 个种类”**（已有种类不占新槽、其余占用剩余空槽），再按原版比例算量，`SpaceLeft` 随已分配量递减；被筛掉的种类源一分不扣。一次倒入最多把罐子补到 5 种。
- 医疗面板限制：原版 `ItemInfo.ActuallyUsableOnLimb` 对液体容器是“任意一种 `healthUsable` 液体就放行”，装满水也能拖到伤口。现改为**只有选中槽液体带消毒性质**（原版品质 `disinfectant`）才允许；`WaterContainerItem.ApplyToLimb` 同样只在选中液体带该品质时处理，避免绕过 UI 直接调用。普通水/生化液等选中时，罐子在医疗面板不可用。
- 世界尺寸回到「1 像素 = 原版 1 像素」：上一版把 16px 的贴图压进原版水罐 10px 的世界宽度，实机偏小。现用 `FluidCatalog.WorldWidthScale = 1.6`（= 16/10）作为相对原版水罐的世界倍率，主图与液体遮罩同倍率；要更大/更小只改这个常量，不用改图。
- 外骨骼原型改为**内置测试物品**：从模组主页的物品目录移除（`ModuleItemPage.Cards` 删除该卡片，目录 41→40，测试白名单断言同步改为“不包含该 id”），物品仍注册（`category="nospawn"`，不可生成/无掉落/不可交易）。
- 外骨骼原型**无限耐久**：`wearableHitDurabilityLossMultiplier` 0.35→0（受击不扣）、`ExoClawWear.TryAbsorb` 不再自扣 condition（护爪仍吸收爪损耗），并在 `Item.Update` 后缀把该物品的 `condition` 恒钉为 1，兜住存档读入/模组交互/原版磨损等其它写入路径。
- 倒空/选槽的联机兼容（第一步）：`CalculateDrain` 的覆盖改为**按槽优先、余量兜底**——先扣选中槽，选中槽不足时把余量按比例分摊给其它槽。客机每帧预算很小（≈0.2×dt×容量）所以实际就是纯按槽位扣；主机处理 Together 的“累计差值”（`Server_DrainWaterContainer` 只带总量、不带液体 id）时也能把总量扣足，不会因为差值大于单槽存量而少扣回弹。
- 选槽同步分两档：普通切换（滚轮）等 **0.35s** 稳定后发最终值；倒空期间用 `MarkDraining` 走 **0.05s** 档，让主机尽快对齐“当前倒的是哪一槽”。值未变时不重置计时，避免持续倒空时永远等不到发送。
- 自动续槽已移除：选中槽被倒空/消耗后保持“未选”，只有“拿起物品”（新一次拖动）才会在**确实没有有效选择**时落到第一个仍有液体的槽；其余动作一律用严格读。
- 修「封闭补给箱偶尔打开失败」：`SupplyCrateOpening.TryOpen` 在 `store` 返回 false 时会回滚整箱（销毁已生成物品与箱子），而两个内容物运行时重量超过箱子单件上限 `MaxItemWeight = 5`——
  - 护盾 `Stats.weight = 6`，靠 `CanHoldItem` 里的 `AllowShield` 特例（临时抬到 6.001）才勉强过关，一旦箱内已有重量使总和超 `Capacity = 20` 就失败。**已从 variant 4 移除护盾**（改为固定生成腰带），`SupplyCrateChecks` 期望表同步。
  - 维生装置运行时重量被 `NutritionPatches.Weight` 覆盖为 `1.5 + 5×营养储备`，满储备 = 6.5u，必超上限。**补给箱改为只发“空装置”（储备 0 → 1.5u）**，营养内容物由玩家自行投喂。
- 补充说明：`SupplyLootCatalog` 的生成预算用的是 `Item.GlobalItems[id].weight`（注册值），与运行时 `totalWeight` 不同源，这是“能生成但放不进去”的根因；以后新增内容物需两者都核。
- 御守龙圣盾（`dden.loongnova.blast-shield`）两条防御规则：**受击结算限流**（`ShieldResources.Spend` 加每面盾 2 秒冷却 `ShieldRules.SpendInterval = 2f`，持续伤害/辐射逐帧触发时最多每 2 秒扣一次电量或耐久，遮挡与反馈照旧）；**守护模式免疫辐射消耗**（`ShieldDamageRules` 把 `radiationSickness` 单独归为 `Radiation`，转译期按字段名取常量，经 `FieldWrite → Block → Protects` 传到 `Spend`；有电时不扣电也不占那 2 秒冷却，无电时仍按原逻辑不拦截辐射）。
- 御守龙圣盾：**守护模式提供 360° 全向防御**（有电时跳过朝向筛选，背面/侧后来袭同样拦截；无电仍只挡盾面一侧）；**物理模式耐久损耗减半**（`ShieldRules.BlockWear` 250 → 125，即每次 1.25%），守护模式维持只扣电、不掉耐久。
- 修「动态储罐 MP 巨量卡顿」：根因是选中槽写在 CCL 的物品自定义数据里（`ItemRegistry.SetCustomData`），而 CCL 每次写入都会 `QueueHostSnapshotBroadcast()` → 主机周期性重发**全量物品定义快照**（`CaptureNetworkSnapshot` 会把每个 CCL 物品的图标、持握/穿戴 sprite 都编码进包），联机时随着切槽与倒空变成周期性大包。现改为：
  - 新增 `FluidSlotSaveProvider`（`IItemSaveProvider`，键 `com.dden.loongnova.fluid.v1`）负责选中槽存档，与其它装置的 provider 一致；
  - `FluidSlots.Select` 只写运行期缓存 + 登记网络同步，**不再调用 `ItemRegistry.SetCustomData`**；旧存档里的 `fluidSelected` 仍能读（只读兜底，不触发广播）；
  - 倒空期间的选槽同步从 0.05s 一档放宽到 0.2s，滚轮切换仍是 0.35s 稳定后发最终值。
- 修「联机倒空变成整罐倒空」：上一版给 `CalculateDrain` 加的“选中槽不够就把余量按比例摊给其它槽”在联机下会放大成整罐一起减少（`Server_DrainWaterContainer` 传的是总量差值）。现改为**只从选中槽扣，最多扣到该槽存量**，其它槽一律不动；选中槽扣空即停，与单机语义一致。
- 选槽同步时序收紧：`MarkDirty` 在值未变化时不再重置计时/置脏，`MarkDraining` 首帧走 `FlushNow` 立即发一次（倒空开始就把“倒的是哪一槽”送到主机），之后值不变不再发包 —— 既减少流量也让主机结算用对槽。
- 验证：Release 构建 0 警告 0 错误；`LoongNovaTests` 全量 **PASS 347428**。dist 已更新（SHA256 前缀 `08983EEF`）；**未部署**：游戏仍在运行，DLL 被映射锁定。
- 已部署 Release 产物（SHA256 前缀 `2BAE622C`），并顺手打了一份 dist：`dist/LoongNova-v1.2.5-20261205/DDEN.LoongNova.dll` + `dist/DDEN-LoongNova-v1.2.5-20261205.zip`（语言文件内嵌，故包内只有 DLL；与已安装文件 SHA256 一致）。未走 `scripts/package-suite.ps1`，避免重编 9 个项目并覆盖既有 dist 产物。
- 另新增 `tools/HarmonyPrefixOrderProbe` 与 `artifacts/cu-decomp-harmony`：把「prefix 是否短路」这件事从文档说法变成可复核的源码结论（`HarmonyLib.Public.Patching.HarmonyManipulator.WritePrefixes`）。

## 2026-12-04 · LoongNova 1.2.5 打包与 C# 工作区修复

- 龙域武库独立升到 **1.2.5**：`DDEN.LoongNova.csproj` 的 Version、`LoongNovaPlugin.ReleaseVersion`（BepInPlugin 与 `Version` 属性共用）同步；管理器 `ModuleVersionCatalog` 的 `loongnova=1.2.5` 一并更新，否则“记录版本=实际发行版”检查会失败，面板也会把新版误标为待核对。其余模块版本、GUID、存档与网络字段不变。
- 文档版本同步：`docs/component-versions.md` 的组件表与管理器记录清单、`docs/development.md` 的组件版本枚举改为 1.2.5。
- 修 C# 体验降级：`.vscode/settings.json` 的 `dotnet.defaultSolution` 从 `DDExcNet.slnf` 改回整仓 `CUmod.slnx`。筛选器只载入 8 个发布项目，reducer／ModLoader／ExAPP／外部模组都拿不到项目上下文；`tools/` 下测试项目仍不在任何解决方案中，需要 IDE 覆盖时再单独加。
- 重打 `dist/`：`scripts/package-suite.ps1 -Version 1.2.5` 重新编译 9 个项目并生成 `DDEN-Suite-v1.2.5.zip`、`DDEN-Perf-v1.2.5.zip`、`DDEN-ServerManager-v1.2.5.zip`、`DDEN-Suite-v1.2.5-Nexus.zip`、`DDEN-LoongNova-v1.2.5-Nexus.zip` 与 `MANIFEST-v1.2.5.txt`；旧 1.9.1 包未删除。
- 校验：包内 `DDEN.LoongNova.dll` 与 `bin/Release` 产物 SHA256 完全一致，程序集 1.2.5.0、产品版本 `1.2.5+<commit>`；LoongNovaTests 347269 项、ManagerLocalizationTests 1501 项、真实 HarmonyX 1066 项通过，打包内 9 个项目 Release 零警告零错误。`dist/LoongNova-v1.2.0/` 的外观／摆放 PNG 是旧布局截图，本次未重出，文件夹原样保留；未部署、未启动游戏。

## 2026-12-04 · 遗留设施橡胶休息舱

- 遗留设施新增 `rest`（橡胶休息舱）房型，**每座设施必有一间且只有一间**，在随机房间位置中抽取并避开核心舱；其余房型仍按原 10 类轮转。整间地板铺原版橡胶块，靠里侧再抬高一层橡胶，形成两层橡胶垫；门侧保留 3 格齐平落客区，只能一格台阶上垫，不占用六格门洞净高。舱内不放物资箱，保留顶灯与损坏/开窗随机。
- 依据原版数据而非拍脑袋：`WorldGeneration.GetBlockInfo(8)` 为 `rubber`，`BlockInfo.sleep = Good`（四档中最高，Bad→Mediocre→Okay→Good）；`Body` 只在脚下最高一格方块上取 `curSleep`，站位用睡袋再加一档；原生 `Structures/RestSpot` 的 Tilemap 正是两行 `Rubber`（14×2），与本次两层橡胶垫一致。
- 为什么不是满宽抬高两层：舱室只有一层共享地板，抬高两层会吃掉 2 格行走净高，并把第二层写进相邻舱室的顶棚（同时顶掉其顶灯挂点与胶囊舱 9 格净空）。当前做法只动本舱：下层是本舱地板格（相邻舱顶棚材质变为橡胶，仍为实体），上层为抬高一格的床垫，房间可走内部仍为 8 格。
- 模板白名单新增方块 8（橡胶），主机完成模板、客机按原样接收，不重随机；装甲壳仍只覆盖 6 号钢格，橡胶垫由原版瓦片绘制。休息舱不产生新实体，实体白名单不变。
- Release 编译零警告零错误；完整离线回归 347269 项、512 种布局 288321 项（新增“必有且仅有一间休息舱”与地板/床垫/落客区断言）、绘制遮罩 3104 项、模板 20 项、真实 HarmonyX 分帧 1066 项通过。未部署或启动游戏，也未重打 `dist/` 产物；实际睡眠档位、抬高一格上垫的手感与 MP 双端仍待游戏内验收。

## 2026-12-04 · ETR 1.0.1 固定配方与存档模式

- ETR 启动固定注册三模式配方全集，共121个位置；原始／覆写／深度分别启用41／45／54条，切换不清除或追加列表，不移动 LoongNova 等外部条目。相同配方共享条目；标准水壶覆写／深度按用户选择统一INT10，原始定义不改。
- 两开关中英文说明明确仅新建存档生效，更换模式需要新建存档。新增CCL世界配置，读档先采用存档模式；MP世界优先于角色数据，后加入玩家不能覆盖本局规则，本机cfg保持下次新局偏好。
- 新保存带全表配方身份清单，在实际读档JSON中对应原版INT／制作记录及MP制作索引；旧档无身份清单时拒绝不可信位置写入，保留定义并恢复能确认的旧ET身份数据。未知外部学习进度不能无损推断；无模式元数据旧档需首次保持原有开关设置，日志明确提示。
- 禁用配方隐藏、禁止单机及MP制作，不进入随机配方学习；未确认主机协议时ET制作同样锁定。固定目录／载入保护安装失败则撤回本插件补丁与自身配方注册，避免留下部分启用的保存转换。
- Git Bash两种Release构建0警告0错误，24744项离线断言及65项真实HarmonyX自有夹具检查通过，资源与双语接口核验通过；产物已更新dist普通版／单文件版，均1.0.1。未部署、启动游戏或改写真实存档；QoL快速读档、专服及多人仍待实机验收。

## 2026-12-04 · 遗留设施自然生成与物资增补

- 大型设施接入正常层级生成：每张层级地图独立20%机会、最多一座，优先选址后再生成原有1～3座小中继站。只由单机／MP主机抽取一次，重试只细化安全选址，不重抽概率；仍保留 `dden-maintenance [种子]`。最终模板增加独立设施类别，护目镜／权限卡将大型设施标为“遗留设施”，小站仍标为“中继站”。
- 矿石舱每间9格铜矿、连续7×7废料堆、6格钛矿；胶囊舱两台直立胶囊，上下各嵌墙半格，不加高仓室。维生舱箱每间3～4个，医疗／物资／食物舱箱每间3～6个，保持两层堆叠、0.25格初始间隙和通路；主廊两只低食物箱保留。
- 原中继站复用大型设施的特殊背景和装甲墙体，旧无样式字段的模板同样可绘制，不改变其布局／奖励／定位类别。仍按原生区块变化更新墙面，无额外逐帧全图搜索或外观发包。模板实体上限由96扩至128，尺寸仍有界，主客机同步最终布局。
- Release编译零警告零错误，完整离线回归358665项、512种布局299720项、绘制遮罩3104项、模板20项、层级概率37项、真实HarmonyX分帧同步模拟1066项通过。复查原生实体登记发生于姿态调整后，继续沿用原MP同步。更新 `dist/LoongNova-v1.2.0/` 的DLL、语言文件和离线示意；未启动或部署游戏，实际嵌墙交互与MP双端仍待验收。
- 已知兼容边界：原版与Together普通存档不保存完整地形；可选的单人QoL深度世界存档会恢复地形，但本模组设施模板及生成资格尚未随其持久化，存在恢复后追加设施、外观与类别信息丢失的既有缺口。本轮未修改该第三方存读档路径，不能将地图内生成上限解释为已兼容这种跨进程完整世界恢复。

## 2026-12-04 · 外骨骼全身防护与侧身适配

- 承重补偿8u提高到20u；有电时成功起跳的竖直速度乘1.20，近战与工具最终手臂出力乘1.25，保留原运动助力1.15。力量在原生出力上限之后计算，不改肌肉健康/STR，不叠乘Limb.totalForce；无效跳跃不产生新冲量，不改投掷和落地判断共用的actualJumpSpeed。伤势、断电、脱下、损坏与关闭助力仍正确撤销动力。
- 补齐Head、HandF/B、FootF/B，主UpTorso加14个原生扩展覆盖15个肢体，仍共享同一件耐久。完整装备被动承担徒手命中的原0.3爪损耗，每次扣0.003装备condition，并跳过该次低爪磨损手伤；断电与关闭助力仍生效，损坏恢复原逻辑。仅主机/单机扣耐久，主机同步回环按攻击作用域单扣，不回写/恢复身体伤势；原义肢与其他受伤路径保留，补丁不匹配独立回退并显示警告。
- 对照resources.assets中的Experiment、Mikiy（资源名milky）、Dune三角色及45个肢体贴图框：统一朝右绘制、由原生身体翻转处理朝左，保留Foot原生30度姿态。胸背板、髋部、手爪、足甲及图标全部改为侧视；头部根据各自轮廓增加三个面罩版本，保留耳/角。按当前穿戴者各肢体完整rect/PPU和pivot分别适配宽高；绝对赋值避免重复穿戴累乘，原生脱下恢复scale/图标。12张原创PNG仍在nova/PoweredExoskeleton/images并内嵌，无游戏原图进入源码或dist。
- 外骨骼网络改v2，主机远端也须具备有效v2读取确认后才给予助力/扣电；旧版、失联、过期或错误nonce保持无动力。现有物品ID、存档provider v1和能源字段不变，可继续读取第一版装备存档；各联机端需要一起更新。
- Git Bash Release编译零警告零错误。专项512项、三种族视觉500项、真实HarmonyX爪分支31项、实际游戏/MP指令匹配8项、最终程序集212项检查通过；基于提交1724d8c加本次改动的独立副本完成161966项既有回归，避免混入并行检修站修改。输出dist/LoongNova-v1.2.0-exoskeleton-v2/DDEN.LoongNova.dll；未部署/启动游戏。artifacts/exo-side-audit/three-species-side-overlay.png为原生资源与护甲的离线骨架对照（非运行截图），真实动画与MP仍待实测。

## 2026-12-04 · 检修站双端门廊、堆叠物资与功能舱

- 手动测试设施的横廊双端开放，两端突出门楣及各仓通往竖井的门框均保留6格净高。左右翼各自统一舱宽，奇数舱仅在顶层收进；梯子仍只沿唯一竖井连续生成，未启用自然生成。
- 普通物资舱改为紧凑的两底一顶箱簇，上层留0.25格初始间隙后沿用原生重力落稳；顶灯避让高箱，主廊另有两个低食物箱。增加可开采废料堆／铜矿／钛矿舱、横置密码胶囊舱、商人舱和原版无商人空降舱补给箱仓。商人舱每间1～2名随机原版商人、每座最多两间，保留原版库存与交互。
- 按商人实际脚底碰撞体对齐地面，避免根部调试Sprite造成浮空；堆叠高度与旋转写入既有最终模板，矿石格加入允许范围，客机不重新随机。新增房型背景标识，矿石前景仍由原版绘制。
- Release编译零警告零错误，完整离线回归324984项、真实HarmonyX分帧同步模拟1066项通过；其中512种布局专项266729项覆盖双端通行、六格门楣、箱体间隙、开下箱后上箱落下的取物路径及新房型约束。128种绘制检查与模板边界检查通过。
- 编译DLL、语言文件与代表种子14／9／8预览更新到 `dist/LoongNova-v1.2.0/`。保持命令 `dden-maintenance [种子]`；未启动或部署游戏，实际堆箱物理、商人交互与MP双端仍待游戏内验收。

## 2026-12-04 · 检修站单横廊与单竖井重构

- 大型检修设施仍只由 `dden-maintenance [种子]` 生成；未启用已取消的10%自然生成。改为唯一横向主通道与唯一竖井相交，横廊位于随机楼层，6～15个终端仓室沿井左右紧贴堆叠，各房直接进出竖井，不再穿行其他房间。
- 所有梯段只沿同一竖井连续拼接，移除房内翻箱梯、门口错层梯。每个非核心仓室固定3个原版奖励箱，合计15～42箱；充电站全设施0～1个，独立于物资数量。箱体集中在各仓里侧，保留门口和公共主干，可从近到远顺序开箱；核心奖励不变。
- 512种布局检查主干与各房门的含箱往返、梯列位置与端点、箱体不重叠及顺序开启。完整离线回归241261项、真实HarmonyX分帧模拟1165项通过，Release零警告零错误。复用原有主机最终模板、原版实体与分帧同步，不改自然中继站生成或网络协议。
- 已更新 `dist/LoongNova-v1.2.0/` 编译DLL、语言文件及箱体／梯子占位预览。代表种子14／9／8：6／10／15舱，分别15／27／42箱。未启动或部署游戏；真实碰撞手感、光照和MP双端仍待实测。

## 2026-12-03 · 检修站紧凑中大型测试布局

- `dden-maintenance [种子]` 改为6～15间真实功能舱，唯一核心、随机分支与回路；相邻仓室通过短门廊相连，共用局部侧梯井，不再为每间仓室额外铺设上层走廊。保留折角、错层、缺席仓室留下的天然岩凹口及局部破损。仅手动测试，自然层级生成与原 `dden-relic` 不变。
- 各功能舱使用对应原版箱体／充电站，环境资源8～22处。按原版箱体的实际尺寸校核通路，修正入口重叠、双箱间隙及错层梯位置，箱组两侧设置短梯；末端仓室允许先打开前箱再访问后箱。核心回收奖励不变。
- 复用主机完成模板及原版分帧生成，模板上限扩至128×96格、15舱、96实体；客机接收最终布局，不重新抽样。新增档案／能源舱墙面，装甲绘制按原生区块分片，仅在变化通知后更新；每设施每帧最多检查512个原始固体格、上传一张变化纹理，无新增网络包。
- Release编译成功、0错误（4条NU1900为离线环境无法访问NuGet漏洞数据）。完整离线回归161861项、真实HarmonyX批处理模拟1354项通过；其中512种布局覆盖箱体遮挡、核心和各房间可达及返回入口，128种布局覆盖绘制与毁墙恢复。编译DLL、语言文件及6／10／15舱预览更新至 `dist/LoongNova-v1.2.0/`；代表命令种子14／9／8。未启动游戏或部署，实际人物物理、光照和MP双端仍待验收。

## 2026-12-03 · 动力外骨骼原型

- LoongNova 新增 `dden.loongnova.powered-exoskeleton`，源码和七张原创临时贴图位于 `src/DDEN.LoongNova/nova/PoweredExoskeleton/`，贴图独立放在 `images/` 并内嵌 DLL。通过物品工具生成；暂不进入配方、商店或自然掉落。外衣槽，自重4u，覆盖躯干、上下臂和大小腿，共享本件耐久。
- 龙源心量卡供能；有电抵消8u负重、移动力及最大移动速度乘1.15，保留伤势限制。待机0.1/秒、移动0.8/秒；断电保留护甲，零耐久停助力并撤销本件护甲贡献，能源卡仍可卸下。电量通过独立CCL物品存档保存，不改原版耐久字段。
- MP由主机扣电和控制开关；主机远端身体同步享有承重补偿，运动只作用于所属客户端。每秒状态更新、每两秒读取确认；助力期限按请求发出时间计3秒，积压广播不续期。包含重连、实例复用、重复装卸、同卡重复消费和权限检查；专服不依赖玩家摄像机。各端需安装同一原型版本。
- `Nova / PoweredExoskeletonAssistance` 默认开启，可在DDEN配置页关闭；保留物品、护甲和电量，停止耗电与助力。新补丁使用独立所有者，初始化或运行故障停止动力，不改旧武器网络。中英文物品说明、能源状态及目录卡片已接入。
- Git Bash Release编译0警告0错误。447项实际状态/网络源码的离线模拟、111项真实程序集签名/存档注册/资源检查通过。因工作区另有进行中的检修站改动，使用提交 `52d19a3` 加本次改动的隔离副本完成74083项既有回归；测试DLL单独输出到 `dist/LoongNova-v1.2.0-exoskeleton/DDEN.LoongNova.dll`，不覆盖并行任务的普通dist。不启动游戏、不部署、不写真实存档；各物种穿戴外观、真实MP/专服换层与读档仍待实测。

## 2026-12-03 · ETR 主机存读档配方等级串位

- 修复 ETR 菜单切换配方模式时清除后追加、把整个 ETR 配方块移到其他模组之后的问题；同时保持 CCL 注册表和游戏列表的插入位置、更新数值索引。原版按位置保存／读取，LoongNova 的 18 级段可因此覆盖 ETR；MP 客机跳过原版读档，主机逐角色读取，解释主机专属现象。
- 新增 CCL 角色存档扩展，以配方内容身份保存 ETR 的 INT 与制作记录，适配 MP 逐角色以及 QoL 槽位／快速读档。旧档没有身份数据时继续仅纠正高于定义的异常等级，不猜测已串位的低等级／制作记录，不离线改写真实存档。
- 离线通过实际 ETR 注册／模式切换与位置存读档顺序复现 30 条配方被 18 覆盖；新实现三种模式各两轮保存／重启／读取通过，保留学习后的较低 INT 和制作状态、其他模组条目不动。独立 Git Bash 构建已输出分文件及单文件版，0 警告 0 错误，资源核验通过；未启动游戏，实际 QoL／MP 验收待测。动力外骨骼按用户要求暂停，未部署。

## 2026-12-03 · 龙域检修站手动测试版

- 新增 `dden-maintenance [整数种子]`，复用原有主机生成、分帧地形修改、原版实体和完成模板同步。仅通过测试命令启用；自然层级生成与原 `dden-relic` 不变。
- 三种真实模块组合：核心＋同层侧翼、核心＋下部功能舱、完整三舱。附属舱缺席时取消对应墙体、通道、灯、梯与物资点，裁剪空白边界；核心必有。单层约31～32×13格，双层最多32×24格，保留3格宽8格高通路及设备实心支撑；核心回收奖励不变，环境物资沿用原版箱／充电站。
- 测试设施增加折角装甲轮廓、分级屋顶、入口檐口、承重脚及功能化背景墙。前景装甲只覆盖实际固体格，通过原版区块变化事件合并刷新，挖掉墙块后清除，后续重建可恢复；无常驻扫描或新增状态发包。换层释放事件监听与图像资源，绘制初始化失败清理未登记对象。
- Release编译0警告0错误；73771项离线检查、274项真实HarmonyX批处理模拟通过。覆盖512种布局的确定性、真实拓扑差异、通行与支撑、模板一致性，以及装甲破坏／恢复遮罩。更新dist DLL、语言文件及种子1／5／0布局与实际墙面绘制对照图。尚未进行游戏内光照、碰撞与真实MP验收；预览不包含游戏实体和光照。

## 2026-12-03 配方等级兼容

ETR 配方等级兼容：原版读档后将高于配方定义的 ETR INT 恢复到定义上限；低等级与制作记录保留。主机快照新增按配方内容匹配的 INT，客机在 CCL 导入结束后应用，避免同配方去重遗漏等级。仅修复可识别的 ETR 配方，不修改存档文件；旧档已错位的低等级及制作记录无法可靠还原。联机双方必须更新。

## 2026-12-03 · LN材料显示缩小

- 计算芯片、能源组件、量子数据寄存器、电磁动力构件、重型工程组件、空间膜片、二元性空间组件的Sprite世界尺寸统一缩为原80%，保留完整像素与透明度；龙息物质不变。未修改PNG。
- Release零警告零错误，更新dist DLL；尚未实机检查观感。

## 2026-12-03 · 换层生成资格与商人10%尾部补卡

- 日志确认仅layer=0完成两座，后续主机进入depth=3但未见生成记录。生成资格从只识别地形数组改为数组＋层级，观察状态也包含层级；换层doingRegen期间及结束后1秒不启动，运行任务在换层时停止。增加每层启动日志。修正可复用数组的遗漏路径；尚未实机证明这是日志中问题的唯一根因。
- 权限卡尾部概率6%改10%，只在GenerateInventory完成后检查最终商品表无龙域商品且未预抽卡时执行；4%预判规则不变，不参与CCL不可出售结果重抽。不调整弹药、安瓿及再充能权重。
- Release零警告零错误，55192项离线检查通过，覆盖复用地形数组跨层资格和同层防重复；更新dist DLL。真实连续换层仍待验收。

## 2026-12-03 · CCL商人入口重复审计

- 核对本机CCL的TraderCustomItemPatches、ItemLootPoolPatch、DropPoolRegistry：龙域注册显式DropPool.None，不进入商人专用列表，也不走普通分类fallback；唯一LootPoolPatches前缀在合并抽取前执行一次，不分别向两个候选表添加入口。三个意向组分别产生商品；CCL每个商品最多24次无效结果重试，不能把每次尝试概率当成最终每件或每商人概率。
- 发现PermissionCardTrade缺少Awake安装调用，补挂一次，恢复已授权4%预判／6%空表追加规则。新增实际程序集检查确保权限卡和CCL入口各安装一次。Release及离线检查通过，更新dist DLL，未实机检查动态Harmony补丁列表。

## 2026-12-03 · 钻探舱重型工程组件回收

- 龙爪扳手回收钻探舱改为产出1个LN-重型工程组件，取消弹壳要求与消耗；仍消耗可龙化400、成功后移除钻探舱且无原版掉落，保留原MP身份验证和防重复流程。新材料暂1u、无价值、不刷新、不合成；原钻地弹合成不变。
- 钛板原贴图副本放入images/heavy-engineering-component.png供重绘，更新中英文描述。设计参考通过绘图生成并在会话展示，不替换占位素材。
- Release零警告零错误，55189项离线检查通过；已更新dist DLL及语言文件，未游戏实测。

## 2026-12-03 · 精密组件 MKII 工程化门槛

- 工程化要求由 1 降为 0.5，可改造 4、INT 15 及材料保持不变；基础精密组件不变。

## 2026-12-03 · 结构组件 MKII 材料调整

- 结构组件 MKII：基础结构组件、废料块、铁钉、塑料块各一个，保留可改造 2 工具要求（不消耗工具）和 INT 11。成品重量 0.625u，为原料总重 1.25u 的一半。仅深度模式提供制作配方。 同步中英文说明及配方修订号。

## 2026-12-03 · 缝制 MKII 成品成本平衡

- 深度配方：探险背包去掉额外基础缝制组件；军用材料袋、特战腿包、加固医疗包的跨级路线去掉重复基础缝制组件。五件直接使用缝制 MKII 的装备仍各需一个 MKII，特色材料、工具、液体及前置装备保留。原始配方与普通覆写不变。

## 2026-12-03 · ETR 缝制组件 MKII 配方

- 改为两个基础缝制组件＋一个帆布，移除大型虫尸；重量调整为 0.355u，仍为材料总重量的一半。同步中英文说明与配方协议修订号。

## 2026-12-03 · ETR 装备数值调整

2026-12-03 平衡调整：实验性腰带护甲 0.2，特战水袋腿包护甲 0.3；扩容／轻甲腰带耐久 1440 分钟；改良／高级／军用材料袋耐久 300／360／360 分钟。前三种材料袋仅收 material／bullet，实验型不限类别。探险背包单件 5u。增强砍刀／镐有电击退 250、无电 150。A.R.U. 升压间隔 0.3 秒、每次 DrainCharge(0.002)，除颤耗电不变。快速引流处理 30、出血 2、疼痛 1，可在 condition >= 0.5 时使用。

## 2026-12-02 · 中继站鼠标选取修正

- 用户反馈核心悬停不显示任何提示；核对原版PlayerCamera.HandleWorldHover只查询Item／Ground／Descriptor／Limb（再查询Body），在命中BuildingEntity之后才查UsableObject。核心此前继承充电站图层且为触发器；现显式使用Descriptor层和非触发BoxCollider，保留CCL按用户Sprite尺寸计算范围、原版UsableObject入口与主机权威奖励验证。不改全局物理查询设置，不增加逐帧扫描。
- Release构建0警告0错误，离线检查通过；更新dist DLL。此为针对鼠标选取入口的修复，尚未实机确认具体运行时触发器／图层配置，需重新载入并悬停核心验收。

## 2026-12-02 · 核心贴地、商人独立权限卡与出售意向修复

- 中继站核心从壁挂高度移到完整五格支撑地板插槽，生成后按实际Sprite底部贴地；不修改已有存档实体位置。
- 移除CCL抽中物品后60%换卡的执行入口。商人GenerateInventory开始前独立4%判定；命中则生成完后跳过第一件镐子／扳手／维生转换／熔构／再充能，并追加一张价值20、WantsKeep权限卡。未命中且整表没有龙域物品时，独立6%在尾部补卡；已有卡不再增加。仅单人／MP主机处理商品表，原CCL动态稀释与箱子概率不变；卡可与未被跳过的其他龙域商品共存。
- 原版GenerateInventory分别生成WantsTrade／Indifferent／WantsKeep列表；本模组此前在生成后及ItemPrice时强改再充能意向而未排序，导致分组穿插。现移除强改，保留原版意向与物品定义价格；已保存的旧意向不重抽。
- Release构建通过，离线检查覆盖512种布局核心完整地板支撑、权限卡入口4%／尾部6%和原CCL替换停用。未启动游戏，新增主客机端到端商品同步及核心视觉仍待实测。更新dist自有DLL。

## 2026-12-02 · 商人权限卡替换限定为四种装备

- 按用户要求将60%权限卡替换限制为商人抽中的龙爪扳手、维生转换装置、再充能模组、龙焰熔构；安瓿、专用弹药、龙及其他物品保持原结果。其他来源和非名单物品不执行额外替换随机抽取；原CCL入口动态稀释、40%出货门槛和普通物资箱概率不变。
- Release编译0警告0错误，54649项离线检查通过，包含四种装备的来源隔离、60%边界以及全部安瓿／专用弹药／龙等排除项。更新dist/LoongNova-v1.2.0自有DLL；未部署或启动游戏。后续讨论中的分物品替换率仅为建议，尚未采用。

## 2026-12-02 · 中继站层级生成、权限验证与限定奖励

- 用户已确认上一版生成测试通过；本轮仓室进一步缩至最大45×21格，净高8格，后墙增加功能区配色、护墙条及分隔纹理，不增加装饰实体或常驻发包。核心改为壁挂终端，生成时不再放一次性补给箱。新增单人／主机普通层级自动生成，按实际地形数组只运行一次，目标1～3座；全图分帧查找，普通方案无位则降至独立核心方案，保留边界／无限岩／液体／原版建筑与实体避让。若全图仍无安全位置会记录未达配额，不能宣称必定强行放满；教程和调试覆盖图不自动生成。
- 新物品dden.loongnova.supply-access-card（龙域武库-补给定位权限卡），手持主／副手时复用护目镜缓存和界面，仅指引最近的同层中继站；不提供夜视、地形、危险扫描。暂无配方或箱子刷新；占位基础数值沿用电子表0.5u／价值20／INT7，注册时不读取尚未初始化的Item.GlobalItems。
- 商人原CCL入口和40%出货门槛保留；仅成功抽中龙域物品后以60%替换成权限卡，以稀释原装备出货，普通物资箱概率与随机调用不变。成功验证核心后：6份LN材料＋2个一次性补给箱＋50%概率额外1个龙，同时消耗权限卡与核心；龙爪扳手也可回收核心，但只有6份材料，扳手保留且不扣耐久。LN材料权重为龙息物质4／计算芯片3／能源组件3／量子数据寄存器2／电磁动力构件2。回收不拆墙体与背景；主机权威执行、防重复、全部奖励准备失败回滚。权限卡成功播放原版血液终端beep，并通过Together原版位置音效通道通知客机，扳手不播放。
- 一次性补给箱独立限定12组、总权重63：龙翼腰带5、龙7、龙爪扳手4、维生转换5、龙焰熔构5、心量卡6、已装医疗安瓿注射器7、龙灼线束1、随机专用弹药×2为4、随机安瓿×2为4、岩龙破拆镐10、圣盾5。弹药／安瓿各组命中后独立等权抽两件，任一生成失败回滚整组；不抽到权限卡、空间设备或额外材料。长老直接掉龙逻辑已删除，人数～人数＋2封闭补给箱规则保留。
- 按用户原文更新核心／权限卡／一次性箱描述及英文翻译。接入用户重绘relic-relay-core.png（20×32）、supply-access-card.png（12×12）、supply-crate-onetimes.png（32×32）；核心按原版5×4框等比适配，保留全部像素和透明度，避免窄画布被拉高穿顶。未改用户PNG内容。
- 最终Release编译0警告0错误，52758项主离线检查和75项真实HarmonyX＋模拟世界地形批处理检查通过；覆盖512种布局、自然层级候选与单次资格、限定奖励及多件失败回滚、商人来源隔离、核心双兑换路线和资源／语言完整性。已更新dist/LoongNova-v1.2.0的DLL／双语文件／布局示意。未启动或部署游戏，新增自动生成、权限卡交互、音效和多人端到端表现待实测；地形净空测试不模拟原版未开启箱子的碰撞。

## 2026-12-02 · 紧凑仓室组合、背景模板同步与固定顶灯

- 用户实测74×54方案依旧空旷。本次替代旧固定模块插槽：主机从核心出发生长相连仓室图，五类功能舱各65%独立入选；只有核心必出，共1～6舱，单舱12/14格宽、9格净高，最终裁剪边界16～48×11～23。短连接段／局部梯井贯通主路，额外相邻分支随机连接或提供4格净高检修通风道，随机镜像与破损；不用几十格长的空走廊或中央井。每舱至少一个奖励／设施点，空间允许时两个；沿用原版物资箱、医疗箱、食物箱与充电站，核心保留一次性箱子。
- 灯泡掉落根因为此前lightbulb是动态可拾取物品；改成原版LifePodLight固定灯具，180度安装于真实天花板支撑点，下缘房间内可见，保留原版摧毁和失去支撑行为。已核对原版实体ID、BuildingEntity.Start与Together主机支撑检查，没有全局免疫或冻结物理。
- 新增RelicInteriorTemplate/Sync：完成后通过CCL可靠广播发送主机已定稿的前景／背景格、房间与实体位置；客机不再根据本地定义重抽模板，不自行生成奖励，也不回放前景覆盖玩家破坏。后加入使用CCL快照，初始快照早于地图就绪时补请求，成功后停止；回调绑定原世界、格数组、连接和层级，防止旧响应绘制到新地图。单设施一个原版材质Tilemap背景，保留窗和外部破口，随原版背景颜色设置更新；无逐格GameObject、无持续全量广播。设施清单随层级生命周期清理，已完成设施占地加入后续选址排除。
- 按用户要求删除RelicTestSite.cs、relic-test-site.json、旧dden-relic-test注册与废弃语言键；保留正式dden-relic命令及一次性补给箱。没有清理玩家地图中已经生成的旧地形，新布局需重新生成查看。
- Release编译0警告0错误；52429项主离线检查通过，含512个种子的紧凑空间／通路／灯具支撑／破口／奖励密度与模板编码往返；84项实际HarmonyX加模拟世界的地形批处理检查通过。dist/LoongNova-v1.2.0已更新DLL、双语文件、三个同尺度布局示例SVG/PNG。未启动／部署游戏，真实主客机背景、固定灯具、后加入与实际通行手感仍待实测；没有修改用户贴图或物品经济。

## 2026-12-02 · 中继站选址修复与紧凑可选模块

- 用户控制台截图确认旧版在选址阶段拒绝生成；本机安装DLL与旧dist一致。旧搜索只有六个高度重叠的位置，并对整块矩形及过大物体范围做排除。改为256格半径内按距离排序、16格步长搜索，仅检查实际模块占地；物体碰撞范围与必要支撑点做一次占用快照，64个对象／2048个格检查后让出一帧，候选通过时再检查实时物体。继续避开边界16格、无限岩、液体、角色和既有设施，不强行覆盖。
- 已查看本机原版实验室前景布局，以错层通道、竖井和窄旁路组织设施，不复制原地图。最大外框缩至74×54；仅核心功能区必出，西侧65%、东下60%、东上55%分别决定是否连接可选舱室，医疗／仓储／生活／工程／档案无重复抽取。可选舱室35%带外部破口，东上模块存在时70%增加通风旁路；整站可镜像。外围未使用区域保留原地形，原版奖励箱及唯一核心测试箱规则保留。此项替代下文旧版固定六模块／双梯井／大矩形方案。
- 护目镜误标记来自CCL常驻场景的未启用定位终端模板；观察与展示两处均排除模板及非当前世界场景，仍接受当前层级被休眠的真实设施。定位终端显式禁用自然生成；地形最终校验通过后才放置终端，写入被拒绝或生成失败不会提前发布新信号。
- 继续复用原版地形、建筑和梯子MP通道；主机决定唯一布局，模块每格只写一次，模块外不写入，32次写入刷出队列。新增选址诊断记录种子、候选数及各类拒绝原因。没有自然生成／奖励经济迁移，没有改动其他模组或用户物品图片。
- Release编译0警告0错误；35098项主离线检查、390项实际HarmonyX＋模拟世界检查通过。覆盖256种布局的可选模块／破口／主路净空、四边退让、确定性、逆序地形包、模块外地形保留及跨帧队列容量。已更新dist/LoongNova-v1.2.0的DLL／双语文件及紧凑布局SVG/PNG。未启动或部署游戏；实际选址成功率、攀爬手感、主客机及后加入同步仍待实机验证。

## 2026-12-02 · ETR 组件材料袋标签与新版容量适配

- 读取当前游戏 resources.assets 的 materialpouch：总容量 5u、单件 2u、限制标签 material／bullet。组件只有 material 分类但标签为空，是原版袋拒收一级组件的原因；八种组件统一补 material 标签，身份及重量不变。
- ET 四级材料袋单件上限从 0.35／0.45／0.65／1u 调整至 2／2／2／2u，与当前原版一致；总容量、减重、穿戴及电池行为不改，不绕过原版容量判定。
- 添加构建产物检查，验证组件标签及四级袋上限；真实收纳、旧档和多人交互待游戏实测。

## 2026-12-02 · ETR 深度配方门槛回调

- 移除深度配方按 INT 额外添加的可改造要求；原配方没有该要求时，主路线及跨级路线均不添加，原有要求保留。新增 MKII 组件自身的工具门槛不变。
- 重力袋 V2 只归并原电路板＋两束导线为基础电气组件，恢复三透明板、两塑料与钉子，保留重力袋和大电池，不再用电气／结构 MKII。
- 结构组件 MKII 移除大型虫尸，重量由 0.675u 调为 0.425u；同步四份内嵌语言说明。更新主机配方协议修订号以识别旧配方客户端。
- 配方离线检查通过，覆盖无额外可改造要求、跨级路线、重力袋材料数量与组件重量；原始配方不改。真实游戏待实测。

## 2026-12-02 · EnhancedTools.Rewrite 迁移与统一构建

- ET 重写迁至 `src/外部mod/EnhancedTools.Rewrite`，独立 Git Bash `build.sh` 支持 all／standard／single。工程、程序集与 DLL 统一 EnhancedTools.Rewrite；原资源名和物品 ID 不变，原资源随工程保存。
- 两种输出位于 `dist/EnhancedTools.Rewrite` 与 `dist/EnhancedTools.Rewrite-SingleFile`，旧命名产物移至 artifacts/et-build-history。单文件内嵌全部原外部资源与语言文件；两种版本只能任选一种。
- 深度配方的实验性材料袋／腰带要求精密 MKII，成品 INT 提至至少 15，并核对材料门槛。原始配方不变。
- 接入 CCL 主机配方配置快照：客机先应用模式后导入配方编号，保留本机 cfg，回到主界面恢复；配置页显示主机控制状态，无 DDEN 硬依赖。
- 两种 Release 构建 0 警告 0 错误；资源／配置接口校验、55 个原外部资源的单文件字节校验及配方／配置离线模拟通过。未启动游戏，真实多人、存档和菜单行为待实测；未部署、提交或推送。

## 2026-12-02 · 大型模块中继站、原版奖励箱与护目镜指引

- 新增 `dden-relic [整数种子]` 测试命令；单人／联机主机选址并生成大型龙域遗留中继站。独立 `Structures/relay-rooms.json` 定义医疗、仓储、食堂、工程、档案、核心六类房间；固定通路接口，随机房间位置／装饰镜像、94或110格宽、3或4层（64或84格高），核心保持在顶层。两个原版连续梯井紧靠各层落脚平台，走廊保留12格净高；示例种子17为110×84格四层布局。原18×12测试房命令保留。
- 每次放置有限尝试六个邻近位置；与四周地图边缘保留至少16格，避开无限岩、现有液体、角色、建筑／陷阱、掉落物及已有建筑支撑点。按“承重外壳→内部清空→原版实体→入口→定位终端”分帧放置，不使用建筑残损随机概率，也不对其他区域关闭支撑或伤害行为。中途换层／离线／失去主机身份停止；失败提示可能已有部分地形变动，不声称可事务回滚。
- 每帧最多检查96个待写格，复用既有区块合并和每32次变更刷出原版地形队列。核对本机Together使用ReliableUnordered：三阶段对每格最多写一次最终值，不使用临时封门后重写，避免旧封门包乱序盖回入口。客机不计算随机布局或抽取奖励；地形、原版梯子尺寸和箱子沿用各自原有MP通道。定位终端复用CCL建筑注册与Together的LayerPlaced／KeepForJoiners／NewGO，未增加常驻自定义发包循环。
- 房间奖励使用原版medcrate、containercrate、foodbox，工程区放原版充电站；唯一核心测试奖励仍为一次性补给箱（一个当前已注册且可自然获得的龙域物品，加权抽取）。本次没有迁移商人／容器核心物资，也未打开自然生成；待玩家结构验收后另定来源与生成数量。层级生命周期沿用游戏，不另存整张地形。
- 供电中的战术护目镜识别设施定位终端：同层1000米内最多三个最近信号，橙色距离标签／屏幕外方向箭头，复用既有分帧发现、缓存与菜单遮挡规则。客机以已同步的实体为依据；不跨层扫描、不让客机重新生成设施。
- Release编译0警告0错误；38877项主离线检查通过，含256个种子的边界、通路净高、双梯井、原版奖励、核心位置与确定性检查；884项实际HarmonyX＋自有模拟世界检查通过，覆盖大型建筑分帧、原版队列上限与客户端最终地形副本。另验证地形包逆序到达仍得到同一布局。未启动游戏，真实攀梯手感、主客机放置／后加入同步及护目镜引导仍须双机实测。
- 已更新 `dist/LoongNova-v1.2.0` 自有DLL与中英文文件，附 `RelicStation-layout.svg/png` 布局示意图（不是游戏截图）。未部署游戏目录、未提交或推送，也未修改用户物品贴图。

## 2026-12-02 · 遗留设施测试房与一次性补给箱

- 新增18×12格结构dden.loongnova.relic-test-site，前景墙体／窗口／入口与一个一次性补给箱，结构JSON独立嵌入Structures目录。12个层级生成数量显式为0，不自然刷新；通过CCL StructureRegistry.Place测试接口放置。公开测试命令dden-relic-test在角色右侧24格生成，单人／联机主机执行，覆盖目标地形；有地图边界、无限岩、带碰撞体的生物／建筑时拒绝放置。复杂设施机关、任务和最终奖励未实现。
- 测试放置作用域内按区块合并原版UpdateChunk调用；每32次SetBlock复用UtilityNativeSync.FlushBlocks，避免Together当前96条地形队列上限丢变更。退出或失败后恢复普通更新，其他世界不受影响；无独立网络协议、无常驻扫描。已核对本机Together的SetBlock前缀与CCL结构解析接口。
- 新物品dden.loongnova.disposable-supply-crate，名称龙域武库-一次性补给箱，暂定5u、无价值不可交易，无配方或自然刷新。拖至中央使用后主机按龙域武库现有可刷新物品的参考权重抽取一件已注册物品，按ID去重且取最大来源权重，不额外乘40%出货门槛；排除彩蛋、制作限定物品和补给箱递归。奖励在角色脚下生成，不自动拾取、不附送容器；源箱成功后消失，失败回滚奖励并保留源箱。武器／医疗枪沿用现有附弹初始化。
- 复用原版UseItem及MP转发，客机不自行生成或消耗；新增防重复开启事务检查。贴图复制到images/disposable-supply-crate.png供后续重绘，未修改原贴图；中英文及主页卡片同步。单独生成物品可用CCL原有cuspawn dden.loongnova.disposable-supply-crate。
- Release编译0警告0错误，29066项主离线检查通过；新增9项实际HarmonyX＋自有模拟对象检查，验证216格放置全部入队发送、区块合并、作用域外行为保留及失败后恢复。JSON布局、零自然生成、单箱、随机权重去重、生成失败／重复使用检查通过。未启动游戏或部署，真实结构外观、CCL运行期注册和多人开箱／地形同步仍待实测。产物更新dist/LoongNova-v1.2.0。

## 2026-12-02 · 装备状态颜色与狙击炮双槽提示

- UI/EquipmentStatusText 统一动态描述：绿色就绪、黄色低于或等于20%储备／待处理、红色耗尽或不足单次使用、灰色未装入／等待主机。心量卡保留精确能源和百分比，安装后的空卡不再显示“就绪”；龙灼线束按单发20能源、盾牌按单次守护50能源判断不足。仅渲染已有状态，不新增轮询、网络包或状态字段。
- 腰带、心量卡本体、空间设备、医疗注射器和营养储备接入统一状态色；空间箱显示是否停止内部腐坏，再充能模组区分已激活和未激活（已启动但卡暂为0仍正常运行），盾牌与护目镜显示供能可用性而不冒称正在守护／扫描。客机未知状态显示等待确认，不显示默认空值为真实状态。注射器空槽描述覆盖全部专用医疗安瓿。
- 狙击炮悬浮描述分别显示枪膛、弹仓两行；混装不同种类分别显示，枪膛空弹壳提示待退壳，弹仓实弹提示待上膛。原操作、HUD和发射逻辑不变。中英文同步。
- Release 编译0警告0错误，28942项主离线检查通过；含混装、发射留壳、卸除弹仓、空膛、未知状态、20%阈值、单次使用门槛及颜色结束标签检查。DLL及语言文件同步dist/LoongNova-v1.2.0；未启动或部署游戏，实际字体颜色／布局待实机确认。
- 龙域遗留设施仅调查接口，未注册或实现设施：已核对本机CCL StructureRegistry的JSON结构、前后景／流体／实体／加权战利品、按层生成数量、Place与SaveRegistry世界状态入口。默认生成数缺项会补4，内置avoidOverlap仅避让同批自定义结构且24次失败仍回退放置；正式实现应明确每层预算、补充原版重要区域避让和主机权威，优先生成阶段放置与事件式交互，不持续全图扫描。

## 2026-12-02 · 魔法哔哔机旧 ID 兼容与隐藏领取参数

- 彩蛋显示名改为“龙域武库-魔法哔哔机”／DDArsenal-Magic Beeper，新 ID 为 dden.loongnova.magic-beeper。nova/JiahaoItemAlias 在 CCL 资源／模板解析及元数据查询入口将旧 dden.loongnova.jiahao-outfit 重定向到新 ID，不重复注册物品、不扫描世界、不替换存档文件。原版／CCL 加载继续恢复内容物、穿戴及自定义状态；新实例和后续原版保存使用新 ID。已核对 CCL 的 MP 预制体解析会先经同一元数据入口。
- 领取改为隐藏参数 dden bbj，仅精确两段命令触发；不注册 bbj、不添加参数提示或自动补全，单独 dden 及其他参数仍交回管理器。原 dden-jiahao 命令不再注册。领取／首次穿着存档键与网络频道不变，已领取角色不因改名再次获赠。
- Release 编译 0 警告 0 错误；28850 项主离线检查、40 项游戏 HarmonyX＋自有模拟对象检查通过，覆盖旧 ID／后缀解析、MP 元数据入口、无关 ID 保留、隐藏命令、面板命令回退、非作弊、限领及客机授权。DLL／语言文件同步 dist/LoongNova-v1.2.0。未启动或部署游戏，真实旧档加载及多人重连仍待实测；各端需使用新版。

## 2026-12-02 · ET MKII 分级与深度配方平衡

- 深度模式新增结构／缝制／电气／精密四种 MKII，通过基础组件加实际加固／电气原料制作；INT 11／11／11／15，重量 0.675／0.4725／0.49／1.12u，均为投入材料总重一半。原始及普通归并模式不启用 MKII 配方。
- 保留原显式 modification 门槛，为其余深度装备补齐可改造要求；改装扳手自身与基础组件豁免，避免自锁。工程化图纸不再被视为稀有成本，掉落与原操作要求未改动。
- 强装备升级到 MKII 成本，恢复屏幕、医疗缝线、弹壳、双钛杆等特色原料；保留关键电池、重力装置、医疗器械。高级配方不强行压缩为极少行。
- 增加 MKII 无环依赖、工具自举、改造要求、分级用料、重量和无耐久门槛的离线验证；未进行实机平衡／联机／存档测试。

## 2026-12-02 · ET 深度配方优化子开关

- 新增默认关闭的「DDEN深度配方优化」，依赖 DDEN覆写；两项均只允许未联机主界面修改，关闭父开关恢复原始配方，关闭子开关恢复普通归并模式。
- 深度模式逐条设计 37 条配方，保留功能性装备、电池、晶体与医疗器械、原工具和液体要求；精密组件不引入高于原配方的 INT 门槛。五条额外跨级路线保留原中间装备升级路线，并补计跳过步骤的工具／液体需求。原始配方源定义不改写。
- 离线测试通过父子开关与原始恢复、反复切换、外部配方保留、编号、加载／游玩锁定、五条额外路线、液体和组件 INT 检查。更新两种 dist 产物；尚未实机制作／多人／存档验收。

## 2026-12-02 · ET 组件完善与主界面动态开关

- 组件改为游戏语言 overlay，覆盖 EN、zh-CN 和当前两种维基中文；不再并排显示中英文。移除材料 90% 条件门槛，显式关闭组件自然腐坏；结构贴图去掉管材。
- 新增精密组件（INT 15），归并门槛降至同类两项；41 条 ET 配方中 36 条缩短，保留装备前置、工具、液体及原配方 INT。结构／缝制／电气／精密重量为 0.35／0.265／0.08／0.75u，均为当前原版制作材料总重一半。
- 默认关闭的 DDEN覆写支持未联机 PreGen 主界面动态切换，不再要求重启。使用 CCL 配方所有权接口重建 ET 配方并重新编号；游戏内及联机时面板禁改，配置热改也不会修改当前配方。
- 两种 dist 产物更新。编译与资源、语言、配方离线检查通过；六次切换模拟验证无累积、保留其他模组配方、编号连续、游戏及联机锁定。未实机验证语言／菜单／存档／多人。

## 2026-12-02 · ET 额外单文件版本

- 新增 SingleFile=true 构建，生成 EnhancedTools.Rewrite.dll，原 55 个外部资源及语言文件全部原字节内嵌；图片和维修音效通过 CCL 内嵌资源接口加载，语言采用 CCL 已支持的内嵌 overlay 扫描。默认分文件构建仍保留。
- 输出 dist/EnhancedTools-Rewrite-SingleFile/EnhancedTools.Rewrite.dll；仍需 BepInEx、CUCoreLib，原插件／分文件版／单文件版只能安装其一。两种构建均通过，单文件资源哈希与加载调用检查通过，未实机验收。

## 2026-12-02 · ET 组件图标、前置 INT 与 dist 输出

- 三张组件贴图使用原版像素原尺寸错位叠加到 20×20 透明画布，放入 decomp/EnhancedTools.Rewrite/Resources/Components/ET-*.png 并内嵌 DLL；显示名加 ET-，存档 ID 保持不变。结构用废料板＋管材＋钉子，缝制用帆布＋细绳，电气用电路板＋导线。
- 组件制作与识别 INT 为 6／5／10，覆盖当前原版前置材料制作链门槛。编译 0 警告 0 错误，原资源与新增嵌入图标字节、配置桥及配方离线核验通过。
- 按本次用户明确要求，产物输出到 dist/EnhancedTools-Rewrite/EnhancedTools，保留原插件目录、外部资源与翻译文件，只替换 DLL。未部署游戏目录，未进行实机视觉／联机／存档验证。

## 2026-12-02 · ET 常驻修复与统一中间材料

- 根据用户后续更正，移除 ET-Fix 来源的 8 项配置绑定，修复作为常驻逻辑；仅保留默认关闭的「DDEN覆写」，需重启生效，联机各端须一致。
- 未采用直达最终装备方案。改为结构／缝制／电气三类通用组件，归并 ET 配方的零散材料；41 条中 28 条缩短，维修、装备前置、稀有材料、液体、工具与 INT 要求保留。组件以固定配方生产，按原材料件数向上取整替换，因此会调整基础材料配比，不宣称成本完全等价。
- 组件身份常驻注册以保留存档读取，默认关闭时不新增组件配方，不加入自然掉落。修改仍在 decomp/EnhancedTools.Rewrite；编译和配方离线检查通过，未部署或进行真实多人／存档测试。

## 2026-12-02 · ET 重写校对与 DDEN 配置接入（配置部分已被后续调整取代）

- 仅修改 decomp/EnhancedTools.Rewrite 本地实验工程：恢复无 DDEN 硬依赖的外部配置桥，接入现有 8 项配置、中英文显示、独立 ET-Fix 让位及加热笼联机接口可用性提示；配置仍写 ET 自身 cfg，不自动同步各端。
- ET 获取角色网络身份前检查 SyncBody；止血带查询增加旧场景回复隔离及最多 3 次失败／超时尝试。原资源目录已移除时，构建和核验从已安装原 ET 只读取资源，可显式指定原件路径。
- Release 编译 0 警告 0 错误；原内嵌资源、外部资源和物品注册字符串检查通过；DDEN 桥接契约、无硬依赖和 19 条配置文本双语检查通过。未部署或启动游戏，真实多人、DDEN 页面操作及换层重连仍待实测。

## 2026-12-01 · 专服 LES 初始化顺序修复

- ServerManager.Support 0.1.5-alpha：仅对已核对 Together 5.5.6／LES 构建，在专服模式抑制 SyncInfo 新实体初始化阶段过早发出的 resourceId 字符串消息；字段值仍保留，并由 LES 原有 OnSyncRequested 在创建消息之后发送。独立配置 LES/DedicatedInitializationOrder 默认开启，关闭立即恢复原行为；不依赖 QoL、不修改客机或第三方 DLL，不屏蔽 LES 报错。
- 实际 LES 程序集最小复现确认初始化回调会在 New RPC 前排入资源名同步。游戏 HarmonyX + 自有模拟对象验证开关、顺序、字段保留及其他实体／RPC 不受影响；原专服 QoL 35 项检查通过。未启动游戏或部署，未声称解决全部实体缺失、掉帧与 SyncBody 生命周期问题。

## 2026-12-01 · nova彩蛋装束与联机指令终端

- 彩蛋注册、命令、领取／首次穿着存档及终端显示代码集中到src/DDEN.LoongNova/nova/。新增dden.loongnova.jiahao-outfit，显示名“龙域武库-嘉豪の装束”，价值60，沿用连帽衫0.8u、穿戴位置与保温／护甲；关闭损坏、磨损及腐坏，容器20u、单件20u、重量系数0.9（减重10%）。不加入自然刷新、CCL武库入口、配方及主页卡片。
- dden-jiahao通过独立CCL命令领取，每存档每角色限一次，使用CCL角色存档提供器保存claimed与introduced两个标志；生成失败不消耗领取资格，生成后即使自动拾取失败也不重复发放。MP客机仅请求自己的主机角色，复用WeaponService的身份解析、请求去重／限流与回复；跨角色／跨连接旧回复不生效，当前会话确认单调合并，避免晚到的领取回复撤回首次穿着记录。
- 不调用或关闭CheckForCheats，不清除已有作弊标志。HarmonyX实际运行发现返回false后仍会运行其他前缀，因此仅对本命令将已自行处理的addToLog置false，阻止原MP管理员模式再次转发；普通控制台命令及其作弊判定保持原行为。
- 用户取消TAKEDISKRUSH音乐与节奏点头，改用电子表原生文字预制体与轻声提示音。穿着后出现闪烁接收、短暂乱码、分段逐字打印、停留与消隐，首次固定“...嘉豪...于此...降临...”；保留用户指定短句并增加机器式指令。主机统一选句，客机独立播放同一显示时序，避免逐字发包／人物嘴部动画／重复原MP对白广播；启动句间隔12秒，其余45～75秒，近60格显示与电子提示音按距离衰减，脱下、死亡或卸载清理。声音复用单一AudioSource且限频，文字只在显示帧状态改变时重建，没有强制行动或伤害逻辑。
- images/hoodie/的7份dden前缀原版导出PNG以独立资源嵌入，按原肢体轴心与物理大小穿戴，不修改PNG像素；上身与物品栏图独立，避免库存图重绘后盖在穿戴图上。中英文新增描述与终端短句，主页继续隐藏彩蛋。
- Release编译0警告0错误，28844项主离线检查通过；新增Windows .NET Framework实跑游戏HarmonyX的20项自有模拟检查，覆盖非作弊命令、原作弊行为保留、重复领取、角色存档／首次登场、失败拾取、MP管理员转发隔离、客机不自行生成及迟到回复。编译DLL与中英文文件更新至dist/LoongNova-v1.2.0；未启动游戏，真实穿戴显示、提示音与多人存档／换层仍待实机验收。

## 2026-12-01 · 熔构轻量化、10点熔炼与龙息物质修理

- 最终热源／可熔炼提供量均500（按用户最终更正，未采用250热源）；铜、钛、碳熔炼统一消耗10，每次扣2%，满耐久50次，最低耐久门槛同调并保留浮点容差。重量3.5u改为2u，制造配方仅将LN-能源组件从4件减为1件，其余材料不变。
- 新增SmelterRepair：仅耐久>0且严格<50%的熔构接受1份LN-龙息物质，增加50个百分点耐久并消耗整件源物品；先将源condition清0再Destroy，避免延迟销毁同帧重复消费。达到50%、其他材料、非熔构目标等不匹配情况，新增的CanCombine／CombineItems／库存拖放前缀均返回原版，不修改结果或吞操作。
- SP直接执行，MP复用WeaponService请求身份／去重／限流及PendingActions超时，原生20单位、无额外遮挡的可触及判定。耐久写回原condition，原SyncInfo.InactiveChanged已有condition变化检测，复用原版耐久同步，不新增周期包／完整状态包／Update循环。
- 用户明确限定只检查新增拖拽后，撤回本轮短暂尝试的通用匹配调整：枪械、腰带、注射器、维生转换装置、多人物品组合及通用电池加载行为保持本轮前实现；临时EquipmentCombination文件及引用已移除。已有相关入口文件核对无本轮差异。
- 中文描述换行追加用户指定句：“如果将龙息物质丢入其中好像会使其的火焰更加旺盛”；英文、物品卡和配方信息同步。
- Release编译0警告0错误；28129项主离线检查通过，覆盖精确配方材料、50次熔炼、修理半耐久边界、一次消费、SP/MP权限、原生触及参数、匹配拖放接管／不匹配回退、发送失败释放和无响应超时重试。dist DLL与中英文更新；未启动游戏，真实MP修理及原生耐久传播仍待实机验收。

## 2026-12-01 · 维生转换装置配方再平衡与0.8%基准刷新

- 配方调整为LN-计算芯片×1、LN-量子数据寄存器×1、LN-龙息物质×2、柔性玻璃×2、钛板×2、碳条×1、一捆导线×2、可龙化100。替换旧能源组件并更新数量；智力18、扳手解锁、空仓产物不变，中英文配方信息同步。
- 实用栏位基准概率从1%改为0.8%，沿用现有扩池稀释；能源补给组固定赠送1件及25价值不变。
- Release编译0警告0错误，28045项主离线检查通过，涵盖精确配方材料与0.8%动态概率。dist DLL及中英文更新；未启动游戏实测。

## 2026-12-01 · 医疗补给组安瓿与原版医疗重构

- 医疗组最终内容：注射器×2（各内置医疗安瓿×1）；散装安瓿8发，其中固定医疗×2、神经韧性×1，其余5发在医疗／紧急再生／循环支持／神经唤醒四种中等权抽取，随机部分排除神经韧性。
- 另给原版随机绷带类×2（绷带、撕裂敷料、瘀伤护理包、镇痛纱布、海藻酸敷料的小表），以及其他原版医疗物品×2（缝合、止血带、夹板、医疗包、消毒剂、止痛药、抗生素、抗血清的小表）。两类分开筛选，继续预留后续物品容量；箱子20u与医疗组权重2不变。
- Release编译0警告0错误，28045项主离线检查通过，包括1000次开箱的固定数量、韧性精确1发、随机四种等权、绷带／其他医疗各2件、总容量及失败回滚；两把注射器内置弹仍由已有生成函数提供。dist DLL更新，未启动游戏实测。

## 2026-12-01 · 循环支持／神经唤醒／神经韧性安瓿与面部再生

- 新增三种注射器专用安瓿，装填／空安瓿保留／保存／多人医疗入口复用现有机制，均不能装入狙击炮。循环支持与神经唤醒医疗位基准概率各0.8%，来源同医疗安瓿；神经韧性0.4%，来源同紧急再生（医疗箱／商人），沿用扩池稀释。暂未添加配方；同档基础价值分别20／20／40。
- 循环支持60秒：血氧每秒向100提高2、血容量向100提高0.5、血压向120调整3、心率向70调整5，心颤每秒减2、休克减1；只作用于存活目标。结束后器官乏力昏迷60秒。
- 神经唤醒180秒：意识至少80，每秒痛觉减30，不修复组织；不能覆盖再生昏迷、循环后效昏迷或自身睡眠后效。结束后强制睡眠90秒，期间原版自动WakeUp暂缓，结束后恢复；计时包含大步长结转，保存后效及自身睡眠归属，死亡清除活动／后效。
- 神经韧性：立即清brainGrowSickness、脑完整度+10至100（不降低已有超上限值），提供不叠加的一次保护。仅包装原版neuralbooster实际useAction：保护重复用药时临时跳过usedNeuralBooster／brainGrowSickness惩罚分支，完整执行原版强化；成功消耗药物后扣保护，保留已用标记，下一次仍有原版风险；未消耗或异常前失败则恢复标记、不扣保护。CCL状态BUFF仅Charges>0显示，消耗后消失。沿用原版MP用药重放和健康同步，不新增专用每帧包。
- 紧急再生新增完整头部的眼／下颚模式：记录注射时缺失面部结构，45秒后恢复；血容量消耗实际5%，昏迷60秒，头部健康不降至1/4。普通残肢仍20%血容／注射部位1/4健康／最多1～2段；死亡或注射部位截断取消计划。新增可保存FaceTargets，旧存档默认为0，完成后原健康包同步面部标记。
- 三段新物品描述采用用户原文，中英文与主页信息卡、倒计时／保护次数BUFF同步。新贴图circulation-ampoule.png、awakening-ampoule.png、neural-resilience-ampoule.png均为现有医疗安瓿的独立原样副本，供后续重绘，未修改用户已有PNG。
- Release编译0警告0错误；26036项主离线检查通过，覆盖多帧率计时、60／90秒后效、自动醒来拦截与释放、原生再生昏迷优先、5%面部血容／延迟恢复／取消、脑修复、保护保存／一次消耗／正效保留／耗尽恢复惩罚／异常恢复、三类新弹药拒绝进入枪械、CCL概率与持久化，以及后效非逐帧健康发包。dist DLL与中英文同步；未启动游戏，真实MP即时用药预测、贴图区分及UI效果尚待实机验收。

## 2026-12-01 · 微空间补给箱容量50u

- 仅将微空间补给箱Container容量20改为50，普通补给箱仍20，单件上限、电量消耗、减重与防腐行为不变。
- 用户要求正文不做改写；核对正文无容量信息，保持原文。中英文主页信息卡原含20u，已同步50u。
- Release编译0警告0错误；25727项主离线检查通过。修正回归检查中仍沿用旧盾牌5/0伤害的断言，按用户上一轮35/10及1秒参数核对；未改动盾牌实现。dist DLL与语言文件同步；未启动游戏实测。

## 2026-12-01 · 熔构500性质／20消耗与盾牌攻击数值

- 按用户最终值，龙焰熔构的可熔炼、热源提供量均改为500；铜、钛、碳全部通过同一Smelt配方入口消耗可熔炼20，每次扣4%耐久，满耐久25次。最低condition门槛同步20/500，留1e-6浮点容差避免原版重复减法使第25次被错误拒绝。普通热源需求1时每次扣0.2%，理论约500次；两种用途共用耐久。中英文物品卡同步。
- 御守龙圣盾基础攻击间隔1秒，物块伤害10、生物伤害35。攻击路径仍不扣耐久；拦截攻击的守护耗电／被动耐久扣除不变，肘击电磁线圈保护仍在攻击作用域内。
- Release编译0警告0错误；25726项主离线检查通过（含25次熔炼及第26次拒绝）；234项盾牌夹具通过（含连续攻击不掉耐久、1秒参数、35/10伤害与线圈保护）。dist DLL和语言文件更新；未启动游戏实测。

## 2026-12-01 · 维生转换装置配方、1%实用位与25价值

- 按用户确认注册空仓配方：LN-计算芯片×1、LN-能源组件×1、LN-龙息物质×1、柔性玻璃×2、钛板×1、一捆导线×2、可龙化100，智力18，沿用获取龙爪扳手解锁。结果condition为0、状态新实例仍0营养。
- CCL实用位加入转换装置，基准概率1%，继续使用现有扩池稀释。未向旧的直接替换分支添加执行入口；普通刷新和商人生成为空仓，补给组原固定1件不变。
- 开放交易，基础价值25；对ItemInfo.GetValue仅为本物品固定返回25，避免原版按condition折价导致空仓被算成0价值。该条不是“满仓卖25、空仓无法出售”。中英文配方信息同步。
- 龙焰熔构寿命本轮只调查并提供建议，未改数值：当前热源10000，原版多数热源配方需求1、净化50ml地下水需求0.1，非流体品质消耗按需求/提供量扣condition；现有熔炼需求100/10000。建议热源200、熔炼10000，使满耐久约支持200次普通加热或100L净水或100次熔炼（共用耐久）。
- Release编译0警告0错误，25699项主离线检查通过，补充空仓配方材料／可龙化／智力及1%动态概率覆盖。dist DLL和中英文更新；未启动游戏实测制作、交易及刷新。

## 2026-12-01 · 能源补给组加入空仓维生转换装置

- 按用户要求，能源补给组额外固定给出维生转换装置×1，沿用新实例0营养初始化。其余内容、组别权重2/11及20u容量不变；加入后固定内容13.5u。
- 配方与普通刷新率本轮仅提供建议，尚未注册，价值／不可交易状态不变。Release编译0警告0错误，25687项主离线检查通过，包含整组组成与容量验证。dist DLL更新；未启动游戏实测开箱。

## 2026-12-01 · 龙的生活质量效果及方形边框

- 维生转换装置的满足状态改名为“龙的生活质量”，描述采用用户原文：“你体会到了龙域中龙的生活质量，简单来说就是：吃美了”。保留食用后饱腹度>100触发、30秒、重复食用刷新时长及原状态存档键，更新中英文。
- 替换旧的饱腹消耗减半效果：移除BaseHungerRate与低温代谢钩子，改为每秒原生完整肢体肌肉／皮肤健康各+0.1、心情+0.1；weightOffset<0时每秒+0.02，最多至0正常基准，不给正常／超重角色增重。不增加血容量、不重生断肢、不修复义肢；恢复不会降低已有超上限数值。
- 用仅在本状态AddMoodle创建期间生效的背景替换提供方形白边，finalizer恢复原背景数组；不改变其他状态。框体沿用原背景尺寸与PPU，龙图标最长边32 UI像素。缓存框体资源，模块卸载时释放。
- Release编译0警告0错误；75项营养／恢复规则夹具和25687项主离线检查通过。dist DLL与中英文同步；未启动游戏，方框UI与真实多人效果仍待实机验证。

## 2026-12-01 · 维生转换装置、营养储备与满足效果

- 新增龙域武库-维生转换装置；暂不设置配方／销售／自然刷新，只可直接生成。新实例营养储备0，合成路径未来亦不赠送内容物；读档恢复原储备。容量1000，以耐久条表示储量，空仓1.5u、满仓6.5u，零储备不损坏、不自然腐坏。
- 固体食物拖放转换只读解析食用回调的固定Eat／Drink与份量扣除，按当前剩余可食用口数计值，不执行食用回调；明确排除无标识罐头、流体容量／流体组件、非food分类、动态营养及影响营养的未知分支。缓存方法识别结果；CCL自定义固体食物虽继承LiquidItemInfo，只在有实际流体容量时排除，避免误拒全部mod食物。
- 按用户确认，1饱腹度=1营养、1水分=5营养；每次消耗至多20营养，回复等量饱腹度和0.2倍水分，最后不足一份按比例回复。直接安全补给，不触发原食品种族／伤势／过饱惩罚。容量不足拒绝整件并保留源食物；成功时先清空源condition再销毁，避免延迟Destroy同帧重复转换。
- 食用后饱腹度>100获得满足30秒：心情每秒+0.1，基础代谢及低温额外饱腹消耗减半；不叠加强度，重复触发刷新时间。沿用CCL身体状态保存／同步；图标使用龙图，最长边32 UI像素。
- 复用WeaponService请求去重、变化包、分钟级分散读取及现有保存provider。食用沿用原版MP UseItem事件，仅主机扣储备和补给，ForceHealth包含hunger/thirst/happiness；不另发一次eat请求以免原版重放重复食用。地面／容器食物使用原可触及检测；变重超出所在容器限制时沿用原UnloadItem。
- 用户已替换images/life-support-converter.png为44×22 RGBA；保留全部原像素，按48×24设计维持约2.67×1.33世界尺寸。注册单独允许透明占位，避免空图触发普通LoadSprite拒绝导致全模块初始化失败。参考图在dist/life-support-converter-reference.png，未注册为游戏资源。
- 移除龙焰熔构的通用tool标签，保留tool分类、可熔炼与火源品质；维生转换装置显式空标签，两者均不会被原版／MP／龙域电池界面当作拆卸工具。
- Release编译0警告0错误；70项独立营养状态／只读识别夹具、主离线回归通过。同步dist编译件及中英文；未启动游戏，MP实际拖放／食用、状态图标及跨模组特殊食物仍待实机验收。

## 2026-12-01 · Together 5.5.6 兼容核对与减速器精简

- MPfix／公共层／管理器本次核对标记改为 5.5.6，保留 5.5.5 白名单及未知版本保护；SteamBridge、专服 QoL 适配增加已核对 5.5.6 精确 MVID。
- DDEN.MPreducer 改为 DDEN.reducer（源码目录、项目与程序集同步）；页面“减速器”，描述“让超速的接口减速”。只保留 ModLoader 查看／控制及 CPU 线程状态，移除自有扫描、保存、模拟半径与协调实现，不再依赖 MP。
- 版本：Shared 2.0.2、管理器 2.1.2、MPfix 1.9.1、reducer 0.4.0-alpha、SteamBridge 0.1.8-alpha、ServerManager.Support 0.1.4-alpha、ServerManager 1.0.2-beta。
- 完整 Release 编译及重点离线检查通过；旧加热器计时入口在 5.5.6 已移除，明确不可用。未部署或启动游戏，Steam 多人和真实存档往返尚待验收。详见 docs/together-5.5.6-compatibility.md。

## 2026-11-30 · 盾牌无卡调角、对称25度俯仰与180度防护

- 将手动调角Aiming与需要心量卡的Guarding分离：主手或下蹲副手均可无卡调角，卡只控制主动守护和能源扣除；其他副手仍维持侧持姿势。盾面显示、手臂前移方向与物理防护使用同一朝向。
- 根据用户澄清，最大仰角从85度改为25度，与现有最大俯角25度对称；前向防护从原±60度改为±90度（180度半平面，含边界），覆盖身体所有肢体；抬盾可拦截正上方来源，俯盾可拦截正下方来源。背盾沿躯干后向提供同样180度判定。无卡仍只提供物理防护。
- Release编译0警告0错误，233项盾牌夹具及25530项主离线检查通过；新增无电调角、对称限角、头顶／脚下防护、半平面边界和反面不拦截验证。更新dist DLL；未启动游戏，真实多人及贴图姿态仍待实测。

## 2026-11-30 · 持盾与跑步摆臂冲突修正

- 将持盾平滑状态从“相对当帧跑步骨段的修正角”改为动画根空间中的持握角；每帧从上一持盾姿势播种再求解胸前目标，避免左右步摆臂交替使修正量追赶、肘部翻转。恢复原动画后按最短角差应用平滑的绝对目标，保持胸前目标与手部前移。
- 不修改原版腿部／躯干跑步动画，不增加网络包，仍只修正HandleVisuals复制前的动画骨段并在结束／异常时恢复。布娃娃、昏迷、断肢或骨架变更时丢弃姿势缓存。
- Release编译0警告0错误；227项盾牌夹具通过（新增100帧±35度交替跑步摆臂、稳定手位及逐帧还原），25527项主离线检查通过。更新dist编译件；未启动游戏，真实跑步、跨身形与MP外观尚待实机验收。

## 2026-11-30 · 盾牌恢复胸前持握目标，取消布娃娃姿势维持

- 按用户要求撤销只跟随原版摆臂做小偏置的手持策略，恢复胸前目标与骨段求解：目标锚定胸部动画位置，手部沿持盾方向额外前移2贴图像素，握点和PNG不变。增加求解行程并限速收敛。
- 仅在原HandleVisuals复制动画骨架前修正动画骨段，结束或异常时还原；不在渲染后置修改真实物理骨段。移除盾牌额外写入gun/gunangle的动画覆盖，避免与原版摆臂争用。盾面独立跟随守护方向，不叠加求解关节角之和。
- 不站立（原版布娃娃）或昏迷时停止骨段求解、清空角度历史，且不再强制手持盾牌朝向。背部贴附逻辑不变，不增加发包。
- Release编译0警告0错误；78项盾牌Harmony夹具与25524项主离线检查通过，覆盖动画还原、物理骨段不被后置修改、布娃娃解除与保留原旋转。dist编译件已更新；未启动游戏，跑步／左右持握／MP外观仍待实机确认。

## 2026-11-30 · 补给箱组别权重更正

- 按用户最终更正，医疗／能源／步枪／防护／工程组均为2，狙击炮组为1，总权重11。狙击炮组选中率1/11，其余各2/11；物品内容和普通刷新稀释算法不变。同步离线权重检查及dist的LootMap。

## 2026-11-30 · 补给箱六组重构、盾牌配方与动态CCL稀释

- 盾牌合成：厚钛板×3、二元性空间组件×1、电磁动力构件×1、计算芯片×1、可龙化200，沿用智力18与扳手解锁。不开局赠送心量卡。
- 补给箱权重改为医疗3／能源2／狙击1／步枪2／防护2／工程2；按用户最终数量组成。防护组盾牌或腰带二选一，工程组熔构或镐二选一；随机医疗与装备改为受控原版小表，工程最多1件LN四材料。狙击组固定三种基础弹各1发，另外7发随机，加枪内附弹总共最多1发????弹。
- 普通补给箱对6u盾牌单独放行，临时调整单件重量门槛并在finalizer恢复，其余检查及20u总容量沿用原版；Together仍走原Container.LoadItem。候选表明确保留盾牌，避免被空间设备通用排除误删。
- CCL仅一个活动入口，旧直接替换继续不执行。基准最终概率恢复用户参考数值（镐2%、熔构1.5%、普通专用弹药各0.6%等），40%出货门槛通过反算入口补偿。按B/max(B,N)稀释，N为当前类别+来源显式条目数，B为本机原版工具22／实用57／医疗28／容器17，原版无ammo分类故用1；少于基准不放大。候选比例与来源限制保留。
- Release编译0警告0错误，25527项主离线检查通过，包括配方、六组容量／回滚／双选分支、????上限、逐物品概率与扩池稀释；完整表更新dist/LoongNova-v1.2.0/LootMap.md。未启动游戏，真实多人开箱与整合包刷新频率尚待实测。

## 2026-11-30 · 盾牌手部柔和前移与跟随角度

- 保持用户贴图及握点不变，以原动画手部位置为基准，目标沿持盾方向前移两个贴图像素（读取实际pixelsPerUnit并换算角色身高）。
- 在原生HandleVisuals复制动画到物理肢体之前，对动画骨段做有限CCD修正：每关节总偏置上限12度、收敛速度45度/秒。实际骨段交回原版处理，不在后置渲染里直接扭动Rigidbody所在Transform。原版处理后／异常时通过finalizer恢复动画骨段，避免累计漂移；盾牌贴合手槽并跟随柔和修正的角度。缓存数组复用，不增加网络同步。
- Release编译及主回归通过，76项盾牌Harmony夹具通过；新增手部前移、转角限速、物理骨段不被直接修改、动画复原及异常恢复检查。实机跑动、左右姿态与多人仍待用户验收。

## 2026-11-30 · 修复盾牌初始化失败、双重镜像及物理骨段抖动；停用直接刷新替换

- 本机 LogOutput.log 明确记录 ShieldFeedback.Attach 在 Together.ClientToServer_NetBodySyncPacket.Apply 上生成 Invalid IL，导致 LoongNova 初始化失败。自动扫描现在提前排除所有值类型、Body/Limb/Item/PlayerCamera及NetBody角色状态包装器；仅编译器生成的协程／闭包可以追溯组件字段，普通同步数据类不再据此进入伤害扫描。保留通用外部攻击识别及原版MP受击桥。
- 背盾子图取消从原物品世界缩放再次取符号；正局部缩放只继承一次身体镜像，修复左右朝向外观不对称。原槽位renderer隐藏策略不变。
- 移除ShieldPose对真实手臂Transform的CCD／RotateAround修改，避免与运行中动画及物理关节争用。选中盾牌改用原版gun-ready前伸手臂姿态及ArmsSwing攻击动画；选中枪械等其他物品时不覆盖其姿态。盾牌仍锚定实际手部槽位。
- 原直接替换Postfix更名LegacyDirectReplacement，保留实现但不再注册或调用；只执行CCL入口（命中后40%按现有权重出货）。dist/LootMap同步权重口径、工具池盾牌占比及0.4/(N+1)条件概率。
- Release编译0警告0错误；24838项主回归、71项盾牌Harmony夹具通过。新增真实MP程序集的值类型核对、struct/class同步Apply零补丁、左右镜像对称、物理手臂位置旋转不变、直接替换零入口验证。未启动或替换运行中的游戏；加载、跑动及真实多人效果仍待游戏内验收。

## 2026-11-30 · CCL额外入口出货率调整

- 根据用户最终确认，CCL抽中龙域武库额外入口后的加权出货率从100%改为40%，各物品直接刷新概率不变；dist的LootMap同步条件概率描述。

## 2026-11-30 · 盾牌背部附着、外部伤害自动识别与 MP 拦截计费

- 背部显示使用独立 SpriteRenderer，直接挂在胸背肢体上并随其旋转；隐藏原物品 renderer，手持／落地后恢复。物品本体仍为原生背部槽位的直接子节点，保持 Body.GetItem、卸下、存档与 MP 装备协议；防护朝向单独按躯干方向计算，不从翻转贴图推断。
- 对本机游戏与 Together 程序集进行只读 IL 排查（410／184 个身体状态或伤害候选方法）。移除按陷阱／生物名称的白名单；启动时识别身体／肢体有害增量、断肢、骨折、物理冲量等操作，并追溯普通函数、协程和 MP 辅助调用的外部世界来源。排除无来源的状态同步、角色生理计算、携带物品医疗与自身动画；同一调用范围内同一受害者只记录一次实际拦截。仅扫描原版和当前 Together，不承诺任意第三方程序集覆盖。
- 长老挖掘／威胁音乐不再被当作玩家受击。移除 PlayerCamera 字段写入计费；低于原版 ImpactDamage 阈值的接触、普通地形碰撞、恢复健康和零变化写入均不计费；被遮挡的枪线及 MP 零伤害视觉爆炸也不计费。
- 保留 MP 原生命中上报和爆炸肢体掩码，在实际伤害写入时拦截；通过已验证的 Accept／Relay 路径处理只在客机执行的冲量，主机扣资源。未增加主动猜测命中的客户端请求。盾牌耐久也随空间设备状态读取回复恢复。
- 守护模式的意识下降、休克与强制倒地按免费状态防护处理；不会产生付费拦截凭据，后续真实伤害仍按一次50能源扣除。受击文本延后到当前攻击完成，只有实际拦截（含免费眩晕防护）才取消，普通治疗／对话仍播放。
- Release 编译0警告0错误；24833项主回归、67项盾牌真实 Harmony 独立夹具、65项空间设备／资源独立夹具通过。包含未知攻击类型、协程、MP 辅助重放、拒绝的命中请求不扣费、验证后冲量一次计费、20次守护耗完心量卡、40次物理拦截破损后保留卡及精确电量。未启动游戏，真实 SP／MP 和所有陷阱逐一场景测试仍待验收。

## 2026-11-30 · 御守龙圣盾攻击参数调整

- 盾击基础生物伤害改为5，建筑／挖掘伤害保持0；移除攻击耐久扣除及其状态广播，攻击和挖掘均不扣耐久。拦截时的资源处理独立保留。
- 中英文描述同步用户提供的单兵防护设备文案。
- Release编译通过（0警告、0错误）；24758项离线检查通过，覆盖盾击伤害字段、无攻击资源扣除及工具池1%概率。未启动游戏，真实多人及姿态仍待游戏内验证。

## 2026-11-30 · 御守龙圣盾守护一致性、握持与受击反馈修正

- 主副手按固定槽位0/1判定，不再以可切换的handSlot决定守护；副手站立、背负均不守护。守护贴图和伤害判定共用同一条件。
- 收盾固定胸前侧边，不随视线转动；启用时缩短伸手距离。以原版手臂骨段求解握点，短推攻击带动手臂，盾牌固定到实际手部槽位；保持骨段长度。补偿父级角色缩放，持握与地面图保持相同世界高度。允许背部槽位携带并使用非启用侧面图；重量6u。
- 攻击入口以可嵌套、异常可恢复的来源作用域过滤受害者Talk/TalkDelayed及耳鸣／音波受伤音效，保留炮台开火／蓄能声与其他玩家反馈。未添加发包。伤害50建筑／75生物；盾击调用期间独立拦截线圈反伤，调用结束或异常后立即撤销。
- Release编译及离线回归／Harmony专项检查；握持视觉与真实多人仍需游戏内验收，未启动或部署到运行中游戏。用户PNG保持原样。

## 2026-11-30 · 御守龙圣盾陷阱／生物方向守护与用户贴图

- 扩展指定原版陷阱／生物攻击及Together对应处理入口：在肢体／身体受击字段写入、断肢、骨折、击退与拉扯调用之前执行守护方向判断。包含音波炮原版Update及MP TrackerSoundCannon.Fire、SpiderHandlerTBE长老断肢；保留攻击者执行流程和其他受害者效果。仅操作这些攻击入口，不挂全局免伤，不处理医疗截肢或自然代谢。物理碰撞伤害仅过滤命中盾面的生物／已知陷阱碰撞。
- 原样嵌入用户最新三张PNG：物品图28×44、普通持握／守护18×44；两张侧面图握点调整至左把手中心(1.5,21.5)，从左上计，游戏内高度维持4.8。没有缩放重采样源图片。
- 编译与离线Harmony夹具验证；盾牌专项增加音波保护、其他玩家照常受伤、长老正面不掉肢／背面照常掉肢、弹射力拦截且陷阱仍触发。未启动游戏，真实SP／MP及所有陷阱逐项验收仍需用户沙盒测试；桌面.NET Framework直接挂真实Unity程序集受ECall限制，不作为游戏内加载验证。

## 2026-11-30 · LoongNova 御守龙圣盾实验原型

- 新增仅可直接生成的“龙域武库-御守龙圣盾”（DDArsenal-Dragon Shield），初版3u，肘击35生物／10建筑基础伤害、0.8秒间隔。主手直接守护，副手仅下蹲守护，昏迷关闭守护；防御锥朝瞄准方向，上85°／下25°，盾面左右各60°。
- 接入原版子弹射线、爆炸受击列表及Together枪击／爆炸／PVP近战入口；拦截发生于肢体伤害前。子弹停止穿透并截断曳光线，保留盾前碰撞与其他单位伤害，不恢复受伤后快照，不额外发状态包或全场扫描。
- 物品栏／地面、普通持握、守护使用独立贴图；images新增blast-shield.png（32×48）、blast-shield-held.png及blast-shield-guard.png（24×48）。侧面模板左上起零基像素(6,23)为粉色握持标记，默认朝右；仅有淡轮廓与定位标记，供用户重绘。AI外观参考位于dist/shield-reference.png，不嵌入模组。
- 离线验证：Release编译、既有回归、独立.NET Framework Harmony盾牌夹具；未启动游戏、未作真实单人／多人验收。当前为子弹／爆炸／PVP近战防护原型，未宣称拦截所有生物、声波、电击或环境伤害；姿态及推击动画仍需游戏内验收。

## 2026-11-30 · 专服存档适配英文面板与专服工具英文日志

- Support 0.1.3-alpha补充模块名称、运行状态、缺失QoL／构建不支持提示、功能说明及配置描述的内嵌英文目录，按DDEN语言动态选择。无QoL仍不安装补丁。
- 文件管理器的建立／同步／启动／配置／强制结束、路径与文件校验日志支持英文；复制进度及同步数量采用格式模板，路径、用户名称和数量不翻译。Steam桥接自有中文错误、专服存档事务与防护日志也提供英文。独立工具跟随右上角开关；游戏组件跟随DDEN语言；已有日志和第三方异常堆栈不重写。隔离组件原有日志已为英文。
- 192项桥协议／语言／接口检查、43项真实HarmonyX桥夹具、35项Support事务／HarmonyX夹具、115项工具检查通过；Git Bash编译通过，未启动游戏。工具输出更新dist/ServerManager-v1.0.1-beta，Support需要通过工具重新配置安装。
## 2026-11-30 · 战术护目镜佩戴贴图修正（LoongNova 1.2.0）

- WornSprite使用用户的tactical-goggles.png加载结果，角色佩戴与物品图标使用同一贴图。移除原版可变焦护目镜佩戴贴图引用。
- Release零警告／错误，24,538项离线检查通过。佩戴位置及观感尚待游戏内复测，编译件更新到dist/LoongNova-v1.2.0。

## 2026-11-30 · SteamBridge 0.1.7-alpha／ServerManager 1.0.1-beta

- Steam转接每2秒采集各连接Steam RTT并加本机UDP跳延迟，通过有时效的本机latency.json回传；专服原SecondUpdateSyncClients广播前写入对应SteamID玩家ping。无远端插件／协议变更，6秒过期与数量／范围检查；本机玩家保留本机实际延迟。此数值不是游戏处理延迟，Steam实测待验收。
- 不再覆盖KSteam.SessionName；ServerCreatePlayer保留MP握手已选名称，ApplyNameAndColor不覆盖非空名称。Steam名仅为空时回退，SteamID存档身份不变。
- 桥接主要界面／菜单／状态／提示跟随DDEN语言；独立工具新增中文／English即时切换，扩大英文布局。底层系统异常及未收录诊断信息仍保留原文，未改变第三方语言或游戏字体。
- Git Bash工具与依赖编译零警告／错误；43项真实HarmonyX自有夹具检查、189项协议／接口／延迟邮箱／语言检查通过。UDP回环跳过；未启动游戏或做真实Steam验证。输出dist/ServerManager-v1.0.1-beta，需更新两端桥接。
## 2026-11-29 · SteamBridge 0.1.6／ServerManager 1.0.0-beta

- 按用户要求交付公开测试版1.0-beta（程序集1.0.0-beta）。同步改为受管理文件集合及SHA-256严格对齐，未登记多余文件也移入sync-history，服务器自行改动也先备份后替换；提交前复核服务器与客户端，失败回滚。独立配置、存档、patchers、专服专用插件及原排除项继续保留，不宣称整个目录字节完全相同。更新了严格同步回归检查。

- 新增强制结束专服按钮，点击后确认丢失未保存进度；仅接受server标记目录，按完整可执行文件路径匹配，支持工具外启动的对应专服，不结束游玩端／进程树。未实际结束游戏进程；工具检查增加空目标／未标记目录拒绝。

- server.json 使用允许替换的共享读取；仅共享／锁冲突时复用15秒内有效缓存，下次周期重试，不掩盖端口不符、坏数据或长期失联。
- Steam可靠消息每连接按顺序缓冲，LimitExceeded保留队首重试；每连接最多4096条／8MiB、等待15秒，每帧最多64条／1MiB。超限仅关闭对应连接并记录原因，关闭清空缓冲；不可靠消息额度不足仍丢弃，协议不变。
- 专服完整路径检查中文及扩展字符，覆盖建立／同步／配置／启动，提示安全路径；不检查模组文件名，不移动已有文件。
- Git Bash工具构建零警告／错误；185项桥离线检查（含文件锁缓存／替换、拥堵顺序／容量／超时），115项工具检查通过。UDP回环跳过、真实Steam尚未实测。辐射线设置用户反馈待确认，本次未修改规则同步。未修改游戏配置及存档。
## 2026-11-29 · CCL额外物品池命中后必出货（LoongNova 1.2.0）

- CCL龙域武库池入口命中后的出货率调整为100%，包含随机值恰为1的端点。入口权重、内部物品权重与直接刷新率沿用现有值。dist/LootMap.md同步。

## 2026-11-29 · LoongNova 1.2.0

- 战术护目镜合成智力改为24，中英文提示和配方表同步。插件声明与程序集版本升为1.2.0，编译交付目录为dist/LoongNova-v1.2.0。

## 2026-11-29 · 配方重平衡、供能护目镜与昏迷缓降（LoongNova 1.1.0）

- 按用户修改的 dist/合成表建议.txt 实施17条新增或替换配方。电磁动力构件导线按用户确认取4捆；新配方INT18。材料重量0.05/0.2/0.1/0.5u，镐耐久3000，钻地弹每批4发、排水及电磁弹每批2发。保留用户输入文件，更新dist/RecipeMap.md。
- 每100可龙化消耗0.5%耐久，200次标准操作，200/400单位按比例扣1%/2%。同步合成、钻探舱与空投舱操作。电磁破阵由25×25方形改为半径24格圆形，主机处理和客机舱门回放一致。
- 护目镜复用空间设备的心量卡安装／卸除、精确存档和变化发包／分钟校准。佩戴且清醒时耗能1/s，摘下停止，空卡保留，供能控制扫描、夜视、变焦；描述按用户原文更新。护目镜、四种LN材料、龙息物质均使用用户最新PNG。
- 腰带昏迷缓降对身体及相连肢体横向速度按40单位/s减速到零，清醒维持原横向速度。
- Release与离线检查，59项实际Harmony设备／兑换夹具通过；真实游戏单人、多人及界面尚待复测。

## 2026-11-29 · LN 材料与合成重平衡底表（LoongNova 1.1.0）

- 新增计算芯片、能源组件、量子数据寄存器和电磁动力构件，已接入双语物品卡和调试生成。四件材料目前没有制造或掉落途径，也不参与交易。
- 四张独立 PNG 放在 LoongNova 的 images 目录，使用原版电路板、项目现有心量卡与原版无标识罐头的原尺寸像素作为重绘底稿。dist/RecipeMap.md 汇总 32 种物品、24 条已注册配方和待讨论的材料用途。
- Release 编译零警告、零错误，22,536 项离线检查通过。实机尚未验证。
