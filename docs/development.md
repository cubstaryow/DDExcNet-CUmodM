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
CUCharacterLib/                 独立角色库 Git 子模块
src/DDEN.LoongNovaCharacter/      龙裔扩展角色（依赖 CUCharacterLib 与 DDEN.LoongNova）
src/DDEN.tools/DDEN.NetPerfTracker/          性能跟踪器
src/DDEN.tools/DDEN.NetPerfTracker.Enhanced/ 性能跟踪器增强（可选）
src/DDEN.tools/DDEN.reducer/                 减速器（不随套件插件包发布）
src/DDEN.tools/DDEN.ModLoader/               前置模组入口登记／观察／试验调度，装在 patchers
src/外部mod/                      独立外部模组（DS Tool Extension、Embedded Shrapnel Overhaul、EMI-CCL-Fix 等），各自维护文档／检查／许可
tools/                            跨模块及 DDEN 组件的离线检查
scripts/                          本机构建、套件打包与发布脚本
docs/                             当前说明、接入协议与历史记录
```

`bin/obj/dist/artifacts/decomp/backup` 为本地生成／参考目录，忽略而不上传；不为了整理工作区删除龙主的历史包、日志或反编译文件。独立模组的检查工具保存在自己的目录中；其余工具仍按模块分组。

项目根目录为 `L:\github\game\CUmod`；反编译参考放 `decomp`，文档放 `docs`，`agent` 为协作说明目录。套件产物（zip 与 `MANIFEST-v<套件版本>.txt`）输出到 `dist/` 根目录；专服输出目录形如 `dist/ServerManager-v<组件版本>/`。`bin/obj` 仅为构建中间目录。

## 本机环境

- 游戏：`L:\SteamLibrary\steamapps\common\Casualties Unknown`；路径可通过 `Directory.Build.props`或 `-p:GameDir=...`覆盖。
- Unity 2022.3.62f3／Mono是引擎与运行时信息，不是游戏产品版本号。目标netstandard2.1，BepInEx 5、游戏自带HarmonyX和Newtonsoft.Json。
- .NET SDK 10使用 `DDExcNet.slnf`（`CUmod.slnx` 的筛选器）构建发布组件；`CUmod.slnx` 是包含外部模组的整仓开发入口，项目清单只在该处维护。Shared以外的插件不得硬引用Together或QoL；独立外部模组的具体依赖由各自项目说明维护，本次不作校对。
- 当前联机核对目标为Together 5.5.9、CUCoreLib 1.2.1（1.2／1.1 兼容）。只有对本机安装文件及明确测试过的接口作结论，更新后重新检查。

## 只构建

从仓库根目录执行：

```powershell
dotnet build DDExcNet.slnf -c Release -m:1 -nodeReuse:false -p:DeployOnBuild=false
```

减速器（`src/DDEN.tools/DDEN.reducer/`）、ModLoader（`src/DDEN.tools/DDEN.ModLoader/`）、ServerManager 等不在 `DDExcNet.slnf` 发布组件内；开发解决方案 `CUmod.slnx` 与 `DDEN.Build.slnf` 已包含它们，可分别用对应 csproj 或 `DDEN.Build.slnf` 构建。`src/DDEN.LoongNovaCharacter/` 由 `CUmod.slnx` 收录并依赖外部 `CUCharacterLib`，不在默认构建筛选器中，先在根目录执行 `git submodule update --init CUCharacterLib`，再单独构建其 csproj。

可选前置单独构建 `src/DDEN.tools/DDEN.ModLoader/DDEN.ModLoader.csproj`，同样使用 Release 和 `DeployOnBuild=false`。它只包含自有代码，交付 DLL 应放 `BepInEx/patchers`；减速器与管理器仍放 `plugins`。默认不自动部署或修改真实配置。ModLoader 只在已核对的加载器／Unity 核心 MVID 与 IL 形状下接管，解析不符时跳过，保持原加载；实际原生绑定与冷启动仍以实机表现为准，托管 Unity 夹具不能替代。

`DeployOnBuild`默认false；单纯构建不应写游戏目录。中文路径项目与嵌套检查项目已纳入解决方案／相对引用。DDEN组件均在各自csproj维护独立版本，不再使用DdenVersion统一属性：Shared 2.0.6（API v1）、管理器2.1.6、MPfix 1.9.5、性能跟踪器2.3.3、增强0.2.3-alpha、存档编辑器2.0.3-beta、UnitListMgr 1.0.0-beta、LoongNova 1.2.9。Alpha/beta的加载器声明使用数字版，发行元数据及模块显示保留alpha/beta标记；外部模组版本不变。产品版本、两个适配最低要求和API代际见[版本契约](component-versions.md)。

## 部署与改名迁移

`build.sh`是Bash脚本，不能用 `pwsh scripts/build.sh`运行。在Git Bash等Bash环境执行：

```bash
./scripts/build.sh Release
./scripts/build.sh Release --servermanager-only
./scripts/build.sh Release --deploy --no-saveeditor
```

`scripts/build.sh` 使用 Git Bash，默认只构建 `DDEN.Build.slnf` 的14个自有项目，不部署。`DDEN.Build.slnf` 与 `DDExcNet.slnf` 都是 `CUmod.slnx` 的筛选器，项目清单只在 `CUmod.slnx` 维护；外部模组保留在 `CUmod.slnx` 中但未纳入默认构建，避免外部项目硬编码依赖路径阻塞自有组件。`GAME_DIR` 环境变量可覆盖游戏依赖位置。`--servermanager-only` 只构建独立工具及四个依赖；工具自动输出 `dist/ServerManager-v1.0.3-beta/`，包含 exe、工具 DLL、deps/runtimeconfig 和 SteamBridge、Shared、Isolation、ServerManager.Support 四个自有 DLL，共8个文件，不包含第三方 DLL。

显式 `--deploy` 才部署 Shared、管理器、MPfix、性能跟踪器、存档编辑器五个核心产物；`--no-saveeditor` 跳过编辑器部署，保留已安装文件。独立工具与转接插件通过服务器管理器配置，不混入核心部署。**等待用户游戏退出后再部署，不为部署强制结束进程**。部署目录为 `BepInEx/plugins/DDEN/`，不删除旧文件，不操作其它作者插件。

套件发布由 `scripts/package-suite.ps1` 完成：GitHub 三包（Suite 含 Shared、管理器、MPfix、UnitListMgr、SaveEditor、LoongNova；Perf 含跟踪器与增强；ServerManager 含专服工具与 Support／SteamBridge／Isolation 等）和 Nexus 两包（Suite 不含龙域武库；龙域武库单独包），以及 MANIFEST。`docs/release/INSTALL.md` 会作为专服包 README；配置、存档、第三方依赖和游戏文件不打包。详情见 [工作流程](workflow.md)。

## 离线检查

仓库项目默认使用 Release，显式选择 Debug 会报错。使用 PowerShell 7.2 或更高版本，从仓库根目录执行以下命令。

```powershell
pwsh -File tools/run-tests.ps1 -List
pwsh -File tools/run-tests.ps1
pwsh -File tools/run-tests.ps1 -Filter 'Manager*'
pwsh -File tools/run-tests.ps1 -Full
```

默认 10 项核对游戏与模组程序集、多人接口、外骨骼及流体补丁、加载器、性能增强、Steam 转接和专服支持。指定 `-Filter` 可直接运行可选项。`-Full` 包含保留的模块回归、完整龙域检查和 Harmony 夹具。用 `-Full -List` 查询实际清单。`ApiSurfaceDump` 单独导出 API 清单，素材优化脚本独立使用。

默认构建 Release 且关闭部署。已有最新产物可传 `-NoBuild`，NetFx 夹具仍单独编译。本地依赖齐全但网络不可用时，`-Offline` 关闭本次 NuGet 审计和共享编译器，不阻止缺包时的还原请求。可用 `-GameDir` 和 `-QolPath` 指定安装路径。报告和日志在 `tools/obj/test-results/`，失败或超时返回非零。检查不会启动游戏，不要用真实存档做写入夹具。

### 清理构建输出

```powershell
pwsh -File scripts/clean.ps1
pwsh -File scripts/clean.ps1 -Scope Tools
pwsh -File scripts/clean.ps1 -Scope All
```

默认只预览旧 Debug 目录。`Tools` 选择工具项目的 bin、obj 及测试报告，`All` 额外选择自有 DDEN 项目的 bin、obj。确认清单后追加 `-Apply` 才会删除选中目录内的全部文件，包括手工放入的文件。请先结束构建。脚本跳过外部模组、子模块、dist 和游戏目录，遇到受版本管理的文件或链接会中止。

## 游戏内与多人验收

已有自检入口是 `BepInEx/config/cumod.selftest`、`cumod.uitest`、`cumod.cfgtest`。这些会让插件执行自检或自动翻页面；仅在用户授权的测试实例中使用，完成后清除标记，不能把它们留给日常游戏。

离线检查通过后，涉及联机或游戏内显示的后续改动仍需按影响范围做真实双端验证：例如主机开无芯片／客机仍有芯片、世界倍率与近战三分支、名称字库。记录主客机版本、开关、复现步骤与日志；不以离线检查替代实机确认。

当前联机核对目标为 **Together 5.5.9**（保留 5.5.5／5.5.6／5.5.8 兼容）。
