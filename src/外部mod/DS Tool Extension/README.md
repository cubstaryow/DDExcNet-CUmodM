# DS Tool Extension（DS 工具扩展）

《Casualties Unknown》的工具扩展模组：以 **CUCoreLib（CCL）** 为必需前置，兼容多人，并通过 L1 反射桥接入 **DDEN CUmodM** 的配置页（中英双语）。

当前版本：**1.9.11**（`DS Tool Extension` / GUID `com.dstool.extension`）。

## 物品一览

共 12 件自定义物品及 1 个自定义品质「黎明化（`dawnification`）」。

| # | 中文名 | id | 分类 / 标签 | 获取 |
|---|---|---|---|---|
| 1 | 实验性钛合金钻机 | `ExperimentalTi-alloydrill` | tool / tool | 配方；掉落（tool 池） |
| 2 | 实验性等离子束发射器 | `Experimentalplasmaemitter` | tool / tool | 配方；掉落（tool 池） |
| 3 | 实验性特种腿包 | `Experimentalspeciallegpack` | custom / battery | 配方；掉落（container 池） |
| 4 | 自动装填子弹带 | `Autoreloadingammobelt` | container / battery | 配方；掉落（container 池） |
| 5 | 改装防爆头盔 | `Modifiedblasthelmet` | custom / battery | 仅配方 |
| 6 | 冰 | `ice` | utility / belttool | 配方；掉落（utility 池） |
| 7 | 可折叠工具箱 | `Foldabletoolbox` | container | 配方；掉落（container 池） |
| 8 | 便携折叠箱 | `Portablecollapsiblebox` | container | 配方；掉落（container 池） |
| 9 | 折叠重力箱 | `Collapsiblegravitybox` | container | 仅配方（当前不在 DS 掉落表） |
| 10 | 黎明重构钻机 | `DawnReconstructionDrillRig` | tool / tool | 仅配方 |
| 11 | 黎明芯片 | `dawn.dawnmicrochip` | custom / material | 商人掉落（仅 Trader1/Trader2） |
| 12 | 促销牛奶盒 | `promomilk` | water | 原版 water 类别池掉落；无配方 |

## 装备与材料

### 1. 实验性钛合金钻机

重型钻机的钛合金升级版。重量 4、价值 60、识别 INT 12，品质：可捶打 100。

| 项目 | 值 |
|---|---|
| damage / structuralDamage | 125 / 150 |
| attackCooldownMult / cooldown | 0.3 / 0.12 |
| distance / knockBack / rotateAmount | 4.5 / 180 / 6 |
| 每次攻击耗电 | `DrainCharge(0.00119047625)`（重型钻机的一半） |
| 电池 | Large 预设（300），出厂自带满电 |
| 循环音效 | 原版 `drillLoop`（手持且攻击时播放） |

### 2. 实验性等离子束发射器

重量 2.5、价值 60、识别 INT 12。可手持，也可直接对肢体使用（`usableOnLimb`）。

| 项目 | 值 |
|---|---|
| damage / structuralDamage | 40 / 30（`metalMoreDamage=true`：对金属结构伤害 ×10） |
| attackCooldownMult / cooldown | 0.4 / 0.1 |
| distance / knockBack / rotateAmount | 6.5 / 0 / 2 |
| 每次攻击耗电 | `DrainCharge(0.0005)`（等离子切割器的一半） |
| 攻击表现 | `LaserAnim`、音效 `laser`、volume 0.8 |
| 对肢体使用 | 耗电 0.001、`skinHealth -12`、`bleedAmount ×0.2`、`pain +45`，播 `laser` |
| 电池 | Large 预设（300），出厂自带满电 |

### 3. 实验性特种腿包

分类 custom、标签 battery，重量 0.7、价值 45、识别 INT 14，腐坏 240 分钟。耐久归零不销毁。

| 项目 | 值 |
|---|---|
| 容器容量 / 单件上限 | 11.5 / 4.5 |
| 电池 | Large 预设（300），出厂自带满电 |
| 穿戴 | `ThighF`（槽位 `thigh`），护甲 0.35，受击耐久损失乘数 0.15 |
| 负重倍率 | 有电池且有电：`0.05`（内容物负重减 95%）；无电池/没电：`1`（不减） |
| 图标缩放 | 场景 `SpriteScale 0.45`，物品栏 `InventoryIconScale 1.5` |

