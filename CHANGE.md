## 2026-12-21 · 移除外部模组 ET-Fix

- 按用户决定不再维护 `ET-Fix`（独立 ET 加热笼修复）：删除仓库 `src/外部mod/ET-Fix/`（18 个跟踪文件，含 `tests/HeatingCageFixTests/` 与本地 `bin/obj`）。工作区其余位置本来没有 ET-Fix 独立副本。
- 清理仓库引用：`CUmod.slnx` 去掉 ET-Fix 项目；`scripts/release.ps1` 去掉 ET-Fix 外部模组构建项和相关注释；`README.md`、`docs/README.md`、`docs/features.md`（第 8 节改为验证边界）、`docs/development.md`、`docs/release-page.md`、`docs/release/INSTALL.md`、`docs/localization-plan.md`、`docs/cucorelib-api.md`、`docs/cumodm-integration.md`、`docs/description-audit.md`、`src/AGENTS.md`、`src/外部mod/EMI-CCL-Fix/AGENTS.md`、`agent/agent-cubstaryow.md` 中的现役列表、链接和相关段落同步清理；`交接文档.md` 的外部模组表／版本行／单 DLL 说明同步移除。
- `EnhancedTools.Rewrite` 自己的内嵌加热笼修复、无电池修复及对旧独立 `ET-Fix` 的兼容检测属于该工程本身，未改动；其 README/源码里提到旧 ET-Fix 的历史与兼容说明保留。根 CHANGER 早期条目、`agent/agent-lead.md` 历史记录、Git 旧提交仅作历史留存。
- 未改动游戏内插件目录。验证：`CUmod.slnx` 所有工程路径存在；`release.ps1` 不再含 ET-Fix 构建项；工作树提交后推送 `dev`。

## 2026-12-21 · 移除外部模组 DDEN.zpix 与 JDI-DDEN

- 按用户决定不再维护 `DDEN.zpix`（zpix 像素字体注入）与 `JDI-DDEN`（工具撬石果修复）：删除 `src/外部mod/DDEN.zpix/`、`src/外部mod/JDI-DDEN/` 及工作区 `E:\临时\DDEN.zpix\`、`E:\临时\JDI-DDEN\`。
- 清理仓库引用：`CUmod.slnx` 去掉 JDI-DDEN 项目；`scripts/release.ps1` 的外部模组列表与注释去掉 JDI-DDEN；`README.md`、`docs/README.md`、`docs/features.md`、`docs/development.md`、`docs/release-page.md`、`docs/release/INSTALL.md`、`docs/description-audit.md`、`src/AGENTS.md`、`agent/agent-cubstaryow.md` 中的当前列表／链接同步移除。根 CHANGER 早期条目、`agent/agent-lead.md` 历史记录、DS Tool Extension 的历史 CHANGER 条目与 Git 旧提交仅作历史留存。
- 封面工具 `E:\临时\图片脚本\`：把原 `DDEN.zpix` 的 `zpix.ttf` 字体保留为 `图片脚本\zpix.ttf`（同一 SHA256 `A67917D9…0737E828`），`gen_cover.py` 默认字体改指该文件并移除 `JDI-DDEN` 预设；`README.md` 同步；冒烟生成临时图正常。
- 未改动游戏内已安装插件目录；`E:\临时\临时文件\DDEN_backup_1.10.0\JDI-DDEN.dll` 为旧备份，留在临时文件里。


## 2026-12-20 · 源码目录整理：DDEN.tools 与 DDEN.LoongNovaCharacter

- **目录**：将 `src/DDEN.NetPerfTracker`、`src/DDEN.NetPerfTracker.Enhanced`、`src/DDEN.reducer`、`src/DDEN.ModLoader` 迁入 `src/DDEN.tools/`（项目名、程序集名不变）；`decomp/loongnovaCharacter` 正式迁入 `src/DDEN.LoongNovaCharacter/`，工程文件更名为 `DDEN.LoongNovaCharacter.csproj`，程序集名、根命名空间、源码命名空间、嵌入资源逻辑名与插件显示名统一为 `DDEN.LoongNovaCharacter`（插件 GUID `com.dden.loongnovacharacter`、角色 ID `dden.loongnova.character`、存档身份保持兼容），加入 `CUmod.slnx`，不进入 `DDEN.Build.slnf` / `DDExcNet.slnf`。
- **构建与脚本**：`CUmod.slnx`、`DDEN.Build.slnf`、`DDExcNet.slnf`、`scripts/package-suite.ps1`、`scripts/release.ps1`、`scripts/build.sh` 及 `tools/` 中的源码／产物路径同步更新；移动后的项目对 `DDEN.Shared` 的相对引用、`DDEN.ModManager` 对 `DDEN.ModLoader` 的引用已修正；`release.ps1` 的组件版本校验改为从发布产物路径推导项目目录。
- **文档**：`docs/development.md`、`docs/features.md`、`docs/README.md`、`src/AGENTS.md` 与角色 README 同步新路径与新名称。
- **验证**：`DDExcNet.slnf` 与 `src/DDEN.LoongNovaCharacter/DDEN.LoongNovaCharacter.csproj` Release 构建 0 警告 0 错误；`DDEN.Build.slnf` 因本机正在运行的 `DDEN.ServerManager` 锁定 `dist/ServerManager-v1.0.3-beta` 无法原位复制，改用临时 `ServerManagerDistDir` 验证 0 警告 0 错误；离线检查通过：`BootstrapClientTests` 53、`ManagerLocalizationTests` 1479、`ManagerPolicyTests` 75、`ModInterceptionTests` 182（netfx 221）、`ModManagerTests` 91、`PerfEnhancerTests` 409（本机 artifacts 缺少 5.5.3～5.5.5 发布 DLL，版本专项跳过）、`PerfEnhancerHookTests/run-netfx.ps1` 78、`PerfTrackerTests` 165570、`ReducerTests` 78。未发布、未打包、未推送。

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
