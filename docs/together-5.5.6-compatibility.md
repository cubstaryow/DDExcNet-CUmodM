# Together 5.5.6 离线兼容核对（2026-12-01）

核对对象是本机安装包 `MPMod_5.5.6_fullgame1.0.2_bepinex5.4.23.5.zip` 内的 CasualtiesMP.dll，与当前游戏目录文件 SHA256 一致：

- MVID：`bc7fb9ce-a635-410e-87b8-006459d9580a`
- SHA256：`BA15829DDEF79FEE5E28FC0A76EC05BC922AEE957E6C376D1D55E73D1976262C`
- 对比基线：5.5.5，MVID `b3b58466-cc0d-42b6-910c-d744dd135db2`。

## 处理结果

| 组件 | 本次结果 |
| --- | --- |
| MPfix 1.9.1 / Shared 2.0.2 / 管理器 2.1.2 | 本次核对标记为 5.5.6，同时保留 5.5.5 白名单；未知版本仍受闸门保护。检查名称显示、生成与登记接口、攻击补丁及无芯片入口。5.5.6 的 DamageBuilding 新增机关反馈，原伤害字段流程仍保留。 |
| SteamBridge 0.1.8-alpha | 增加 5.5.6 精确 MVID；检查身份握手、SteamID 存档、延迟字段、本机连接、房间回调保护和菜单接口。5.5.6 原生 Steam 增加 I/O 线程，桥接主机仍使用本地 IP 客户端，未接管或修改其原生 I/O 线程。 |
| ServerManager.Support 0.1.4-alpha | 增加 5.5.6 精确 MVID，QoL 仍限定已核对 1.1.5。保留缺少 QoL 时不处理存档、槽位事务及读档角色保护。新增芯片保存由 MP 原始 WriteOne 执行，专服适配复制完整检查点，不重写芯片字段。 |
| ServerManager 1.0.2-beta | 工具独立目录携带上述桥接和专服适配。配置两端后才更新游玩端桥接。 |
| reducer 0.4.0-alpha | 名称“减速器”，描述“让超速的接口减速”；源码、程序集改为 DDEN.reducer。只保留 ModLoader 查看／控制入口和 CPU 线程观察，不依赖 MP、不参与 MP 版本核对，无自有游戏逻辑补丁。旧 GUID／模块 ID／配置身份保留。 |
| 性能跟踪器增强 | 其余现有入口签名通过；5.5.6 删除 HeaterMultiplayerRewrite.Tick，原计时槽明确不可用，不改挂到不同方法，不伪造零耗时。 |
| 其他 DDEN 组件 | 全部 14 个构建项目对当前依赖编译通过。ModLoader 继续核对自己的 BepInEx／Unity 构建，不以 MP 版本替代该检查。第三方模组不在本次修改范围。 |

## 已删除的旧减速器功能

删除检查点后台保存、保存间隔调整、建筑查询替换／计时、模拟半径调整、诊断扫描抑制及自有清点协调器，相应测试同步移除。5.5.6 的模拟范围已从每人 9×9 变为 3×3，检查点也新增 RememberChip／StampChip 写入，不能只换旧适配的 MVID 后继续使用。

## 验证与限制

- Git Bash 完整 Release 构建：0 警告、0 错误。
- MPfix：102 项；Steam 桥接：194 项元数据／离线检查和 43 项真实 HarmonyX 自有夹具检查。
- 专服 QoL：35 项 HarmonyX／事务／角色保护检查。
- reducer：78 项线程采样、热图与产物边界检查；ModLoader 控制桥 53 项；ModLoader 181 项；性能增强 422 项；管理器 1501 项；存档编辑器 541 项。
- 未启动或停止游戏，未部署游戏目录，未修改真实配置、存档或第三方 DLL。UDP 回环检查跳过；没有执行 Steam 好友多人和真实 QoL 存档往返，以上结论不代表这些场景已经验收。

更新时只保留 `DDEN.reducer.dll`，不要与旧 `DDEN.MPreducer.dll`／`DDEN.MoreThreadOnMP.dll` 同时安装。联机双方及专服使用一致的 MP 版本；不要把保留两个版本白名单理解为允许跨版本联机。

本次编译件：
- 游戏插件：dist/DDEN-5.5.6-compat/（Shared、管理器、MPfix、reducer）。
- 专服工具：dist/ServerManager-v1.0.2-beta/（包括桥接与专服存档适配）。