### 4. 自动装填子弹带

分类 container、标签 battery，重量 0.8、价值 45、识别 INT 12，腐坏 300 分钟。耐久归零不销毁。穿戴于 `UpTorso`（槽位 `bandolier`）。

| 项目 | 值 |
|---|---|
| 容器容量 / 单件上限 | 9.0 / 0.55（判定容差 0.05u） |
| 白名单 | `9mmround`、`556round`、`12gauge`、`smallmagazine`、`riflemagazine`（只收这些） |
| 电池 | Large 预设（300），出厂自带满电 |
| 负重倍率 | 有电：`0`（内容物完全不计重）；无电：`0.4`（减 60%） |

功能（要求：子弹带**穿在身上**且**电池有电**；常开，随总开关停止）：

- **自动装填**：每 4 秒检查带内未满弹夹，用带内同口径散弹逐发装满（以弹夹 `rounds` 实际增长确认装入；一颗散弹只补一发）。
- **自动收纳**：每 10 秒把穿戴者槽位、穿戴、各容器（含嵌套）里的三种散弹与手枪/步枪弹夹移入子弹带；同时把任意位置的 `boxof12gauge` 霰弹盒拆成单颗入带（每次最多 30 发）。
- **拖拽装填**：把子弹带拖到霰弹枪上，把带内 12 号霰弹压进枪（兼容 Magazine Merge 的拖拽交互）。联机时客机只发请求，由主机校验归属与 6 格可达后执行，结果由 Together 同步。
- 自动装填/收纳只在单机或主机执行，客机不本地判定。

### 5. 改装防爆头盔

分类 custom、标签 battery，重量 1、价值 60、识别 INT 12，不可交易。穿戴于 `Head`（槽位 `hat`）。

| 项目 | 值 |
|---|---|
| 护甲 / 受击耐久损失 | 3 / 0（受击不损耐久） |
| `wearableIsolation` / `wearableVisualOffset` | 0.2 / 8 |
| 电池 | Large 预设（300），出厂自带满电 |
| 头灯 | 戴着（`hat` 槽）且电池有电时亮；耗电 `Time.deltaTime / 3600f` |

头灯续航按电池容量换算：小型（50）约 30 分钟、中型（100）约 60 分钟、大型（300）约 180 分钟。放在背包或未戴时不耗电。

### 6. 冰（玩偶）

分类 utility、标签 belttool，重量 0.15、价值 1、识别 INT 6，耐久归零销毁。使用（手捏）或落地碰撞（相对速度 > 2）时发声：99% 播主音效 `audio/Ice ice ice.mp3`，1% 播彩蛋音效 `audio/Ice ice again.mp3`。

### 7. 可折叠工具箱

分类 container，重量 3.7、价值 40、识别 INT 7，腐坏 540 分钟，耐久归零销毁。可放进背包/背部位（`onlyHoldInHands=false`）。

| 项目 | 值 |
|---|---|
| 容器容量 / 单件上限 | 8 / 5 |
| 负重倍率 | 0.35 |

### 8. 便携折叠箱

分类 container，重量 3.5、价值 45、识别 INT 9，腐坏 600 分钟，耐久归零销毁。可放背包/背部位。

| 项目 | 值 |
|---|---|
| 容器容量 / 单件上限 | 12 / 5.5 |
| 负重倍率 | 0.25 |

### 9. 折叠重力箱

分类 container，重量 3、价值 55、识别 INT 11，腐坏 480 分钟，耐久归零不销毁。可放背包/背部位。

| 项目 | 值 |
|---|---|
| 容器容量 / 单件上限 | 18 / 6 |
| 电池 | Large 预设（300），出厂自带满电 |
| 负重倍率 | 有电：`0`（完全不计重）；无电：`0.5`（减 50%） |

当前只有配方可获得（`DropPool.None` 且不在 DS 掉落表，也没有显式池）。

### 10. 黎明重构钻机

