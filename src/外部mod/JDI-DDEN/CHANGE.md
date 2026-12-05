# JDI-DDEN 变更记录

## v1.6.1 · 2026-12-02

- 修复联机撬果后新果掉地：主机端优先放回原容器（Together 的 ContainerLink 挂接完整），槽位仅作兜底；客机端新增 Seat 修正（发出请求后 5 秒内轮询，把游离的 stonefruitopen 通过 Together.HeldSeat.Seat 挂回槽位）。
- 联机安全与健壮性：主机端校验请求距离（>12 拒绝）与物品类型；AllowClients 改由主机端裁决；体力扣除不再为负；DoOpen 失败时放行原版拖拽。
- 性能：ServerOpen 改用 NetObjectRegistry 按 syncId 反查物品，不再遍历 Item.allItems。
- 稳定性：自定义接收器注册失败后每 5 秒重试；配置段由 General/Multiplayer 合并为 JDI-DDEN，避免与其他模组同名键冲突。

## v1.6.0 · 2026-12-02

- 修复客机撬出的石果掉地：主机端改为容器优先放置，客机端新增 Seat 补挂；诊断日志覆盖两端收发与放置结果。

## v1.5.3 · 2026-12-01

- 修复撬果后掉地：先记录原位置（槽位/容器），从容器卸下闭合果再生成新果，按「原槽位 → 自动拾取 → 原容器」放回。
## v1.5.2 · 2026-11-25

- DDEN 配置项中文显示名：Enabled →「启用」、AllowClients →「客机撬石果」（随中英切换翻译），保持正常颜色。

## v1.5.1 · 2026-11-25

- DDEN 配置页选项从「实验性」改为正常颜色：新增 `DdenDocs()`（反射登记两项配置，experimental=否），Awake 中调用；
- 版本号升 1.5.1，功能/cfg 键/协议不变。

## v1.5.0 · 2026-11-22

- 跟随 DDEN 管理器中英双语切换：新增 `DdenSetLanguage` / `DdenLocalize`，翻译配置说明、禁用原因、模块标题与状态；
- 未知文字保留原文，翻译不改变配置身份或取值。

## v1.4.0 · 2026-11-21

- 作为独立外部模组收入仓库 `src/外部mod/JDI-DDEN/`；
- DDEN L1 接入保持软依赖：`DdenConfig/DdenTitle/DdenSummary`，不实现 `IDdenModule`、不提供 `DdenDraw`，由管理器自动渲染可编辑配置；
- 程序集/插件名 `JDI-DDEN`、GUID `com.dden.jdi`、版本 1.4.0 保持一致。

## v1.3.0

- 原 `DDEN JDI` 改名 `JDI-DDEN`，版本 1.3.0；
- 修复 DDEN「单独设置页」改不了配置的问题：移除静态 `DdenDraw`，改为交出 `DdenConfig`。

## v1.2.0

- 增加 DDEN L1 接入（DdenConfig/DdenTitle/DdenSummary/DdenDraw），配置 `General/Enabled`、`Multiplayer/AllowClients`。

## v1.1.0

- 主机处理请求时先按 `id == "stonefruitclosed"` 过滤，减少 syncInfo 查找；
- 缓存 `stonefruitopen` 预制体。

## v1.0.0

- 独立实现「工具撬石果」：单机/主机本地执行 `DoOpen`；客机取 syncId 通过 Together 频道 `unwey.stonefruit.open` 请求主机执行；
- 替代原版 StonefruitOpener。

