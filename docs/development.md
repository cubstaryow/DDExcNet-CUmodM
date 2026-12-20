# 工作区、构建与检查

## 目录职责

```text
README.md                         玩家入口
AGENTS.md                         给工具发现用的简短协作索引
CHANGE.md                         当前版本变更与验证记录
agent.md                          多协作者公共协作说明
agent/agent-<协作者标识>.md         不同协作者的 agent 工作说明
src/DDEN.Shared/                  DDEN 公共层
src/DDEN.ExAPP/                   ServerManager、SteamBridge、ServerManager.Support、DualProcess.Isolation
src/DDExcNet.CUmodM/              管理器
src/DDEN.MPfix/                   多人修复
src/DDEN.SaveEditor/              存档编辑器
src/DDEN.UnitListMgr/             物品工具
src/DDEN.LoongNova/               龙域武库
src/DDEN.LoongNovaCharacter/      龙裔扩展角色（依赖 CUCharacterLib 与 DDEN.LoongNova）
src/DDEN.tools/DDEN.NetPerfTracker/          性能跟踪器
src/DDEN.tools/DDEN.NetPerfTracker.Enhanced/ 性能跟踪器增强（可选）
src/DDEN.tools/DDEN.reducer/                 减速器（不随套件插件包发布）
src/DDEN.tools/DDEN.ModLoader/               前置模组入口登记／观察／试验调度，装在 patchers
src/外部mod/                      独立外部模组（ET-Fix、DS Tool Extension、Embedded Shrapnel Overhaul 等），各自维护文档／检查／许可
tools/                            跨模块及 DDEN 组件的离线检查
scripts/                          本机构建、套件打包与发布脚本
docs/                             当前说明、接入协议与历史记录
```

`bin/obj/dist/artifacts/decomp/backup` 为本地生成／参考目录，忽略而不上传；不为了整理工作区删除龙主的历史包、日志或反编译文件。独立模组的检查工具保存在自己的目录中；其余工具仍按模块分组。

项目根目录为 `L:\github\game\CUmod`；反编译参考放 `decomp`，文档放 `docs`，`agent` 为协作说明目录。套件产物（zip 与 `MANIFEST-v<套件版本>.txt`）输出到 `dist/` 根目录；专服输出目录形如 `dist/ServerManager-v<组件版本>/`。`bin/obj` 仅为构建中间目录。

## 本机环境

- 游戏：`L:\SteamLibrary\steamapps\common\Casualties Unknown`；路径可通过 `Directory.Build.props`或 `-p:GameDir=...`覆盖。
- Unity 2022.3.62f3／Mono是引擎与运行时信息，不是游戏产品版本号。目标netstandard2.1，BepInEx 5、游戏自带HarmonyX和Newtonsoft.Json。
- .NET SDK 10使用 `DDExcNet.slnf`（`CUmod.slnx` 的筛选器）构建发布组件；`CUmod.slnx` 是包含外部模组的整仓开发入口，项目清单只在该处维护。Shared以外的插件不得硬引用Together或QoL；ET-Fix还不得硬引用DDEN公共层；外部模组的具体依赖由各自项目说明维护，本次不作校对。
- 当前联机核对目标为Together 5.5.9、CUCoreLib 1.2.1（1.2／1.1 兼容）。只有对本机安装文件及明确测试过的接口作结论，更新后重新检查。

## 只构建

从仓库根目录执行：

```powershell
dotnet build DDExcNet.slnf -c Release -m:1 -nodeReuse:false -p:DeployOnBuild=false
```

减速器（`src/DDEN.tools/DDEN.reducer/`）、ModLoader（`src/DDEN.tools/DDEN.ModLoader/`）、ServerManager 等不在 `DDExcNet.slnf` 发布组件内；开发解决方案 `CUmod.slnx` 与 `DDEN.Build.slnf` 已包含它们，可分别用对应 csproj 或 `DDEN.Build.slnf` 构建。`src/DDEN.LoongNovaCharacter/` 由 `CUmod.slnx` 收录并依赖外部 `CUCharacterLib`，不在默认构建筛选器中，单独构建其 csproj。