实验性钛合金钻机的升级型号。分类 tool、标签 tool，重量 3、价值 60、识别 INT 15，品质：可捶打 100。贴图 64×60：`SpriteScale 0.7`、`InventoryIconScale 1.714`、`VisualOffset (0.56, 0.64)`；物品栏按 1.2 比例显示。

| 项目 | 值 |
|---|---|
| damage / structuralDamage | 300 / 325（`metalMoreDamage=true`：对金属结构伤害 ×10） |
| attackCooldownMult / cooldown | 0.1 / 0.1 |
| distance / knockBack / rotateAmount | 5 / 80 / 2 |
| volume | 0.6 |
| 每次攻击耗电 | 普通电池 `0.003`；装入龙源心量卡 `0.0025` |
| 电池 | Large 预设（`maxAllowedCharge=300`），**出厂不带电池**（`SpawnWithBattery=false`） |
| 循环音效 | 专属 `audio/DawnDrillLoop.ogg`；缺失时回退原版 `drillLoop`（每 5 秒重试） |

**龙源心量卡**：龙域武库的 `dden.loongnova.dragon-breath-cell`（容量 1000）原本会因容量超过 Large 预设上限被原版拒绝装入、且卸载时无法生成自定义物品。本模组的补丁只对黎明重构钻机放行心量卡装入，并用 CCL 的 `CustomInstantiate` 生成取出的心量卡；取出后交还给钻机所属玩家（不是 `PlayerCamera.main`）。其它电池仍走原版逻辑。联机同步由 DDEN.MPfix 的自定义电池兼容统一处理；1.9.11 起还接管 Together 服务端的电池拆卸处理器（它原本只认 `Resources.Load` 的原版电池，对自定义心量卡会抛异常导致服务端仍保留电池、心量卡弹回钻机）：仅对“黎明重构钻机卸下龙源心量卡”生效，在服务端按同样的玩家/可达校验后用 CCL 生成心量卡并交给请求者身体、再清空钻机电池状态；其它情况原样放行。

### 11. 黎明芯片

分类 custom、标签 material，重量 0.3、价值 60、识别 INT 14，可交易（`untradeable=false`），不可使用，耐久归零销毁。自带 1 点自定义品质「黎明化（`dawnification`）」。贴图 25×25：`SpriteScale 0.3`、`InventoryIconScale 3.333`（乘积约 1.0）。

获取：仅商人出售——走 DS 的动态稀释入口的 `custom` 分支，权重 0.001，只放行 `Trader1` / `Trader2`（排除 `Trader3`，即 dune）；不进箱子、尸体或世界散落。

### 12. 促销牛奶盒

分类 water，可堆叠/合并（`combineable=true`），容量 **1500 mL** 牛奶（`defaultContents = milk 1500`、`autoFill=true`）。

| 项目 | 值 |
|---|---|
| 重量 / 价值 / 识别 | 1.6（`scaleWeightWithCondition=true`，喝空降到 0.1）/ 4 / INT 5 |
| 槽位旋转 | -45° |
| 使用 | 调 `WaterContainerItem.Drink(body)`（总开关关闭时不可饮用） |
| 掉落 | 未设 `DropPool` / `WorldSpawnPerChunk` → 与原版 `milk` 一样走原版 water 类别池（`SpawnFrequency=1`，water 池 13→14 条） |

与原版牛奶盒（`milk`）：容量 1000→1500 mL，重量 1.5→1.6，价值 3→4，每 mL 价值 0.0030→0.0027。满装 1500 mL 的饮用效果按原版 `LiquidType.onDrink`。无合成配方。

## 配方

配方经 CCL `RecipeRegistry.Register` 注册；`quality` 类材料 `destroyItem=false`（工具/改造类品质不消耗道具对象，但按原版规则仍扣工具耐久）。普通版与 ET 版按是否检测到 `com.a4kk.enhancedtools` 二选一注册（钻机、等离子束发射器、腿包、子弹带、防爆头盔、便携折叠箱、折叠重力箱）。材料名沿用原版物品 id，下表为简写。

