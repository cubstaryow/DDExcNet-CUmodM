# DS Tool Extension 维护说明

本目录是独立外部模组，继承仓库操作与授权边界；DDEN 内部模块的 Shared 日志、接口和 UI 要求不适用于这里。保持程序集/插件名 `DS Tool Extension`、GUID `com.dstool.extension`、版本 **1.9.11**。不得为接管配置而强制引入 DDEN 公共层。

## 文件入口

- `Plugin.cs`：生命周期、CCL 物品注册、配置与 public static `DdenBridge`（`DdenConfig/DdenTitle/DdenSummary/DdenSetLanguage/DdenLocalize/DdenDocs`）。
- `DrillLoopSound.cs`：重型钻机同款循环音效（`drillLoop`），手持且攻击时播放。
- `DawnDrillBattery.cs`：黎明重构钻机装/卸龙源心量卡的本地补丁（装入绕过 Large 上限；卸下用 CCL `CustomInstantiate` 生成自定义电池并交给钻机所属玩家）。
- `DawnDrillBatteryServerFix.cs`：1.9.11 起，Together 存在时用反射给 `Together.PlayerCamera_TryPerformInventoryAction_MultiplayerPatch.Server_ItemBatteryManipulation` 加前缀。Together 原处理器用 `Resources.Load(batteryType)` 生成被卸下的电池，自定义心量卡会抛异常并使服务端保留电池、心量卡弹回钻机；本前缀只在“卸下 + 黎明重构钻机 + 龙源心量卡”时接管，克隆 reader 读取（不改原 reader），按原流程做玩家/可达校验，用 CCL 生成心量卡交给 `pb.body`，再 `UnloadBattery(true)`。其余情况原样放行。`ItemSync` 为 internal，用反射调用；仅在 `BeltShotgunNetwork.Available` 时由 `Plugin.Update` 驱动安装。
- `NetState.cs`：联机状态判定（Together 客机检测）的唯一实现，其它文件不要再写第二份。
- `AmmoBeltPatches.cs`：子弹带白名单规则（`AmmoBeltRules.Fits`）与 `CanHoldItem`/`LoadItem` 补丁、容器→Item 缓存。
- `zh-CN.json` / `EN.json`：CCL 本地化覆盖（`item` 分节，`<id>` 与 `<id>dsc`）。
- `figure/Experimental Ti-alloy drill.png`：物品图标（30×30）。
- [README.md](README.md)：玩家说明；[CHANGE.md](CHANGE.md)：变更记录。
- `bin/`、`obj/`、`dist/` 为本地生成文件，不提交。

## 依赖与配置

- 硬引用 CUCoreLib（必需）；游戏、BepInEx、HarmonyX 由仓库 `Directory.Build.props` 提供；多人为 CCL/Together 既有行为。
- 无 DDEN 时仍可用 BepInEx 配置；已有 DDEN 时通过 L1 桥交配置与双语文本，不实现 `IDdenModule`、不提供 `DdenDraw`。
- 物品注册走 `ItemRegistry.Register`；图标走 `AssetLoader.LoadSpriteFromPluginFolder`；文本走 CCL 的 `LocaleRegistry` + Lang JSON。

## 不变量

1. 物品 id 保持 `ExperimentalTi-alloydrill`；改名需同时改 Lang JSON 的键。
2. 数值以 README 表为准；`useAction` 的 `physicalSwing=false`、`staminaUse=0`、`piercing=false`、`attackAnim=null`、`swingSounds` 空与重型钻机一致。
3. 循环音效只在本端手持且攻击时播放，不向其它端广播；音量/音调渐弱逻辑与原生 `heavydrill` 一致。
4. 中英文本只走 `zh-CN.json` / `EN.json`；`Locale.LoadLanguage` 后更新 `Item.GlobalItems` 的 `fullName/description`，不改配置身份。
5. DDEN 配置页按普通项显示（`DdenConfigMetadata` 的 `experimental=false`）；双语通过 `DdenLocalize`，不改变 cfg 键。

## 构建与检查

从本目录执行，继承仓库 `Directory.Build.props`；换游戏路径使用 `-p:GameDir=...`：

```powershell
dotnet build "DS Tool Extension.csproj" -c Release -m:1 -nodeReuse:false -p:DeployOnBuild=false
```

真实游戏验收需覆盖：物品出现、攻击数值/耗电、循环音效、中英切换、多人主机/客机。

本文件保留独立模组的技术约束。协作方式见 [根目录 agent.md](../../../agent.md)，个人工作约定按协作者身份选择 `agent/` 中的对应文件。

































