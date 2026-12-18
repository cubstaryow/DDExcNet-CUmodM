# 提交、推送与本机发布

## 分支和授权

- `dev` 用于当前开发，`master` 用于已验收内容；远端为 `origin`。操作前先核对实时状态，保留其他协作者未提交的改动。
- 只暂存本次相关文件，不使用无差别 `add`、`reset` 或 `clean`，不覆盖其他协作者的工作。
- `git push`、打 tag、创建或修改线上 Release、上传附件、向游戏目录部署，都必须获得龙主当次的明确授权；上一次的授权不自动延续。
- `bin/obj/dist/artifacts/decomp/backup` 以及真实存档不进入提交。`agent/` 下其他协作者的说明不擅自改写；不 force push、不改 remote、不替龙主合并 `master`。
- 不启动、不停止游戏；自检标记（`BepInEx/config/cumod.selftest`、`cumod.uitest`、`cumod.cfgtest`）只用于龙主明确授权的测试实例，用完即清。

## 只构建，不部署

```powershell
dotnet build DDExcNet.slnf -c Release -m:1 -nodeReuse:false -p:DeployOnBuild=false -p:UseSharedCompilation=false -p:NuGetAudit=false
```

- `DDExcNet.slnf`（8 个发布组件项目）与 `DDEN.Build.slnf`（14 个自有项目，含减速器、ModLoader、专服与转接）都是 `CUmod.slnx` 的筛选器；项目清单只在 `CUmod.slnx` 维护，外部模组保留在 `CUmod.slnx` 中但不随套件发布。
- `./scripts/build.sh Release`（Git Bash）默认只构建 `DDEN.Build.slnf`，不部署。只有显式 `--deploy` 才把五个核心 DLL（Shared、管理器、MPfix、性能跟踪器、存档编辑器）复制到游戏 `BepInEx/plugins/DDEN/`，且游戏必须已经退出；`--servermanager-only` 只构建专服工具及其依赖。
- 构建不写游戏目录，也不改真实存档或配置；打包产物同样不自动部署。

## 套件发布

套件版本独立于各组件版本。`scripts/package-suite.ps1` 必须显式传入 `-Version <套件版本>`，不从任何组件推导。

1. **版本**：本次有改动的组件各自升补丁号；落点包括 csproj 的 `Version`、`BepInPlugin` 数字版本、管理器 `ModuleVersionCatalog`、离线断言以及 README／docs。未改动的组件不升号。alpha/beta 只保留在发行元数据与模块显示中，`BepInPlugin` 使用数字版本。
2. **构建**：先完成 Release 构建（不部署游戏目录）；ModLoader、ServerManager 与 ModManager 单文件各自按项目说明构建或发布。
3. **打包**：`pwsh scripts/package-suite.ps1 -Version <套件版本> -SkipBuild`（仅当刚完成对应 Release 构建）。产出：
   - GitHub：`DDEN-Suite-v<版本>.zip`、`DDEN-Perf-v<版本>.zip`、`DDEN-ServerManager-v<版本>.zip`；
   - Nexus：`DDEN-Suite-v<版本>-Nexus.zip`（不含龙域武库）、`DDEN-LoongNova-v<版本>-Nexus.zip`；
   - 清单：`dist/MANIFEST-v<版本>.txt`。
   - 脚本不会自动收集 `DDEN.ModManager.exe`：手动复制为 `dist/DDEN.ModManager-v<组件版本>.exe`，并在 MANIFEST 补一行（大小 + SHA256）。
   - `docs/release/INSTALL.md` 必须存在且已更新（脚本会把它复制为专服包 README）。
4. **发布说明**：`dist/RELEASE-v<版本>.md` 与 `docs/release-page.md` 保持同步（后者不含 SHA256 段）；版本号、包名、组件表必须与产物一致。
5. **校验**：解压每个 zip，逐文件与对应 Release 产物比对 SHA256（含 ServerManager 包内 README ↔ `docs/release/INSTALL.md`）；重算 zip／exe 的 SHA256 写入 MANIFEST 与 RELEASE；核对各 DLL 的程序集／产品版本与 csproj 声明一致。离线检查见 [development.md](development.md)；`SteamBridgeTests` 本机已知卡在本地回环 `bounded loopback completion`，失败时如实记录为环境问题，不得写成通过。
6. **线上操作**：推送分支、创建 tag、发布 Release、上传附件都必须另行获得龙主当次明确授权；默认只做本地产物。

旧的 `scripts/release.ps1` 是单包发布流程，与当前套件分包不一致；套件发布以 `scripts/package-suite.ps1` 为准。

## 已撤回功能与历史记录

- v1.7.1 起移除并放弃「玩家离场物品剔除广播」（用户实测无效）。原功能仅备份在 `decomp/backup-ghostitems/`，不编译、不打包、不提交，也不列入后续验收；原版背包保存／重连流程由 Together 负责。
- 激进上报、穿戴兜底等机制已移除，仅作历史记录，不再作为当前能力。
- 旧版本发布包、测试结果和文案只用于追溯，不套用到当前版本。当前行为以 [features.md](features.md) 为准，变更与验证记录见 [CHANGE.md](../CHANGE.md)。