| 产物 | INT / 分类 | 配方 |
|---|---|---|
| 实验性钛合金钻机（普通） | 17 / Tools(1) | 重型钻机、厚钛板、中型电池（≥25%）、电路板（≥80%）×2、一捆导线 ×3、铁钉、钛棒、生化流体 50mL；可捶打 1、可切割 1 |
| 实验性钛合金钻机（ET） | 17 / Tools | 同上材料；工程化 1、可改造 4 |
| 实验性等离子束发射器（普通） | 17 / Tools | 等离子切割器、加工铜、中型电池（≥25%）、电路板（≥80%）、一捆导线 ×4、铁钉 ×2、厚钛板、钛板 ×2、生化流体 50mL；可捶打 1、可切割 1 |
| 实验性等离子束发射器（ET） | 17 / Tools | 同上材料；工程化 1、可改造 4 |
| 实验性特种腿包（普通） | 15 / Tools | 腿包（legpouch）、钛板 ×5、钛棒 ×2、加工铜 ×2、电路板（≥80%）×2、一捆导线 ×2、柔性玻璃 ×3、塑料块 ×2、生化流体 45mL；可切割 1、可捶打 1 |
| 实验性特种腿包（ET） | 15 / Tools | 特种腿包（opslegpouch）、钛板 ×3、钛棒 ×1、加工铜 ×1、电路板（≥80%）×1、一捆导线 ×2、柔性玻璃 ×2、塑料块 ×2、生化流体 35mL；工程化 1、可改造 4、可切割 1 |
| 自动装填子弹带（普通） | 15 / Tools | 子弹带（bandolier）、钛棒 ×2、加工铜、电路板（≥80%）×2、一捆导线 ×2、柔性玻璃 ×3、生化流体 40mL；可切割 2、可捶打 2 |
| 自动装填子弹带（ET） | 15 / Tools | 子弹带、钛棒 ×2、加工铜、电路板（≥80%）、一捆导线、柔性玻璃 ×2、生化流体 40mL；工程化 1、可改造 4、可切割 2 |
| 改装防爆头盔（普通） | 18 / Tools | 防暴头盔（riothelmet）、头灯、厚钛板、加工铜、电路板（≥80%）×2、一捆导线 ×3、柔性玻璃 ×3、生化流体 50mL；可切割 2、可捶打 2 |
| 改装防爆头盔（ET） | 18 / Tools | 防暴头盔、头灯、厚钛板、加工铜、电路板（≥80%）×1、一捆导线 ×2、柔性玻璃 ×2、生化流体 40mL；可改造 4、可切割 2 |
| 冰 | 6 / Utilities(3) | 冰敷包（icepack，不消耗）、流体 water 250mL、MP3 播放器（mp3player） |
| 可折叠工具箱 | 13 / Utilities | 工具箱、废料管 ×2、废料板、木块、木板 ×2；可切割 2、可捶打 2 |
| 便携折叠箱（普通） | 14 / Utilities | 可折叠工具箱、废料块、废料管 ×2、废料板 ×3、细绳 ×2、木板 ×2、生化流体 25mL、可切割 2、可捶打 2 |
| 便携折叠箱（ET） | 14 / Utilities | 同上材料；可切割 2、可改造 2（无可捶打） |
| 折叠重力箱（普通） | 16 / Utilities | 便携折叠箱、重力袋 ×2、厚钛板、钛棒 ×2、柔性玻璃 ×2、一捆导线 ×3、加工铜、生化流体 55mL；可切割 2、可捶打 2 |
| 折叠重力箱（ET） | 16 / Utilities | 便携折叠箱、重力袋 ×1、厚钛板、钛棒 ×2、柔性玻璃 ×2、一捆导线 ×3、加工铜、生化流体 45mL；可改造 2、工程化 1 |
| 黎明重构钻机（龙域武库版） | 17 / Tools | 当检测到 `com.dden.loongnova` 且所需物品齐全（1.9.10 起按 CUCoreLib `ItemRegistry.TryGetItemInfo` 的已注册表判定，不再要求此时已注入 `Item.GlobalItems`）：实验性钛合金钻机、实验性等离子束发射器、LN 重型工程组件、LN 量子数据寄存器、LN 电磁动力构件 ×2、LN 能源组件；龙化（`loongnova.dragonization`）200、黎明化 1 |
| 黎明重构钻机（普通版） | 17 / Tools | 未装龙域武库（或 LN 物品不齐回退）：实验性钛合金钻机、实验性等离子束发射器、厚钛板 ×2、大电池（≥25%）、一捆导线 ×2、电路板（≥80%）×2、加工铜 ×2；黎明化 1、可捶打 4、可切割 4 |

