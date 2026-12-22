using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using CUCoreLib.Data;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;

namespace DsToolExtension
{
    /// <summary>
    /// DS Tool Extension（DS 工具扩展）
    /// 第一件：实验性钛合金钻机（ExperimentalTi-alloydrill）——重型钻机升级版；
    /// 第二件：实验性等离子束发射器（Experimentalplasmaemitter）——等离子切割器升级版。
    /// CCL 前置、多人兼容、DDEN L1 软接入（实验性 + 中英双语）。
    /// </summary>
    [BepInPlugin(Guid, "DS Tool Extension", "1.9.11")]
    [BepInDependency("net.cucorelib", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.a4kk.enhancedtools", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.dden.loongnova", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.dstool.extension";
        public const string DrillItemId = "ExperimentalTi-alloydrill";
        public const string PlasmaItemId = "Experimentalplasmaemitter";
        public const string LegPackItemId = "Experimentalspeciallegpack";
        public const string AutoBeltItemId = "Autoreloadingammobelt";
        public const string BlastHelmetItemId = "Modifiedblasthelmet";
        public const string IceItemId = "ice";
        public const string FoldableBoxItemId = "Foldabletoolbox";
        public const string PortableBoxItemId = "Portablecollapsiblebox";
        public const string GravityBoxItemId = "Collapsiblegravitybox";
        public const string DawnDrillItemId = "DawnReconstructionDrillRig";
        public const string DawnMicrochipItemId = "dawn.dawnmicrochip";
        public const string PromoMilkItemId = "promomilk";
        public const string DawnQualityId = "dawnification";
        public const string LoongNovaGuid = "com.dden.loongnova";

        internal const string DrillFallbackName = "实验性钛合金钻机";
        internal const string DrillFallbackDescription = "重型钻机的钛合金升级版本，钻头自加热，效率更高";
        internal const string DawnDrillFallbackName = "黎明重构钻机";
        internal const string DawnDrillFallbackDescription = "实验性钛合金钻机的重构型号。三重强化钻头配合高能驱动，破坏力成倍提升，对金属结构尤为致命；兼容龙源心量卡，能耗更低";
        internal const string DawnMicrochipFallbackName = "黎明芯片";
        internal const string DawnMicrochipFallbackDescription = "一颗你从未见过的高科技芯片，你只在背面发现了黎明这两个字";
        internal const string PlasmaFallbackName = "实验性等离子束发射器";
        internal const string PlasmaFallbackDescription = "去掉了等离子流的限制模块，采用钛合金重做散热系统以达到在相同时间内可以射出更多的等离子束";
        internal const string LegPackFallbackName = "实验性特种腿包";
        internal const string LegPackFallbackDescription = "对特种腿包进行扩展升级，并且在此基础上加入了实验性电子组件，能在关键时刻提供保护";
        internal const string AutoBeltFallbackName = "自动装填子弹带";
        internal const string BlastHelmetFallbackName = "改装防爆头盔";
        internal const string IceFallbackName = "冰";
        internal const string FoldableBoxFallbackName = "可折叠工具箱";
        internal const string PortableBoxFallbackName = "便携折叠箱";
        internal const string GravityBoxFallbackName = "折叠重力箱";
        internal const string AutoBeltFallbackDescription = "一款先进的实验性子弹带，容量经过扩展变得更大，且可以自动装填里面的弹夹";
        internal const string BlastHelmetFallbackDescription = "在防暴头盔的基础上改造而来，防御更好的同时还加强了耐用性，顶部额外安装了一盏头灯";
        internal const string IceFallbackDescription = "冰冰冰！";
        internal const string FoldableBoxFallbackDescription = "将工具箱拆分成三段，并使用铰链连接在一起";
        internal const string PortableBoxFallbackDescription = "重新拼接扩容了空间，容量更大的同时更好携带";
        internal const string GravityBoxFallbackDescription = "与重力袋融合制作，使其也可以通过安装电池以减轻里面物品的重量";
        internal const string PromoMilkFallbackName = "促销牛奶盒";
        internal const string PromoMilkFallbackDescription = "促销款的牛奶，更实惠的同时容量更大";

        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> DebugLog;

        internal static void LogInfo(string message) => Log?.LogInfo(message);
        internal static void LogWarning(string message) => Log?.LogWarning(message);

        /// <summary>总开关。补丁内统一用它判断，避免各处重复写 null 检查。</summary>
        internal static bool IsOn => Enabled != null && Enabled.Value;

        /// <summary>调试日志开关。</summary>
        internal static bool IsDebug => DebugLog != null && DebugLog.Value;

        /// <summary>电池供电设备的统一有效电量判断，避免空电池/未安装电池仍执行动作。</summary>
        internal static bool HasBatteryCharge(Item item)
        {
            return item != null && item.battery != null &&
                item.battery.hasBattery && item.battery.hasCharge;
        }

        private readonly HashSet<string> _registeredItems =
            new HashSet<string>(StringComparer.Ordinal);
        private bool _dawnQualityRegistered;

        private void TryRun(string label, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Logger.LogError("[DS Tool Extension] " + label + "失败：" + ex);
            }
        }

        private void TryRegisterItem(string id, Action action)
        {
            TryRun("物品注册 " + id, () =>
            {
                action();
                _registeredItems.Add(id);
            });
        }

        private void TryRegisterRecipe(string resultId, Action action, params string[] requiredDsItems)
        {
            if (!_registeredItems.Contains(resultId))
            {
                Logger.LogWarning("[DS Tool Extension] 跳过配方 " + resultId +
                    "：对应物品未成功注册。");
                return;
            }

            if (requiredDsItems != null)
            {
                for (int i = 0; i < requiredDsItems.Length; i++)
                {
                    if (_registeredItems.Contains(requiredDsItems[i])) continue;
                    Logger.LogWarning("[DS Tool Extension] 跳过配方 " + resultId +
                        "：依赖的 DS 物品 " + requiredDsItems[i] + " 未成功注册。");
                    return;
                }
            }

            TryRun("配方注册 " + resultId, action);
        }

        // 钻机表现字段（沿用重型钻机）
        private const float DrillKnockBack = 180f;
        private const float DrillRotateAmount = 6f;
        private const float DrillVolume = 0.8f;

        // 每次攻击复用同一攻击参数数组（只读不改），避免每击临时分配。
        private static readonly string[] EmptySwingSounds = new string[1];
        private static readonly string[] LasserSwingSounds = new string[1] { "laser" };
        private static GameObject _laserAnim;

        private static GameObject LoadLaserAnim()
        {
            if (_laserAnim == null) _laserAnim = Resources.Load<GameObject>("LaserAnim");
            return _laserAnim;
        }

        // 黎明重构钻机「龙域武库版」配方依赖的 LN 物品 id；缺任何一个就回退普通版。
        private static readonly string[] LoongNovaRecipeItemIds =
        {
            "dden.loongnova.heavy-engineering-component",
            "dden.loongnova.quantum-data-register",
            "dden.loongnova.electromagnetic-drive-component",
            "dden.loongnova.energy-component"
        };

        private static bool AllItemsRegistered(string[] ids)
        {
            if (ids == null || ids.Length == 0) return true;
            for (int i = 0; i < ids.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(ids[i])) return false;
                // CUCoreLib's ItemRegistry.Register first records ownership in its own RegisteredItems table and
                // only injects into Item.GlobalItems once that vanilla table exists (it can still be null while
                // BepInEx runs plugin Awake). Query CCL's lookup instead of the raw vanilla dictionary so a
                // dependency registered earlier in the same load is recognised even before the injection pass.
                if (!ItemRegistry.TryGetItemInfo(ids[i], out ItemInfo info) || info == null)
                {
                    Plugin.LogWarning("[DS Tool Extension] 龙域武库依赖物品未在 CCL 注册：" + ids[i]);
                    return false;
                }
            }
            return true;
        }