可选前置单独构建 `src/DDEN.tools/DDEN.ModLoader/DDEN.ModLoader.csproj`，同样使用 Release 和 `DeployOnBuild=false`。它只包含自有代码，交付 DLL 应放 `BepInEx/patchers`；减速器与管理器仍放 `plugins`。默认不自动部署或修改真实配置。ModLoader 只在已核对的加载器／Unity 核心 MVID 与 IL 形状下接管，解析不符时跳过，保持原加载；实际原生绑定与冷启动仍以实机表现为准，托管 Unity 夹具不能替代。

`DeployOnBuild`默认false；单纯构建不应写游戏目录。中文路径项目与嵌套检查项目已纳入解决方案／相对引用。DDEN组件均在各自csproj维护独立版本，不再使用DdenVersion统一属性：Shared 2.0.5（API v1）、管理器2.1.5、MPfix 1.9.5、性能跟踪器2.3.3、增强0.2.3-alpha、存档编辑器2.0.3-beta、UnitListMgr 1.0.0-beta、LoongNova 1.2.8。Alpha/beta的加载器声明使用数字版，发行元数据及模块显示保留alpha/beta标记；外部模组版本不变。产品版本、两个适配最低要求和API代际见[版本契约](component-versions.md)。

## 部署与改名迁移

`build.sh`是Bash脚本，不能用 `pwsh scripts/build.sh`运行。在Git Bash等Bash环境执行：

```bash
./scripts/build.sh Release
./scripts/build.sh Release --servermanager-only
./scripts/build.sh Release --deploy --no-saveeditor
```

`scripts/build.sh` 使用 Git Bash，默认只构建 `DDEN.Build.slnf` 的14个自有项目，不部署。`DDEN.Build.slnf` 与 `DDExcNet.slnf` 都是 `CUmod.slnx` 的筛选器，项目清单只在 `CUmod.slnx` 维护；外部模组保留在 `CUmod.slnx` 中但未纳入默认构建，避免外部项目硬编码依赖路径阻塞自有组件。`GAME_DIR` 环境变量可覆盖游戏依赖位置。`--servermanager-only` 只构建独立工具及四个依赖；工具自动输出 `dist/ServerManager-v1.0.3-beta/`，包含 exe、工具 DLL、deps/runtimeconfig 和 SteamBridge、Shared、Isolation、ServerManager.Support 四个自有 DLL，共8个文件，不包含第三方 DLL。

显式 `--deploy` 才部署 Shared、管理器、MPfix、性能跟踪器、存档编辑器五个核心产物；`--no-saveeditor` 跳过编辑器部署，保留已安装文件。独立工具与转接插件通过服务器管理器配置，不混入核心部署。**等待用户游戏退出后再部署，不为部署强制结束进程**。部署目录为 `BepInEx/plugins/DDEN/`，不删除旧文件，不操作其它作者插件。

CageFix现名 `ET-Fix.dll`。原GUID `com.dden.heatingcagefix`、cfg、存档键与网络频道保留。当前构建脚本不部署或清理外部模组；旧名迁移由用户退出游戏后单独处理。

套件发布由 `scripts/package-suite.ps1` 完成：GitHub 三包（Suite 含 Shared、管理器、MPfix、UnitListMgr、SaveEditor、LoongNova；Perf 含跟踪器与增强；ServerManager 含专服工具与 Support／SteamBridge／Isolation 等）和 Nexus 两包（Suite 不含龙域武库；龙域武库单独包），以及 MANIFEST。`docs/release/INSTALL.md` 会作为专服包 README；配置、存档、第三方依赖和游戏文件不打包。详情见 [工作流程](workflow.md)。

## 离线检查