## 掉落（`LootPool.cs`）

- 钻机、等离子束发射器、腿包、子弹带、冰、可折叠工具箱、便携折叠箱、黎明芯片的 `DropPool` 都是 `None`，不走 CCL 显式池；改由 DS 在 CCL `DropPoolRegistry.TryGetRandomItemId` 前做动态稀释。
- 常量权重：钻机 0.005、等离子 0.005、腿包 0.0025、子弹带 0.0025、冰 0.005、可折叠工具箱 0.005、便携折叠箱 0.004、黎明芯片 0.001。`AwardChance = 0.4` 是门槛不是杠杆。
- 分类基线（游戏 1.1.0 实测条目数）：tool 22 / utility 58 / medical 28 / container 17 / custom 105。
- 入口整体命中率 `min(1, 总权重 × B/max(B, N) / 0.4)`，其中 N 为 CCL 运行时该来源的类别池 + 显式池实际条目数；出货再乘 0.4 门槛，最终等效于 `总权重 × B/max(B, N)`（未稀释且只有一个候选时就是常量的百分比）。
- 可参与来源：`custom`（黎明芯片）只允许 Trader1 / Trader2；`tool` / `container` / `utility` 允许三个商人 + 容器（ContainerCrate / DropCapsule / CapsuleContainer）。客机不本地判定，主机执行后同步。
- 促销牛奶盒走原版 water 类别池（见上）；折叠重力箱、改装防爆头盔、黎明重构钻机当前无掉落入口。

## 配置

- BepInEx cfg：区段 `[DS Tool Extension]`，键 `Enabled`（默认 `true`）、`DebugLog`（默认 `false`）。
- `Enabled`：关掉后立即停用自动装填/收纳、枪械装填交互、头灯、电池驱动的负重切换；已注册物品与配方不会从存档移除，重新启用物品注册需重启游戏。
- `DebugLog`：输出自动装填/收纳条数、钻机循环音效状态、枪带装填条数等调试日志。
- 装了 DDEN CUmodM 时，同一组配置出现在 DDEN 配置页（L1 桥，中英双语；`DdenDocs` 提供每项说明）。

## 安装

把整个 `DS Tool Extension` 文件夹放进 `BepInEx/plugins/`，保持以下相对位置：

```
BepInEx/plugins/DS Tool Extension/
├─ DS Tool Extension.dll
├─ zh-CN.json
├─ EN.json
├─ figure/    （12 张物品图标 png）
└─ audio/     （DawnDrillLoop.ogg、Ice ice ice.mp3、Ice ice again.mp3）
```

- 必需前置：**CUCoreLib**（随 Together 5.5.9 位于 `plugins/Together/`，或旧布局在 `plugins/` 根目录）。
- 可选：Together（CasualtiesMP 5.5.9）联机；EnhancedTools（ET 版配方判定）；LoongNova（黎明重构钻机的 LN 版配方）；DDEN CUmodM（配置页桥）。
- 多人时主机与客机安装相同版本与相同资源目录。

## 中英文本

`zh-CN.json` / `EN.json` 按 CCL 的本地化覆盖格式：`{ "item": { "<id>": "名称", "<id>dsc": "描述" } }`。CCL 在 `Locale.LoadLanguage` 后自动合并；本插件以 `[HarmonyPatch(typeof(Locale), "LoadLanguage")]` 的类级补丁（独立 `LocaleLoadLanguagePatch`，priority 100 后执行）随后把 `Item.GlobalItems` 里的 12 件物品 `fullName` / `description` 刷新为当前语言，切换即时生效。`EN.json` 的 `other.cqdawnification` 提供品质「黎明化」的英文名 `Dawnification`。

## 维护资料

[AGENTS.md](AGENTS.md) · [CHANGE.md](CHANGE.md)

代码采用 MPL-2.0（见 `LICENSE`），其它内容与第三方归属见 `LICENSE-ASSETS` 与 `NOTICE`。