        private float _nextSweep;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            // 补丁优先挂载：即使物品注册失败，白名单/掉落/组合等既有功能仍应生效。
            try
            {
                var harmony = new Harmony(Guid);
                harmony.PatchAll(typeof(Plugin).Assembly);   // 扫描整个程序集，含独立的补丁类
                foreach (var m in harmony.GetPatchedMethods())
                    Logger.LogInfo("[DS Tool Extension] patched: " + (m.DeclaringType != null ? m.DeclaringType.Name : "?") + "." + m.Name);
            }
            catch (Exception ex)
            {
                Logger.LogError("[DS Tool Extension] 补丁失败：" + ex);
            }

            bool hasET = Chainloader.PluginInfos != null &&
                Chainloader.PluginInfos.ContainsKey("com.a4kk.enhancedtools");
            try
            {
                Enabled = Config.Bind("DS Tool Extension", "Enabled", true, "启用 DS 工具扩展（物品注册改动需重启游戏生效）。");
                DebugLog = Config.Bind("DS Tool Extension", "DebugLog", false, "输出循环音效等调试日志（默认关闭）。");

                // 物品注册在 Awake 完成，运行中无法安全增删；运行时行为由各组件统一读取 IsOn。
                Enabled.SettingChanged += (_, __) =>
                    Logger.LogInfo("[DS Tool Extension] Enabled 已改为 " + Enabled.Value
                        + "：运行时功能立即切换，物品注册/注销需重启游戏。");

                if (Enabled.Value)
                {
                    // 每个注册步骤独立隔离：单个物品/配方异常不再阻断后续注册。
                    TryRun("品质注册 " + DawnQualityId, () =>
                    {
                        LocaleRegistry.RegisterCraftingQuality(DawnQualityId, "黎明化");
                        _dawnQualityRegistered = true;
                    });

                    TryRegisterItem(DrillItemId, RegisterDrill);
                    TryRegisterItem(DawnDrillItemId, RegisterDawnDrill);
                    if (_dawnQualityRegistered)
                        TryRegisterItem(DawnMicrochipItemId, RegisterDawnMicrochip);
                    else
                        Logger.LogWarning("[DS Tool Extension] 跳过黎明芯片：自定义品质注册失败。");
                    TryRegisterItem(PlasmaItemId, RegisterPlasmaEmitter);
                    TryRegisterItem(LegPackItemId, RegisterLegPack);
                    TryRegisterItem(AutoBeltItemId, RegisterAutoBelt);
                    TryRegisterItem(BlastHelmetItemId, RegisterBlastHelmet);
                    TryRegisterItem(PromoMilkItemId, RegisterPromoMilk);
                    TryRegisterItem(IceItemId, RegisterIce);
                    TryRegisterItem(FoldableBoxItemId, RegisterFoldableToolbox);
                    TryRegisterItem(PortableBoxItemId, RegisterPortableBox);
                    TryRegisterItem(GravityBoxItemId, RegisterGravityBox);

                    // 掉落池只保留本次确实注册成功的 ID，避免注册失败后生成无效物品。
                    ArsenalLootPool.RefreshRegisteredItems(_registeredItems);

                    TryRegisterRecipe(FoldableBoxItemId, RegisterFoldableBoxRecipe);
                    TryRegisterRecipe(PortableBoxItemId, () => RegisterPortableBoxRecipe(hasET), FoldableBoxItemId);
                    TryRegisterRecipe(GravityBoxItemId, () => RegisterGravityBoxRecipe(hasET), PortableBoxItemId);
                    TryRegisterRecipe(DrillItemId, () => RegisterDrillRecipe(hasET));
                    if (_dawnQualityRegistered)
                        TryRegisterRecipe(DawnDrillItemId, () => RegisterDawnDrillRecipe(hasET), DrillItemId, PlasmaItemId);
                    else
                        Logger.LogWarning("[DS Tool Extension] 跳过黎明重构钻机配方：自定义品质注册失败。");
                    TryRegisterRecipe(PlasmaItemId, () => RegisterPlasmaRecipe(hasET));
                    TryRegisterRecipe(LegPackItemId, () => RegisterLegPackRecipe(hasET));
                    TryRegisterRecipe(AutoBeltItemId, () => RegisterAutoBeltRecipe(hasET));
                    TryRegisterRecipe(BlastHelmetItemId, () => RegisterBlastHelmetRecipe(hasET));
                    TryRegisterRecipe(IceItemId, RegisterIceRecipe);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("[DS Tool Extension] 初始化配置失败（补丁仍已生效）：" + ex);
            }

            try
            {
                DdenBridge.DdenDocs();
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[DS Tool Extension] DDEN 文档登记失败：" + ex.Message);
            }

            Logger.LogInfo($"[DS Tool Extension] 已加载：已注册 {_registeredItems.Count} 件物品（钻机配方={(hasET ? "ET 版" : "普通版")}）。");
        }

        private void Update()
        {
            float now = UnityEngine.Time.unscaledTime;
            // 兜底：物品 Parent 变化未触发时，每 3 秒重新检查不在槽位里的钻机音效组件。
            if (now >= _nextSweep)
            {
                _nextSweep = now + 3f;
                DrillLoopSound.SweepAll();
            }
            // 联机频道注册独立节流，不依赖上面的音效兜底节奏。
            BeltShotgunNetwork.Tick();
            // Together 的服务端电池处理器只认 Resources 电池；为龙源心量卡挂自定义处理（仅装了 Together 时）。
            if (BeltShotgunNetwork.Available)
                DawnDrillBatteryServerFix.Tick();
        }