通用流程先显式构建，再用 `--no-build` 运行；这样便于控制串行构建，并清楚区分编译与检查结果。大多数检查在运行时会读取对应组件的 Release 产物或本机游戏 DLL（路径由 `Directory.Build.props` 的 `GameDir` 覆盖），因此先执行一次 `dotnet build DDExcNet.slnf ...`，否则 Cecil／反射读取可能失败。检查不会启动游戏或 Unity；`tools/` 不在 `CUmod.slnx` 中，不会被整解决方案顺带构建。

```powershell
dotnet build tools/HostAuthorityTests/HostAuthorityTests.csproj -c Release -m:1 -nodeReuse:false -p:DeployOnBuild=false
dotnet run --no-build --project tools/HostAuthorityTests/HostAuthorityTests.csproj -c Release
```

### CoreCLR 控制台检查

| 工具 | 覆盖范围 |
| --- | --- |
| `HostAuthorityTests` | 临时配置层、本机恢复与有界同步 |
| `MPfixSafetyTests` | 生成兜底、依赖、身份与名称安全约束、已安装 API 契约与 IL 边界 |
| `TemplateRecoveryTests` | 失效模板驱逐／重建／冷却与 CCL 契约 |
| `UnifiedNameTests` | 名称显示规则／缓存、聊天与医疗标签、中文逻辑（假 Harmony） |
| `NameFontTests` | 游戏字库策略、Unicode 缺字与恢复 |
| `ManagerPolicyTests` | F11 向前避让、F12 保留、真实 BepInEx 旧配置清理、统一日志出口／详细程度、模块默认开关和实际版本声明 |
| `ManagerLocalizationTests` | 双语目录／格式参数、原配置身份及控件、规范化显示标记、旧 L1 反射签名、外部语言桥、导航与折叠高度 |
| `EditorTests` | 原始字段保留、物品附加属性、容量与保存边界 |
| `RuntimeReadinessTests` | Shared.Mp 就绪标志 fail-closed、注册／发送／角色判定 |
| `UnitListTests` | 物品资料、生成请求／规则／账本、筛选与轮盘布局 |
| `PerfTrackerTests` | 性能采样、分帧清点、告警与日志逻辑，切换语言保留事件和原始日志证据 |
| `PerfEnhancerTests` | 完整帧计时账本、缺失方法、异常结束／嵌套计时、反射桥及本机 Together 入口（先构建增强模块） |
| `ModManagerTests` | 模组管理器压缩包安装／更新／扫描／导出／启用集合 |
| `LoongNovaTests` | 龙域武库全量回归：弹药、蓄能、腰带、医疗、进度、遗迹、维护、本地化与 IL 约束；读 Release 产物与游戏 DLL |
| `LoongNovaExoTests` | 动力外骨骼电源／网络租约／存档／视觉拟合；`--assembly-checks` 可读游戏 DLL 与插件 |
| `LoongNovaFluidCheck` | 流体补丁目标方法、参数名与类型核对（加载游戏 DLL 与已构建的 LoongNova.dll；可传目录参数） |
| `SteamBridgeTests` | 桥协议／可靠队列／接收缓冲／大厅策略／MP 适配／本地加入名；需游戏目录，本地回环已知卡在 `bounded loopback completion`（环境问题），可加 `--skip-loopback` 跳过该段 |
| `DualProcessTests` | 配置／存档隔离与同步事务的 IL 重写与文件规划；需传游戏目录 |
| `BootstrapClientTests` | 前置控制桥 JSON 边界及许可一次性恢复／拒绝／撤销，不重授运行时已撤销许可 |
| `ReducerTests` | 减速器线程观察／编译范围与已移除协调适配器缺失；读 Release reducer DLL |
| `QolContractCheck` | 用 Cecil 静态核对专服 Support 反射用到的 QoL 成员；命令行传入目标 QoL 程序集路径 |

### 真实 Harmony 夹具（Windows .NET Framework）

这些夹具使用游戏自带 HarmonyX 与自有 mock，经 SDK 的 Roslyn 编译为 .NET Framework 4.8 可执行文件；**不要用 CoreCLR 的 `dotnet run` 代替**。它们不加载 Assembly-CSharp、不启动 Unity，脚本支持 `-GameDir`（默认本机游戏目录）。

