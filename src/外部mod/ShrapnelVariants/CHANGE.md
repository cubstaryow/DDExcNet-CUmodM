# ShrapnelVariants 变更记录

## v1.1.0 · 2026-12-18

从七个月前的试用版 DLL `E:\临时\更多破片-ShrapnelVariants.dll`（程序集 `ShrapnelVariants` 1.0.0，GUID `local.casualtiesunknown.randomshrapnelpieces`）重置为可维护的独立外部模组，并增加多人同步。原作者授权说明：由 AI 制作，无需授权。

**重置**
- 反编译恢复 14 个类（约 700 行）到 `ShrapnelVariants.cs`，修正反编译残渣以适应当前工具链：删除回写的 `[assembly:...]` 属性；`..ctor` 改 `new Rect(...)`；`Object`/`Random` 歧义改用 `UnityEngine.Object` / `UnityEngine.Random`；`Object.op_Implicit(x)` 改为空值比较；`Vector2.op_Implicit` 改 `(Vector3)` 转换；`FieldRef<,>` 改用 `AccessTools.Field(...).GetValue(__instance)`；删当前程序集不存在的 `Label` 复制行；`GetManifestResourceStream` 读取保持原样。
- 内嵌贴图从旧 DLL 按其长度前缀原样提取到 `Resources/Embedded/metalSplinter.png`（1017 字节）与 `glassSplinter.png`（1099 字节），以 `<EmbeddedResource ... LogicalName="..." />` 重构进新程序集。
- 新建 `ShrapnelVariants.csproj`（仓库 `Directory.Build.props` 的 GameDir 等路径，引用 BepInEx / 0Harmony / mscorlib / 游戏程序集 / Together / LiteNetLib / Lumi / CUCoreLib），并入 `CUmod.slnx`。
- `Plugin` 元数据：显示名改 `ShrapnelVariants`，版本 1.1.0；保留原 GUID；`PatchAll()` 改为 `PatchAll(typeof(Plugin).Assembly)`；加软依赖 `CasualtiesMP`；增加 `Instance`、`LogInfo/LogWarning`、空 `Update`（驱动网络层）。
- `ShrapnelHooks` 五个入口统一改走 `ShrapnelNetwork.Gain(limb, 来源枚举)`（单机行为仍是原来的 `ApplyProfile`，但现在按“主机权威/客机请求”分流）。

**新增多人同步（`ShrapnelNetwork.cs`）**
- 单机：本地应用分布。
- 主机/专服：本地 `ApplyProfile` + `BroadcastState` 广播 `{AnyObjectNetId(limb), 数量, 材质列表}` 给 `ServerMain.AllClientIdsExceptHost`。
- 客机：不本地抽随机数；发 `Request{来源, AnyObjectNetId(limb)}` 给主机；收到 `State` 后 `ShrapnelState.SetRemote` 覆盖本地 `limb.shrapnel` 与材质列表。
- `Tick()`：首次可用时（`Chainloader` 有 CasualtiesMP）注册 `Multiplayer.RegisterCustomServerReceiver` / `RegisterCustomClientReceiver`（频道 `shrapnelvariants.shard.sync.v1`，失败 5 秒重试，两个注册各自独立标记）；主机每约 0.2 秒巡扫 `ScavPlayer.AllPlayers` 与本地玩家的肢体的 `shrapnel` 变化，裁剪材质列表并广播（覆盖原版 `ShrapnelMinigame` 抽片导致的减少）。
- 新增 `ShrapnelState.SetRemote(limb, count, categories)`。

**已知验证边界**
- Release 编译通过（0 警告 0 错误）。DLL 含两张内嵌图像数据。
- 尚未游戏内实测：旧版 IL 转译器（`Transpiler` 方法名约定）在当前 0Harmony 下是否全部命中、旧贴图能否被 `ImageConversion.LoadImage` 解码、各来源出新分布、累积超过 5 后的小游戏克隆、客机请求/主机广播实际往返。首次实机日志若某来源仍固定 5 片即该 transpiler 未命中，需要逐个改写为现代前缀/后缀补丁。
- 未实测多人房间；`DebugLog` 目前恒为 false（未接 BepInEx 配置）。