        private void RegisterDrill()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Experimental Ti-alloy drill.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Experimental Ti-alloy drill.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = DrillFallbackName,
                description = DrillFallbackDescription,
                category = "tool",
                tags = "tool",
                weight = 4f,
                value = 60,
                usable = true,
                usableWithLMB = true,
                usableOnLimb = false,
                destroyAtZeroCondition = false,
                autoAttack = true,
                onlyHoldInHands = true,
                slotRotation = 0f,
                rec = new Recognition(12),
                qualities = new List<CraftingQuality> { new CraftingQuality("hammering", 100f) },
                Battery = new BatteryProperties
                {
                    Preset = BatteryItem.BatteryPreset.Large,
                    SpawnWithBattery = true
                },
                SpriteScale = 1f,
                DropPool = DropPool.None,
                useAction = delegate (Body body, Item item)
                {
                    if (Plugin.IsOn && body != null && item != null && item.condition > 0f &&
                        HasBatteryCharge(item) && body.Attack(new AttackInfo
                    {
                        damage = 125f,
                        structuralDamage = 150f,
                        attackCooldownMult = 0.3f,
                        distance = 4.5f,
                        knockBack = DrillKnockBack,
                        cooldown = 0.12f,
                        attackAnim = null,
                        staminaUse = 0f,
                        piercing = false,
                        swingSounds = EmptySwingSounds,
                        volume = DrillVolume,
                        physicalSwing = false,
                        rotateAmount = DrillRotateAmount,
                        doAttackAnim = false
                    }, 0))
                    {
                        // 重型钻机的一半耗电（0.0023809525 / 2）
                        item.battery.DrainCharge(0.00119047625f);
                    }
                }
            };

            info.AddSpawnComponent<DrillLoopSound>();
            ItemRegistry.Register(DrillItemId, info, sprite);
        }

        /// <summary>
        /// 黎明重构钻机：实验性钛合金钻机的升级版。
        /// 伤害 300/结构 325、冷却 0.1×0.1、距离 5、击退 80；
        /// 每次攻击耗电 0.003，装龙源心量卡时 0.0025（卡容量 1000）；
        /// 与等离子切割器一致，对金属造成十倍伤害。
        /// 贴图 64×60（原钻机 30×30），SpriteScale 0.7；物品栏按 1.2 显示。
        /// </summary>
        private void RegisterDawnDrill()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Dawn Reconstruction Drill Rig.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Dawn Reconstruction Drill Rig.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = DawnDrillFallbackName,
                description = DawnDrillFallbackDescription,
                category = "tool",
                tags = "tool",
                weight = 3f,
                value = 60,
                usable = true,
                usableWithLMB = true,
                usableOnLimb = false,
                destroyAtZeroCondition = false,
                autoAttack = true,
                onlyHoldInHands = true,
                slotRotation = 0f,
                rec = new Recognition(15),
                qualities = new List<CraftingQuality> { new CraftingQuality("hammering", 100f) },
                Battery = new BatteryProperties
                {
                    Preset = BatteryItem.BatteryPreset.Large,
                    SpawnWithBattery = false
                },
                SpriteScale = 0.7f,
                InventoryIconScale = 1.714f,
                VisualOffset = new Vector2(0.56f, 0.64f),
                DropPool = DropPool.None,
                useAction = delegate (Body body, Item item)
                {
                    if (Plugin.IsOn && body != null && item != null && item.condition > 0f &&
                        HasBatteryCharge(item) && body.Attack(new AttackInfo
                    {
                        damage = 300f,
                        structuralDamage = 325f,
                        attackCooldownMult = 0.1f,
                        distance = 5f,
                        knockBack = 80f,
                        cooldown = 0.1f,
                        attackAnim = null,
                        staminaUse = 0f,
                        piercing = false,
                        swingSounds = EmptySwingSounds,
                        volume = 0.6f,
                        physicalSwing = false,
                        rotateAmount = 2f,
                        doAttackAnim = false,
                        metalMoreDamage = true
                    }, 0))
                    {
                        item.battery.DrainCharge(IsDragonCell(item) ? 0.0025f : 0.003f);
                    }
                }
            };

            info.AddSpawnComponent<DrillLoopSound>();
            ItemRegistry.Register(DawnDrillItemId, info, sprite);
        }

        /// <summary>
        /// 黎明芯片：高科技材料。
        /// 分类 custom、标签 material，重量 0.3、价值 60、识别 INT 14，可交易。
        /// 自带 1 点「黎明化」品质（dawnification），供后续配方作为门槛。
        /// 贴图 25×25：场景 SpriteScale 0.5，物品栏 InventoryIconScale 2.0（乘积 1.0）。
        /// </summary>
        private void RegisterDawnMicrochip()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Dawn Microchip.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Dawn Microchip.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = DawnMicrochipFallbackName,
                description = DawnMicrochipFallbackDescription,
                category = "custom",
                tags = "material",
                weight = 0.3f,
                value = 60,
                rec = new Recognition(14),
                destroyAtZeroCondition = true,
                untradeable = false,          // 可交易
                usable = false,
                usableOnLimb = false,
                slotRotation = 0f,
                qualities = new List<CraftingQuality> { new CraftingQuality(DawnQualityId, 1f) },
                SpriteScale = 0.3f,
                InventoryIconScale = 3.333f,  // 0.3 × 3.333 = 1.0（物品栏标准大小）
                // 走 DS 自己的 CCL 稀释入口（LootPool.cs 的 MaterialEntries，权重 0.001）。
                // DropPool.None + 不设 WorldSpawnPerChunk → 不进 CCL 的类别池与显式池，
                // 因此不会被箱子/尸体抽到；出货完全由 ArsenalLootPool 在商人抽取时决定。
                DropPool = DropPool.None,
                WorldSpawnPerChunk = 0
            };

            ItemRegistry.Register(DawnMicrochipItemId, info, sprite);
        }

        /// <summary>当前装入的电池是否为龙域武库的龙源心量卡（按物品 id 判定）。</summary>
        private static bool IsDragonCell(Item item)
        {
            if (item == null || item.battery == null) return false;
            return item.battery.batteryType == DragonCellId;
        }

        /// <summary>龙域武库的龙源心量卡 id。</summary>
        internal const string DragonCellId = "dden.loongnova.dragon-breath-cell";


        private void RegisterPlasmaEmitter()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Experimental plasma emitter.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Experimental plasma emitter.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = PlasmaFallbackName,
                description = PlasmaFallbackDescription,
                category = "tool",
                tags = "tool",
                weight = 2.5f,
                value = 60,
                usable = true,
                usableWithLMB = true,
                usableOnLimb = true,
                destroyAtZeroCondition = false,
                autoAttack = true,
                onlyHoldInHands = true,
                slotRotation = 0f,
                rec = new Recognition(12),
                Battery = new BatteryProperties
                {
                    Preset = BatteryItem.BatteryPreset.Large,
                    SpawnWithBattery = true
                },
                SpriteScale = 1f,
                DropPool = DropPool.None,
                useAction = delegate (Body body, Item item)
                {
                    if (Plugin.IsOn && body != null && item != null && item.condition > 0f &&
                        HasBatteryCharge(item) && body.Attack(new AttackInfo
                    {
                        damage = 40f,
                        structuralDamage = 30f,
                        attackCooldownMult = 0.4f,
                        distance = 6.5f,
                        knockBack = 0f,
                        cooldown = 0.1f,
                        attackAnim = LoadLaserAnim(),
                        staminaUse = 0f,
                        piercing = false,
                        swingSounds = LasserSwingSounds,
                        volume = 0.8f,
                        physicalSwing = false,
                        rotateAmount = 2f,
                        doAttackAnim = false,
                        metalMoreDamage = true
                    }, 0))
                    {
                        // 等离子切割器的一半耗电（0.001 / 2）
                        item.battery.DrainCharge(0.0005f);
                    }
                },
                useLimbAction = delegate (Limb limb, Item item)
                {
                    if (!Plugin.IsOn || limb == null || item == null ||
                        item.condition <= 0f || !HasBatteryCharge(item)) return;

                    item.battery.DrainCharge(0.001f);
                    limb.skinHealth = Mathf.Max(0f, limb.skinHealth - 12f);
                    limb.bleedAmount *= 0.2f;
                    limb.pain += 45f;
                    Sound.Play("laser", limb.transform.position);
                }
            };

            ItemRegistry.Register(PlasmaItemId, info, sprite);
        }

        private void RegisterLegPack()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Experimental special leg pack.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Experimental special leg pack.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = LegPackFallbackName,
                description = LegPackFallbackDescription,
                category = "custom",
                tags = "battery",
                rec = new Recognition(14),
                weight = 0.7f,
                value = 45,
                decayMinutes = 240f,
                decayInfo = 5,
                destroyAtZeroCondition = false,
                usable = false,
                Container = new ContainerProperties
                {
                    Capacity = 11.5f,
                    MaxWeightPerItem = 4.5f,
                    EncumbranceReduction = BatteryEncumbranceMode.Unpowered(LegPackItemId)
                },
                Battery = new BatteryProperties
                {
                    Preset = BatteryItem.BatteryPreset.Large,
                    SpawnWithBattery = true
                },
                WornSprite = sprite,
                WornSpriteOffset = new Vector2(0f, -0.3f),
                wearable = true,
                desiredWearLimb = "ThighF",
                wearSlotId = "thigh",
                wearableArmor = 0.35f,
                wearableHitDurabilityLossMultiplier = 0.15f,
                wearableVisualOffset = 5,
                SpriteScale = 0.45f,
                DropPool = DropPool.None,
                InventoryIconScale = 1.5f
            };

            info.AddSpawnComponent<BatteryEncumbranceMode>();
            ItemRegistry.Register(LegPackItemId, info, sprite);
        }

        private void RegisterAutoBelt()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Auto-reloading ammo belt.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Auto-reloading ammo belt.png'（应与 DLL 同目录，可先用 bandolier 占位）。");

            var info = new CustomItemInfo
            {
                fullName = AutoBeltFallbackName,
                description = AutoBeltFallbackDescription,
                category = "container",
                tags = "battery",
                rec = new Recognition(12),
                weight = 0.8f,
                value = 45,
                decayMinutes = 300f,
                decayInfo = 7,
                destroyAtZeroCondition = false,
                usable = false,
                Container = new ContainerProperties
                {
                    Capacity = 9.0f,
                    MaxWeightPerItem = 0.55f,
                    EncumbranceReduction = 0.4f
                },
                Battery = new BatteryProperties
                {
                    Preset = BatteryItem.BatteryPreset.Large,
                    SpawnWithBattery = true
                },
                WornSprite = sprite,
                wearable = true,
                desiredWearLimb = "UpTorso",
                wearSlotId = "bandolier",
                wearableVisualOffset = 8,
                SpriteScale = 1f,
                DropPool = DropPool.None
            };

            info.AddSpawnComponent<AmmoBeltRules>();
            info.AddSpawnComponent<BatteryEncumbranceMode>();
            info.AddSpawnComponent<AmmoBeltAutoReload>();
            ItemRegistry.Register(AutoBeltItemId, info, sprite);
        }


        /// <summary>
        /// 冰玩偶配方（INT 6）：冰敷包（不消耗）、流体 250、MP3 播放器。
        /// </summary>
        private static void RegisterIceRecipe()
        {
            var items = new List<RecipeItem>
            {
                new RecipeItem(0f) { specific = true, specificId = "icepack", destroyItem = false },
                new RecipeItem(0f) { quality = new CraftingQuality("water", 250f), isLiquid = true },
                new RecipeItem(0f) { specific = true, specificId = "mp3player" }
            };

            RecipeRegistry.Register(new Recipe
            {
                INT = 6,
                category = (Recipes.RecipeCategory)3,
                result = new RecipeResult
                {
                    id = IceItemId,
                    amount = 1,
                    isLiquid = false,
                    resultCondition = 1f
                },
                items = items
            });
        }

        /// <summary>
        /// 促销牛奶盒：1500 ml 牛奶容器。容量与价值高于原版牛奶盒（1000 ml / value 3）。
        /// 不设 DropPool / WorldSpawnPerChunk，随 water 类别池自然掉落，与原版一致。
        /// </summary>
        private void RegisterPromoMilk()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Promo Milk.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Promo Milk.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = PromoMilkFallbackName,
                description = PromoMilkFallbackDescription,
                category = "water",
                slotRotation = -45f,
                usable = true,
                usableOnLimb = false,
                destroyAtZeroCondition = false,
                combineable = true,
                weight = 1.6f,
                scaleWeightWithCondition = true,
                value = 4,
                rec = new Recognition(5),
                capacity = 1500f,
                autoFill = true,
                defaultContents = new List<LiquidStack>
                {
                    new LiquidStack("milk", 1500f)
                },
                SpriteScale = 1f,
                useAction = delegate (Body body, Item item)
                {
                    if (!Plugin.IsOn || item == null) return;
                    WaterContainerItem water = item.GetComponent<WaterContainerItem>();
                    if (water != null) water.Drink(body);
                }
            };

            ItemRegistry.Register(PromoMilkItemId, info, sprite);
        }

        /// <summary>冰玩偶：数值同原版毛绒玩偶，value 1，32×32 贴图，99%/1% 双音效。</summary>
        private void RegisterIce()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Ice.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Ice.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = IceFallbackName,
                description = IceFallbackDescription,
                category = "utility",
                tags = "belttool",
                slotRotation = 0f,
                usable = true,
                usableOnLimb = false,
                destroyAtZeroCondition = true,
                weight = 0.15f,
                value = 1,
                rec = new Recognition(6),
                SpriteScale = 1f,
                DropPool = DropPool.None,
                useAction = delegate (Body body, Item item)
                {
                    if (!Plugin.IsOn || item == null) return;
                    IcePlush plush = item.GetComponent<IcePlush>();
                    if (plush != null) plush.Squeak();
                }
            };

            info.AddSpawnComponent<IcePlush>();
            ItemRegistry.Register(IceItemId, info, sprite);
        }


        /// <summary>可折叠工具箱：三段铰接的工具箱，可放背部，轻一点但容量略小。</summary>
        private void RegisterFoldableToolbox()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Foldable toolbox.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Foldable toolbox.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = FoldableBoxFallbackName,
                description = FoldableBoxFallbackDescription,
                category = "container",
                slotRotation = 0f,
                usable = false,
                usableOnLimb = false,
                destroyAtZeroCondition = true,
                // 原版工具箱只能手持；折叠版可以放进背包/背部位。
                onlyHoldInHands = false,
                decayMinutes = 540f,
                decayInfo = 5,
                weight = 3.7f,
                value = 40,
                rec = new Recognition(7),
                Container = new ContainerProperties
                {
                    Capacity = 8f,
                    MaxWeightPerItem = 5f,
                    EncumbranceReduction = 0.35f,
                    TagRestriction = Array.Empty<string>()
                },
                SpriteScale = 1f,
                DropPool = DropPool.None
            };

            ItemRegistry.Register(FoldableBoxItemId, info, sprite);
        }


        /// <summary>可折叠工具箱配方（INT 13）：工具箱、废料管 x2、废料板、木块、木板 x2。</summary>
        private static void RegisterFoldableBoxRecipe()
        {
            var items = new List<RecipeItem>
            {
                new RecipeItem(0f) { specific = true, specificId = "toolbox" },
                new RecipeItem(0f) { specific = true, specificId = "scraptube" },
                new RecipeItem(0f) { specific = true, specificId = "scraptube" },
                new RecipeItem(0f) { specific = true, specificId = "scrappanel" },
                new RecipeItem(0f) { specific = true, specificId = "woodcube" },
                new RecipeItem(0f) { specific = true, specificId = "woodpanel" },
                new RecipeItem(0f) { specific = true, specificId = "woodpanel" },
                new RecipeItem(0f) { quality = new CraftingQuality("cutting", 2f), destroyItem = false },
                new RecipeItem(0f) { quality = new CraftingQuality("hammering", 2f), destroyItem = false }
            };

            RecipeRegistry.Register(new Recipe
            {
                INT = 13,
                category = (Recipes.RecipeCategory)3,
                result = new RecipeResult
                {
                    id = FoldableBoxItemId,
                    amount = 1,
                    isLiquid = false,
                    resultCondition = 1f
                },
                items = items
            });
        }


        /// <summary>便携折叠箱：折叠工具箱的扩容版，容量更大、负重更低，可放背部。</summary>
        private void RegisterPortableBox()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Portable collapsible box.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Portable collapsible box.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = PortableBoxFallbackName,
                description = PortableBoxFallbackDescription,
                category = "container",
                slotRotation = 0f,
                usable = false,
                usableOnLimb = false,
                destroyAtZeroCondition = true,
                onlyHoldInHands = false,
                decayMinutes = 600f,
                decayInfo = 5,
                weight = 3.5f,
                value = 45,
                rec = new Recognition(9),
                Container = new ContainerProperties
                {
                    Capacity = 12f,
                    MaxWeightPerItem = 5.5f,
                    EncumbranceReduction = 0.25f,
                    TagRestriction = Array.Empty<string>()
                },
                SpriteScale = 1f,
                DropPool = DropPool.None
            };

            ItemRegistry.Register(PortableBoxItemId, info, sprite);
        }


        /// <summary>
        /// 便携折叠箱双配方（INT 14）：
        /// ET 版：可改造 2；普通版：可捶打 2。材料：可折叠工具箱、废料块、废料管 x2、
        /// 废料板 x3、细绳 x2、木板 x2、生化流体 25mL、可切割 2。
        /// </summary>
        private static void RegisterPortableBoxRecipe(bool hasET)
        {
            var items = new List<RecipeItem>
            {
                new RecipeItem(0f) { specific = true, specificId = FoldableBoxItemId },
                new RecipeItem(0f) { specific = true, specificId = "scrapcube" },
                new RecipeItem(0f) { specific = true, specificId = "scraptube" },
                new RecipeItem(0f) { specific = true, specificId = "scraptube" },
                new RecipeItem(0f) { specific = true, specificId = "scrappanel" },
                new RecipeItem(0f) { specific = true, specificId = "scrappanel" },
                new RecipeItem(0f) { specific = true, specificId = "scrappanel" },
                new RecipeItem(0f) { specific = true, specificId = "string" },
                new RecipeItem(0f) { specific = true, specificId = "string" },
                new RecipeItem(0f) { specific = true, specificId = "woodpanel" },
                new RecipeItem(0f) { specific = true, specificId = "woodpanel" },
                new RecipeItem(25f) { specific = true, specificId = "biochem", isLiquid = true },
                new RecipeItem(0f) { quality = new CraftingQuality("cutting", 2f), destroyItem = false }
            };
            items.Add(hasET
                ? new RecipeItem(0f) { quality = new CraftingQuality("modification", 2f), destroyItem = false }
                : new RecipeItem(0f) { quality = new CraftingQuality("hammering", 2f), destroyItem = false });

            RecipeRegistry.Register(new Recipe
            {
                INT = 14,
                category = (Recipes.RecipeCategory)3,
                result = new RecipeResult
                {
                    id = PortableBoxItemId,
                    amount = 1,
                    isLiquid = false,
                    resultCondition = 1f
                },
                items = items
            });
        }


        /// <summary>折叠重力箱：与重力袋融合的容器，装电池后有电时完全不计负重。</summary>
        private void RegisterGravityBox()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Collapsible gravity box.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Collapsible gravity box.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = GravityBoxFallbackName,
                description = GravityBoxFallbackDescription,
                category = "container",
                slotRotation = 0f,
                usable = false,
                usableOnLimb = false,
                destroyAtZeroCondition = false,
                onlyHoldInHands = false,
                decayMinutes = 480f,
                decayInfo = 5,
                weight = 3f,
                value = 55,
                rec = new Recognition(11),
                Container = new ContainerProperties
                {
                    Capacity = 18f,
                    MaxWeightPerItem = 6f,
                    EncumbranceReduction = BatteryEncumbranceMode.Unpowered(GravityBoxItemId),
                    TagRestriction = Array.Empty<string>()
                },
                Battery = new BatteryProperties
                {
                    Preset = BatteryItem.BatteryPreset.Large,
                    SpawnWithBattery = true
                },
                SpriteScale = 1f,
                DropPool = DropPool.None
            };

            info.AddSpawnComponent<BatteryEncumbranceMode>();
            ItemRegistry.Register(GravityBoxItemId, info, sprite);
        }


        /// <summary>
        /// 折叠重力箱双配方（INT 16）：
        /// ET 版：重力袋 x1、生化流体 45mL、可改造 2、工程化 1；
        /// 普通版：重力袋 x2、生化流体 55mL、可切割 2、可捶打 2。
        /// 公共材料：便携折叠箱、厚钛板、钛棒 x2、柔性玻璃 x2、一捆导线 x3、加工铜。
        /// </summary>
        private static void RegisterGravityBoxRecipe(bool hasET)
        {
            var items = new List<RecipeItem>
            {
                new RecipeItem(0f) { specific = true, specificId = PortableBoxItemId },
                new RecipeItem(0f) { specific = true, specificId = "gravbag" }
            };
            if (!hasET) items.Add(new RecipeItem(0f) { specific = true, specificId = "gravbag" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "titaniumslab" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "titaniumrod" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "titaniumrod" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "bundleofwires" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "bundleofwires" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "bundleofwires" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "processedcopper" });
            items.Add(new RecipeItem(hasET ? 45f : 55f) { specific = true, specificId = "biochem", isLiquid = true });
            if (hasET)
            {
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("modification", 2f), destroyItem = false });
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("engineering", 1f), destroyItem = false });
            }
            else
            {
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("cutting", 2f), destroyItem = false });
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("hammering", 2f), destroyItem = false });
            }

            RecipeRegistry.Register(new Recipe
            {
                INT = 16,
                category = (Recipes.RecipeCategory)3,
                result = new RecipeResult
                {
                    id = GravityBoxItemId,
                    amount = 1,
                    isLiquid = false,
                    resultCondition = 1f
                },
                items = items
            });
        }

        /// <summary>加载插件目录下的音频（相对 DLL 所在文件夹）。</summary>
        internal static AudioClip LoadAudio(string relativePath)
        {
            try
            {
                return AssetLoader.LoadAudioFromPluginFolder(Instance, relativePath);
            }
            catch (Exception ex)
            {
                LogWarning("[DS Tool Extension] 音频加载失败 '" + relativePath + "'：" + ex.Message);
                return null;
            }
        }

        /// <summary>改装防爆头盔：防暴头盔改造版，护甲 3、受击不损耐久、顶部头灯（Large 电池，有电才亮）。</summary>
        private void RegisterBlastHelmet()
        {
            Sprite sprite = AssetLoader.LoadSpriteFromPluginFolder(this, "figure/Modified blast helmet.png", 8f);
            if (sprite == null)
                Logger.LogWarning("[DS Tool Extension] 未找到图标 'figure/Modified blast helmet.png'（应与 DLL 同目录）。");

            var info = new CustomItemInfo
            {
                fullName = BlastHelmetFallbackName,
                description = BlastHelmetFallbackDescription,
                category = "custom",
                tags = "battery",
                rec = new Recognition(12),
                weight = 1f,
                value = 60,
                untradeable = true,
                usable = false,
                usableOnLimb = false,
                wearable = true,
                desiredWearLimb = "Head",
                wearSlotId = "hat",
                wearableArmor = 3f,
                wearableHitDurabilityLossMultiplier = 0f,
                wearableIsolation = 0.2f,
                wearableVisualOffset = 8,
                destroyAtZeroCondition = false,
                Battery = new BatteryProperties
                {
                    Preset = BatteryItem.BatteryPreset.Large,
                    SpawnWithBattery = true
                },
                SpriteScale = 1f,
                DropPool = DropPool.None
            };

            info.AddSpawnComponent<BlastHelmetLight>();
            ItemRegistry.Register(BlastHelmetItemId, info, sprite);
        }

        /// <summary>
        /// 改装防爆头盔双配方（INT 18）：
        /// ET 版：可改造 4 / 可切割 2；普通版：可切割 2 / 可捶打 2。
        /// 材料：防暴头盔、头灯、厚钛板、加工铜、电路板（≥80%）、一捆导线、柔性玻璃、生化流体。
        /// </summary>
        private static void RegisterBlastHelmetRecipe(bool hasET)
        {
            var items = new List<RecipeItem>
            {
                new RecipeItem(0f) { specific = true, specificId = "riothelmet" },
                new RecipeItem(0f) { specific = true, specificId = "headlamp" },
                new RecipeItem(0f) { specific = true, specificId = "titaniumslab" },
                new RecipeItem(0f) { specific = true, specificId = "processedcopper" },
                new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" }
            };
            if (!hasET) items.Add(new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "bundleofwires" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "bundleofwires" });
            if (!hasET) items.Add(new RecipeItem(0f) { specific = true, specificId = "bundleofwires" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
            if (!hasET) items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
            items.Add(new RecipeItem(hasET ? 40f : 50f) { specific = true, specificId = "biochem", isLiquid = true });
            if (hasET)
            {
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("modification", 4f), destroyItem = false });
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("cutting", 2f), destroyItem = false });
            }
            else
            {
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("cutting", 2f), destroyItem = false });
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("hammering", 2f), destroyItem = false });
            }

            RecipeRegistry.Register(new Recipe
            {
                INT = 18,
                category = (Recipes.RecipeCategory)1,
                result = new RecipeResult
                {
                    id = BlastHelmetItemId,
                    amount = 1,
                    isLiquid = false,
                    resultCondition = 1f
                },
                items = items
            });
        }

        /// <summary>
        /// 自动装填子弹带双配方（INT 15）：
        /// ET 版：工程化 1 / 可改造 4 / 可切割 2；普通版：可切割 2 / 可捶打 2。
        /// </summary>
        private static void RegisterAutoBeltRecipe(bool hasET)
        {
            var items = new List<RecipeItem>
            {
                new RecipeItem(0f) { specific = true, specificId = "bandolier" },
                new RecipeItem(0f) { specific = true, specificId = "titaniumrod" },
                new RecipeItem(0f) { specific = true, specificId = "titaniumrod" },
                new RecipeItem(0f) { specific = true, specificId = "processedcopper" },
                new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" }
            };
            if (!hasET) items.Add(new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "bundleofwires" });
            if (!hasET) items.Add(new RecipeItem(0f) { specific = true, specificId = "bundleofwires" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
            if (!hasET) items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
            items.Add(new RecipeItem(40f) { specific = true, specificId = "biochem", isLiquid = true });
            if (hasET)
            {
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("engineering", 1f), destroyItem = false });
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("modification", 4f), destroyItem = false });
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("cutting", 2f), destroyItem = false });
            }
            else
            {
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("cutting", 2f), destroyItem = false });
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("hammering", 2f), destroyItem = false });
            }

            RecipeRegistry.Register(new Recipe
            {
                INT = 15,
                category = (Recipes.RecipeCategory)1,
                result = new RecipeResult
                {
                    id = AutoBeltItemId,
                    amount = 1,
                    isLiquid = false,
                    resultCondition = 1f
                },
                items = items
            });
        }
        /// <summary>
        /// 钻机双配方：装 EnhancedTools 用工程化/可改造品质，否则用可捶打/可切割品质。
        /// 材料：重型钻机、厚钛板（titaniumslab）、中型电池（≥25%）、电路板（≥80%）×2、
        /// 一捆导线 ×3、铁钉、钛棒（titaniumrod）、生化流体 50mL。
        /// </summary>
        private static void RegisterDrillRecipe(bool hasET)
        {
            var recipe = new Recipe
            {
                INT = 17,
                category = (Recipes.RecipeCategory)1,
                result = new RecipeResult
                {
                    id = DrillItemId,
                    amount = 1,
                    isLiquid = false,
                    resultCondition = 1f
                },
                items = new List<RecipeItem>
                {
                    new RecipeItem(0f) { specific = true, specificId = "heavydrill" },
                    new RecipeItem(0f) { specific = true, specificId = "titaniumslab" },
                    new RecipeItem(0.25f) { specific = true, specificId = "mediumbattery" },
                    new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" },
                    new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" },
                    new RecipeItem(0f) { specific = true, specificId = "bundleofwires" },
                    new RecipeItem(0f) { specific = true, specificId = "bundleofwires" },
                    new RecipeItem(0f) { specific = true, specificId = "bundleofwires" },
                    new RecipeItem(0f) { specific = true, specificId = "nails" },
                    new RecipeItem(0f) { specific = true, specificId = "titaniumrod" },
                    new RecipeItem(50f) { specific = true, specificId = "biochem", isLiquid = true },
                    hasET
                        ? new RecipeItem(0f) { quality = new CraftingQuality("engineering", 1f), destroyItem = false }
                        : new RecipeItem(0f) { quality = new CraftingQuality("hammering", 1f), destroyItem = false },
                    hasET
                        ? new RecipeItem(0f) { quality = new CraftingQuality("modification", 4f), destroyItem = false }
                        : new RecipeItem(0f) { quality = new CraftingQuality("cutting", 1f), destroyItem = false }
                }
            };
            RecipeRegistry.Register(recipe);
        }

        /// <summary>
        /// 黎明重构钻机配方（INT 17）：
        /// 实验性钛合金钻机 + 等离子束发射器各一、厚钛板 ×2、大电池（≥25%）、
        /// 一捆导线 ×2、电路板（≥80%）×2、加工铜 ×2；
        /// ET 版用工程化 2 / 可改造 4，普通版用可捶打 4 / 可切割 4。
        /// </summary>
        private static void RegisterDawnDrillRecipe(bool hasET)
        {
            bool hasLN = Chainloader.PluginInfos != null &&
                Chainloader.PluginInfos.ContainsKey(LoongNovaGuid);
            if (hasLN && !AllItemsRegistered(LoongNovaRecipeItemIds))
            {
                Plugin.LogWarning("[DS Tool Extension] 龙域武库版配方依赖的物品不完整，黎明重构钻机配方回退普通版。");
                hasLN = false;
            }

            List<RecipeItem> items;
            if (hasLN)
            {
                // 龙域武库版：LN 四件组件（电磁动力构件 ×2）+ 龙化/黎明化双品质门槛。
                items = new List<RecipeItem>
                {
                    new RecipeItem(0f) { specific = true, specificId = DrillItemId },
                    new RecipeItem(0f) { specific = true, specificId = PlasmaItemId },
                    new RecipeItem(0f) { specific = true, specificId = "dden.loongnova.heavy-engineering-component" },
                    new RecipeItem(0f) { specific = true, specificId = "dden.loongnova.quantum-data-register" },
                    new RecipeItem(0f) { specific = true, specificId = "dden.loongnova.electromagnetic-drive-component" },
                    new RecipeItem(0f) { specific = true, specificId = "dden.loongnova.electromagnetic-drive-component" },
                    new RecipeItem(0f) { specific = true, specificId = "dden.loongnova.energy-component" },
                    new RecipeItem(0f) { quality = new CraftingQuality("loongnova.dragonization", 200f), destroyItem = false },
                    new RecipeItem(0f) { quality = new CraftingQuality(DawnQualityId, 1f), destroyItem = false }
                };
            }
            else
            {
                // 原版：不使用 EnhancedTools 的工程化/可改造，固定为可捶打 + 可切割。
                items = new List<RecipeItem>
                {
                    new RecipeItem(0f) { specific = true, specificId = DrillItemId },
                    new RecipeItem(0f) { specific = true, specificId = PlasmaItemId },
                    new RecipeItem(0f) { specific = true, specificId = "titaniumslab" },
                    new RecipeItem(0f) { specific = true, specificId = "titaniumslab" },
                    new RecipeItem(0.25f) { specific = true, specificId = "largebattery" },
                    new RecipeItem(0f) { specific = true, specificId = "bundleofwires" },
                    new RecipeItem(0f) { specific = true, specificId = "bundleofwires" },
                    new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" },
                    new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" },
                    new RecipeItem(0f) { specific = true, specificId = "processedcopper" },
                    new RecipeItem(0f) { specific = true, specificId = "processedcopper" },
                    new RecipeItem(0f) { quality = new CraftingQuality(DawnQualityId, 1f), destroyItem = false },
                    new RecipeItem(0f) { quality = new CraftingQuality("hammering", 4f), destroyItem = false },
                    new RecipeItem(0f) { quality = new CraftingQuality("cutting", 4f), destroyItem = false }
                };
            }

            RecipeRegistry.Register(new Recipe
            {
                INT = 17,
                category = (Recipes.RecipeCategory)1,
                result = new RecipeResult
                {
                    id = DawnDrillItemId,
                    amount = 1,
                    isLiquid = false,
                    resultCondition = 1f
                },
                items = items
            });
        }


        /// <summary>
        /// 等离子束发射器配方（INT 17，同钻机）：等离子切割器、加工铜、中型电池（≥25%）、
        /// 电路板（≥80%）、一捆导线 ×4、铁钉 ×2、厚钛板、钛板 ×2、生化流体 50mL；
        /// 普通版用可捶打/可切割，ET 版用工程化/可改造。
        /// </summary>
        private static void RegisterPlasmaRecipe(bool hasET)
        {
            var recipe = new Recipe
            {
                INT = 17,
                category = (Recipes.RecipeCategory)1,
                result = new RecipeResult
                {
                    id = PlasmaItemId,
                    amount = 1,
                    isLiquid = false,
                    resultCondition = 1f
                },
                items = new List<RecipeItem>
                {
                    new RecipeItem(0f) { specific = true, specificId = "plasmacutter" },
                    new RecipeItem(0f) { specific = true, specificId = "processedcopper" },
                    new RecipeItem(0.25f) { specific = true, specificId = "mediumbattery" },
                    new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" },
                    new RecipeItem(0f) { specific = true, specificId = "bundleofwires" },
                    new RecipeItem(0f) { specific = true, specificId = "bundleofwires" },
                    new RecipeItem(0f) { specific = true, specificId = "bundleofwires" },
                    new RecipeItem(0f) { specific = true, specificId = "bundleofwires" },
                    new RecipeItem(0f) { specific = true, specificId = "nails" },
                    new RecipeItem(0f) { specific = true, specificId = "nails" },
                    new RecipeItem(0f) { specific = true, specificId = "titaniumslab" },
                    new RecipeItem(0f) { specific = true, specificId = "titaniumsheet" },
                    new RecipeItem(0f) { specific = true, specificId = "titaniumsheet" },
                    new RecipeItem(50f) { specific = true, specificId = "biochem", isLiquid = true },
                    hasET
                        ? new RecipeItem(0f) { quality = new CraftingQuality("engineering", 1f), destroyItem = false }
                        : new RecipeItem(0f) { quality = new CraftingQuality("hammering", 1f), destroyItem = false },
                    hasET
                        ? new RecipeItem(0f) { quality = new CraftingQuality("modification", 4f), destroyItem = false }
                        : new RecipeItem(0f) { quality = new CraftingQuality("cutting", 1f), destroyItem = false }
                }
            };
            RecipeRegistry.Register(recipe);
        }

        /// <summary>
        /// 实验性特种腿包双配方（INT 15）：
        /// ET 版用工程化/可改造/可切割；普通版用可切割/可捶打。
        /// </summary>
        private static void RegisterLegPackRecipe(bool hasET)
        {
            var items = new List<RecipeItem>
            {
                new RecipeItem(0f) { specific = true, specificId = hasET ? "opslegpouch" : "legpouch" },
                new RecipeItem(0f) { specific = true, specificId = "titaniumsheet" }
            };
            if (hasET)
            {
                items.Add(new RecipeItem(0f) { specific = true, specificId = "titaniumsheet" });
                items.Add(new RecipeItem(0f) { specific = true, specificId = "titaniumsheet" });
            }
            else
            {
                for (int i = 0; i < 4; i++) items.Add(new RecipeItem(0f) { specific = true, specificId = "titaniumsheet" });
            }
            items.Add(new RecipeItem(0f) { specific = true, specificId = "titaniumrod" });
            if (!hasET) items.Add(new RecipeItem(0f) { specific = true, specificId = "titaniumrod" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "processedcopper" });
            if (!hasET) items.Add(new RecipeItem(0f) { specific = true, specificId = "processedcopper" });
            items.Add(new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" });
            if (!hasET) items.Add(new RecipeItem(0.8f) { specific = true, specificId = "circuitboard" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "bundleofwires" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "bundleofwires" });
            if (hasET)
            {
                items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
                items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
            }
            else
            {
                items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
                items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
                items.Add(new RecipeItem(0f) { specific = true, specificId = "flexiglass" });
            }
            items.Add(new RecipeItem(0f) { specific = true, specificId = "plasticchunk" });
            items.Add(new RecipeItem(0f) { specific = true, specificId = "plasticchunk" });
            items.Add(new RecipeItem(hasET ? 35f : 45f) { specific = true, specificId = "biochem", isLiquid = true });
            if (hasET)
            {
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("engineering", 1f), destroyItem = false });
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("modification", 4f), destroyItem = false });
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("cutting", 1f), destroyItem = false });
            }
            else
            {
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("cutting", 1f), destroyItem = false });
                items.Add(new RecipeItem(0f) { quality = new CraftingQuality("hammering", 1f), destroyItem = false });
            }

            RecipeRegistry.Register(new Recipe
            {
                INT = 15,
                category = (Recipes.RecipeCategory)1,
                result = new RecipeResult
                {
                    id = LegPackItemId,
                    amount = 1,
                    isLiquid = false,
                    resultCondition = 1f
                },
                items = items
            });
        }

        // CCL 的 Locale.LoadLanguage 后缀会先合并 zh-CN.json / EN.json 到 Locale.currentLang；
        // 这里再（priority 低 = 后执行）把物品文本更新为当前语言，切换语言即时生效。
        // HarmonyX 的 PatchAll(Assembly) 只处理带类级 [HarmonyPatch] 的类型，所以补丁方法必须放在
        // 独立的 LocaleLoadLanguagePatch 类里；写在 Plugin 的方法上不会被挂载（1.9.8 及之前如此）。
        internal static void OnLocaleLoaded()
        {
            try
            {
                UpdateItemText(DrillItemId, DrillFallbackName, DrillFallbackDescription);
                UpdateItemText(DawnDrillItemId, DawnDrillFallbackName, DawnDrillFallbackDescription);
                UpdateItemText(DawnMicrochipItemId, DawnMicrochipFallbackName, DawnMicrochipFallbackDescription);
                UpdateItemText(PlasmaItemId, PlasmaFallbackName, PlasmaFallbackDescription);
                UpdateItemText(LegPackItemId, LegPackFallbackName, LegPackFallbackDescription);
                UpdateItemText(AutoBeltItemId, AutoBeltFallbackName, AutoBeltFallbackDescription);
                UpdateItemText(BlastHelmetItemId, BlastHelmetFallbackName, BlastHelmetFallbackDescription);
                UpdateItemText(IceItemId, IceFallbackName, IceFallbackDescription);
                UpdateItemText(FoldableBoxItemId, FoldableBoxFallbackName, FoldableBoxFallbackDescription);
                UpdateItemText(PortableBoxItemId, PortableBoxFallbackName, PortableBoxFallbackDescription);
                UpdateItemText(GravityBoxItemId, GravityBoxFallbackName, GravityBoxFallbackDescription);
                UpdateItemText(PromoMilkItemId, PromoMilkFallbackName, PromoMilkFallbackDescription);
            }
            catch (Exception ex)
            {
                Instance?.Logger.LogWarning("[DS Tool Extension] 语言同步失败：" + ex.Message);
            }
        }

        private static void UpdateItemText(string id, string fallbackName, string fallbackDescription)
        {
            if (Item.GlobalItems == null || !Item.GlobalItems.TryGetValue(id, out var info) || info == null) return;
            info.fullName = LocaleRegistry.Get("item", id, fallbackName);
            info.description = LocaleRegistry.Get("item", id + "dsc", fallbackDescription);
        }
    }


    // 类级 [HarmonyPatch] 才会被 HarmonyX.PatchAll(Assembly) 收录；方法级注解必须在这里。
    [HarmonyPatch(typeof(Locale), "LoadLanguage")]
    internal static class LocaleLoadLanguagePatch
    {
        [HarmonyPriority(100)]
        [HarmonyPostfix]
        private static void Postfix()
        {
            Plugin.OnLocaleLoaded();
        }
    }

    // DDEN CUmodM 的 L1 接入（零引用，反射约定）：实验性 + 中英双语
    public static class DdenBridge
    {
        private static string _language = "zh-CN";

        public static ConfigFile DdenConfig => Plugin.Instance != null ? Plugin.Instance.Config : null;

        public static string DdenTitle => "DS Tool Extension";

        public static string DdenSummary
        {
            get
            {
                // DDEN 总览读取这里时 DDEN.Shared 一定已加载：幂等补登记文档，
                // 覆盖 DS 的 Awake 跑得比 DDEN.Shared 早、当时反射不到 DdenDocs 的情况。
                DdenDocs();
                if (Plugin.Instance == null) return Ts("未加载", "Not loaded");
                return Plugin.IsOn ? Ts("运行中", "Running") : Ts("已禁用", "Disabled");
            }
        }

        public static void DdenSetLanguage(string language)
        {
            _language = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh-CN";
        }

        public static string DdenLocalize(string original, string language)
        {
            if (string.IsNullOrEmpty(original)) return original;
            if (!string.Equals(language, "en", StringComparison.OrdinalIgnoreCase)) return original;
            return DdenText.En(original);
        }

        public static IDictionary<string, string> DdenConfigMetadata(ConfigEntryBase entry)
        {
            if (entry == null) return null;
            var fields = new Dictionary<string, string>();
            switch (entry.Definition.Key)
            {
                case "Enabled":
                    fields["label"] = "启用";
                    fields["experimental"] = "false";
                    break;
                case "DebugLog":
                    fields["label"] = "日志";
                    fields["experimental"] = "false";
                    break;

                default:
                    return null;
            }
            return fields;
        }

        private static bool _docsRegistered;

        public static void DdenDocs()
        {
            if (_docsRegistered) return;
            var type = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "DDEN.Shared")?.GetType("DDEN.Shared.DdenDocs");
            var method = type?.GetMethod("Add", new[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(bool) });
            if (method == null || DdenConfig == null) return;
            foreach (var pair in DdenConfig)
            {
                string what, fixes, how;
                bool restart;
                switch (pair.Key.Key)
                {
                    case "Enabled":
                        what = "启用后注册 DS 的自定义工具、容器、装备、材料和配方，并注入指定战利品池。";
                        fixes = "关闭后立即停用自动装填、枪械装填交互和头灯，并停止电池状态驱动的负重倍率切换；已注册物品与配方不会从当前存档移除，需重启重新注册。";
                        how = "通过 CCL 注册物品与配方，指定战利品池由 DS 的动态稀释逻辑处理。";
                        restart = true;
                        break;
                    case "DebugLog":
                        what = "输出循环音效等调试日志。";
                        fixes = "排查音效问题时开启。";
                        how = "仅影响日志输出，不影响功能。";
                        restart = false;
                        break;

                    default:
                        what = pair.Value.Description.Description;
                        fixes = "";
                        how = "";
                        restart = false;
                        break;
                }
                method.Invoke(null, new object[] { pair.Key.Section, pair.Key.Key, what, fixes, how, "否", "无", restart });
            }
            _docsRegistered = true;
        }

        private static string Ts(string zh, string en) => _language == "en" ? en : zh;
    }

    internal static class DdenText
    {
        internal static string En(string zh)
        {
            if (zh == null) return null;
            switch (zh)
            {
                case "启用 DS 工具扩展。": return "Enable DS Tool Extension.";
                case "启用 DS 工具扩展（物品注册改动需重启游戏生效）。": return "Enable DS Tool Extension (item registration changes require a restart).";
                case "输出循环音效等调试日志（默认关闭）。": return "Output debug logs such as the loop sound (off by default).";
                case "启用": return "Enable";
                case "日志": return "Log";
                case "尸体刷新": return "Corpse spawn";
                case "未加载": return "Not loaded";
                case "运行中": return "Running";
                case "已禁用": return "Disabled";
                case "启用后注册 DS 的自定义工具、容器、装备、材料和配方，并注入指定战利品池。": return "Registers DS custom tools, containers, equipment, materials and recipes, and adds eligible items to selected loot pools.";
                case "关闭后立即停用自动装填、枪械装填交互和头灯，并停止电池状态驱动的负重倍率切换；已注册物品与配方不会从当前存档移除，需重启重新注册。": return "Disables auto-reloading, shotgun loading and the helmet light, and stops battery-driven encumbrance switching. Already registered items and recipes remain until restart.";
                case "通过 CCL 注册物品与配方，指定战利品池由 DS 的动态稀释逻辑处理。": return "Registers items and recipes through CCL and uses DS dynamic dilution for eligible loot pools.";
                case "输出循环音效等调试日志。": return "Output debug logs such as the loop sound.";
                case "排查音效问题时开启。": return "Enable when troubleshooting sound issues.";
                case "仅影响日志输出，不影响功能。": return "Only affects log output, not functionality.";
                default: return zh;
            }
        }
    }
}





