| 工具 | 覆盖范围 |
| --- | --- |
| `ChineseHookTests/run-netfx.ps1` | 中文 Get 的只读引用参数、UI 标签出参和字体回调的真实 Harmony 绑定 |
| `ModInterceptionTests/run-netfx.ps1` | 通用前置层：创建前登记、实例隔离、原生回调延期、异常／外来补丁回退；CoreCLR 侧另有能力扫描与纯预算检查 |
| `PerfEnhancerHookTests/run-netfx.ps1` | 深层计时钩：调用顺序、异常原对象传播、其他补丁跳过决定、仅撤下自身钩子 |
| `ServerSupportTests/run-netfx.ps1` | QoL 专服钩子／槽位事务／构建校验／角色守卫与隔离 Patcher／ProfileRuntime |
| `DedicatedLesTests/run-netfx.ps1` | `DedicatedLesOrder` 真实 Harmony 顺序与资源保留 |
| `SteamBridgeHookTests/run-netfx.ps1` | SteamBridge 真实 Harmony：菜单、PersonaExchange、RelayLatency |
| `LoongNovaJiahaoTests/run-netfx.ps1` | 嘉豪物品别名与控制台指令的 Harmony 领取／奖励／存档权限 |
| `LoongNovaNutritionTests/run-netfx.ps1` | 营养品质规则、储备状态、固体食物估值／分类 |
| `LoongNovaProgressionTests/run-netfx.ps1` | locale／熔炼／配方解锁补丁、CraftCommit 鉴权、SaveProvider |
| `LoongNovaRelicTests/run-netfx.ps1` | `RelicPlacementBatch` 地形批次、MP 队列上限、异常清理 |
| `LoongNovaShieldTests/run-netfx.ps1` | 护盾规则／格挡／射线／爆炸／近战／姿态／MP 过滤 |
| `LoongNovaSpatialTests/run-netfx.ps1` | 微空间箱／充电器、钻取舱、胶囊膜、护盾资源、衰变守卫 |
| `LoongNovaTacticalTests/run-netfx.ps1` | 战术护目镜与狙击炮瞄准补丁：镜头／遮罩／夜视／声波 |
| `LoongNovaExoTests/run-claw-netfx.ps1` | 动力外骨骼爪套的真实 IL／Harmony 检查 |

### 工具与外部模组检查

- `ApiSurfaceDump`：导出程序集 public API 清单，供版本间 diff 查找破坏性变更（工具，不是测试）。
- `HarmonyPrefixOrderProbe`：验证两个 prefix 中高优先级返回 false 后低优先级是否仍执行（探针，不是测试）。
- [ET-Fix 检查](../src/外部mod/ET-Fix/tests/HeatingCageFixTests)：腐坏／配方／保存／网络状态与实际 L1 扫描，Unity 和传输边界模拟。

检查程序可能读取本机已安装程序集，但真实存档测试必须显式说明输入、只读或副本行为。不能默认把用户存档当写入测试夹具。检查依赖的 Shared 仅用于验证管理器接入，不会成为外部模组的发布依赖。离线检查模拟 Unity／传输／网络边界，不能替代游戏内实际确认。

## 游戏内与多人验收

已有自检入口是 `BepInEx/config/cumod.selftest`、`cumod.uitest`、`cumod.cfgtest`。这些会让插件执行自检或自动翻页面；仅在用户授权的测试实例中使用，完成后清除标记，不能把它们留给日常游戏。

离线检查通过后，涉及联机或游戏内显示的后续改动仍需按影响范围做真实双端验证：例如主机开无芯片／客机仍有芯片、世界倍率与近战三分支、名称字库。记录主客机版本、开关、复现步骤与日志；不以离线检查替代实机确认。

当前联机核对目标为 **Together 5.5.9**（保留 5.5.5／5.5.6／5.5.8 兼容）。
