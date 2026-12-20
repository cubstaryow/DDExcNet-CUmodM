# 源码局部约束

遵守 [根协作约定](../agent.md)，并按协作者身份阅读 `agent/` 中对应的工作说明。DDEN组件版本独立，产品版本与API代际分别维护，见[版本契约](../docs/component-versions.md)；结构与构建见 [development.md](../docs/development.md)。

| 目录 | 职责 |
| --- | --- |
| `DDEN.Shared` | 模块契约、配置绘制、兼容、反射／联机桥、存档编解码与日志 |
| `DDEN.ExAPP/DDEN.SteamBridge` | 实验性同机 Steam 转接；本机菜单入口、房间权限与 SteamID 存档适配。Gateway 保持 MP 客户端，各远端独立转发到专服；朋友端不改协议；仅核对的 Together 5.5.5／5.5.6／5.5.8／5.5.9 MVID，真实 Steam 多人尚待验收 |
| `DDEN.ExAPP/DDEN.ServerManager` | 独立 Windows 专服文件管理器；建立／同步、配置桥插件与手动启动；构建输出独立 dist/ServerManager-v版本目录 |
| `DDEN.ExAPP/DDEN.ServerManager.Support` | 随工具附带的专服专项插件，配置时只装 server/BepInEx/plugins/DDENServerManager；QoL 多槽位保存／加载和单机档 SteamID 归属适配，固定构建核验，沿用原格式；专服跳过本地角色存活／站立检测，保留槽位事务保护 |
| `DDEN.ExAPP/DDEN.DualProcess.Isolation` | 专服副本的独立配置／存档路径隔离前置组件 |
| `DDExcNet.CUmodM` | 管理器窗口、路由、输入隔离 |
| `DDEN.LoongNova` | 龙域武库（LoongNova，龙化装备包）：龙灼线束、龙源心量卡、重力腰带、龙化工具／配方与CCL联机适配 |
| `DDEN.MPfix` | 多人修复、可选主机配置与娱乐分支 |
| `DDEN.SaveEditor` | 存档工作副本、图形化编辑与保存 |
| `DDEN.LoongNovaCharacter` | 龙域武库龙裔扩展角色：依赖 CUCharacterLib（角色注册/图鉴/存档/联机）与 DDEN.LoongNova（运行时反射），GUID／角色 ID／存档身份保持不变 |
| `DDEN.tools/DDEN.NetPerfTracker` | 只读性能采样／图表／日志，无Harmony补丁 |
| `DDEN.tools/DDEN.NetPerfTracker.Enhanced` | 独立可选深层诊断，承载Together／LES／物体更新的纯计时Harmony钩子，默认关闭 |
| `DDEN.tools/DDEN.reducer` | 减速器：只保留 ModLoader 查看／控制与 CPU 线程状态；无 MP 依赖或游戏逻辑补丁；旧 GUID／配置身份保留 |
| `DDEN.tools/DDEN.ModLoader` | 独立BepInEx 5.x前置组件，安装到patchers；在普通插件创建前自动登记托管更新入口，观察及有界调度默认关闭。无Shared／Together硬引用，不作为普通插件加载，不修改磁盘DLL |
| `外部mod/ET-Fix` | 独立ET加热笼修复，专属文档及检查在其目录内 |
| `外部mod/JDI-DDEN` | 独立工具撬石果修复，专属文档及检查在其目录内 |
| `外部mod/DS Tool Extension` | 独立工具扩展（CCL 物品），专属文档在其目录内 |
| `外部mod/CUCharacterLib` | 独立自定义角色库（CCL 底座、模板物种 + 身份叠加、图鉴 UI、存档/联机兼容）；API 文档见 [docs/cucharacterlib-api.md](../docs/cucharacterlib-api.md)，不随 DDEN 套件发布 |

DDEN内部模块引用Shared，实现IDdenModule并在DdenHub登记；所有功能页交给管理器，不再提供独立窗口或独立面板按键。物品生成轮盘是操作入口，保留快捷键。详细日志开关只在管理器绑定；有性能跟踪器时统一使用跟踪器日志通道。统一DdenUI控件、图标比例、输入隔离与日志通道，生命周期／绘制异常留痕。跨Together／QoL与其它DDEN模块用反射或契约，不硬引用其程序集。

SteamBridge 按用户要求另在本机 MP 连接菜单嵌入“Steam 转接专服”入口，复用同一 DdenUI 卡片页，不新增窗口／快捷键，不改变朋友端服务器类型或协议。

前置Bootstrap是用户要求的加载阶段例外，不引用Shared或登记普通模块；通过版本化反射桥交由reducer绘制。默认只建有限目录，观察才安装纯计时，调度另需总开关与逐入口许可。FixedUpdate、识别到的物理／网络／输入／时间依赖及未知外来Harmony补丁只观察；不排队重放回调，不修改加载顺序或后台调用Unity。未知能力不代表延期安全，不能宣称已统一优化全部模组。

独立外部模组不套用内部模块的Shared依赖要求，参照 [ET修复约束](外部mod/ET-Fix/AGENTS.md)，用L1桥交配置即可。

新增或修改功能时先核对 [features.md](../docs/features.md) 的不变量，更新配置短说明、DdenDocs、玩家说明及相关技术文档，记录已验证和未验证范围。保持cfg键／网络协议／存档字段稳定；显示翻译不得改变逻辑身份。管理器、MPfix与性能跟踪器已支持中文／English，显示规范见docs/manager-ui-contract.md；保持旧模块及L1外部配置免检兼容。
