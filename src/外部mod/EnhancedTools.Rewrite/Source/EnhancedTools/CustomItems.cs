using System.Collections.Generic;
using CUCoreLib.Data;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EnhancedTools;

public static class CustomItems
{
	private static void CreateRopeLight(GameObject rope, Vector2 position, string name)
	{
		GameObject gameObject = new GameObject(name);
		gameObject.transform.SetParent(rope.transform);
		gameObject.transform.position = position;
		Light2D light2D = gameObject.AddComponent<Light2D>();
		light2D.lightType = Light2D.LightType.Point;
		light2D.intensity = 0.5f;
		light2D.pointLightInnerRadius = 0.5f;
		light2D.pointLightOuterRadius = 3f;
	}

	public static void RegisterCustomItems()
	{
		Sprite icon = PluginResources.LoadSprite("images/impromapouch.png");
		Sprite icon2 = PluginResources.LoadSprite("images/advmapouch.png");
		Sprite icon3 = PluginResources.LoadSprite("images/milimapouch.png");
		Sprite icon4 = PluginResources.LoadSprite("images/labmapouch.png");
		Sprite sprite = PluginResources.LoadSprite("images/wovenpack.png");
		Sprite sprite2 = PluginResources.LoadSprite("images/explopack.png");
		Sprite sprite3 = PluginResources.LoadSprite("images/operpack.png");
		Sprite icon5 = PluginResources.LoadSprite("images/expandbelt.png");
		Sprite icon6 = PluginResources.LoadSprite("images/lightarmorbelt.png");
		Sprite icon7 = PluginResources.LoadSprite("images/labbelt.png");
		Sprite icon8 = PluginResources.LoadSprite("images/ivlegpouch.png");
		Sprite sprite4 = PluginResources.LoadSprite("images/camolegpouch.png");
		Sprite sprite5 = PluginResources.LoadSprite("images/opslegpouch.png");
		Sprite icon9 = PluginResources.LoadSprite("images/opsliquidlegpouch.png");
		Sprite liquidMask = PluginResources.LoadSprite("images/ivlegpouchfilled.png");
		Sprite sprite6 = PluginResources.LoadSprite("images/medfanny.png");
		Sprite icon10 = PluginResources.LoadSprite("images/reinforcedmedpack.png");
		Sprite sprite7 = PluginResources.LoadSprite("images/surgicalrig.png");
		Sprite value = PluginResources.LoadSprite("images/surgicalrigUpTorso.png");
		Sprite sprite8 = PluginResources.LoadSprite("images/clothslipones.png");
		Sprite sprite9 = PluginResources.LoadSprite("images/trailrunners.png");
		Sprite icon11 = PluginResources.LoadSprite("images/schematic.png");
		Sprite icon12 = PluginResources.LoadSprite("images/refittedwrench.png");
		Sprite icon13 = PluginResources.LoadSprite("images/standardcanteen.png");
		Sprite icon14 = PluginResources.LoadSprite("images/bushwhacker.png");
		Sprite icon15 = PluginResources.LoadSprite("images/mattock.png");
		Sprite icon16 = PluginResources.LoadSprite("images/enhancedmachete.png");
		Sprite icon17 = PluginResources.LoadSprite("images/enhancedpickaxe.png");
		Sprite icon18 = PluginResources.LoadSprite("images/rehabicepack.png");
		Sprite icon19 = PluginResources.LoadSprite("images/autocharger.png");
		Sprite icon20 = PluginResources.LoadSprite("images/heatingcage.png");
		Sprite icon21 = PluginResources.LoadSprite("images/gravbagv2.png");
		Sprite icon22 = PluginResources.LoadSprite("images/rapidchestdrain.png");
		Sprite icon23 = PluginResources.LoadSprite("images/diverope.png");
		Sprite icon24 = PluginResources.LoadSprite("images/advtourniquet.png");
		Sprite icon25 = PluginResources.LoadSprite("images/aru.png");
		Sprite icon26 = PluginResources.LoadSprite("images/bathtowel.png");
		Sprite value2 = PluginResources.LoadSprite("images/doublewrapfoot.png");
		Sprite value3 = PluginResources.LoadSprite("images/doublewraphandb.png");
		Sprite value4 = PluginResources.LoadSprite("images/doublewraphandf.png");
		Sprite sprite10 = PluginResources.LoadSprite("images/doublewrapsarm.png");
		Sprite value5 = PluginResources.LoadSprite("images/hardwrapfoot.png");
		Sprite value6 = PluginResources.LoadSprite("images/hardwraphandb.png");
		Sprite value7 = PluginResources.LoadSprite("images/hardwraphandf.png");
		Sprite sprite11 = PluginResources.LoadSprite("images/hardwrapsarm.png");
		Sprite icon27 = PluginResources.LoadSprite("images/motorcyclehelmet.png");
		Sprite normalSprite = PluginResources.LoadSprite("images/liquidcentrifugev2.png");
		Sprite sprite12 = PluginResources.LoadSprite("images/liquidcentrifugev2alt.png");
		Sprite liquidMask2 = PluginResources.LoadSprite("images/liquidcentrifugev2filled.png");
		Sprite lightsSprite = PluginResources.LoadSprite("images/liquidcentrifugev2lights.png");
		LiquidCentrifugeV2Behaviour.normalSprite = normalSprite;
		LiquidCentrifugeV2Behaviour.altSprite = sprite12;
		LiquidCentrifugeV2Behaviour.lightsSprite = lightsSprite;
		ItemRegistry.Register("liquidcentrifugev2", new CustomItemInfo
		{
			fullName = "Liquid Centrifuge V2",
			description = "A precisely calibrated handheld centrifuge with a 1.6L capacity. The separation process is gentler and causes no liquid loss whatsoever, though it requires a longer recharge time of 3 minutes.",
			category = "custom",
			tags = "belttool",
			rec = new Recognition(13),
			weight = 2f,
			value = 35,
			usable = true,
			usableOnLimb = false,
			destroyAtZeroCondition = false,
			slotRotation = -45f,
			capacity = 1600f,
			autoFill = false,
			scaleWeightWithCondition = true,
			scaleConditionToward = 0.4f,
			SpriteScale = 1f,
			LiquidMask = liquidMask2,
			useAction = (Body body, Item item) =>
			{
				// 分离/冷却/联机分工见 LiquidCentrifugeV2Behaviour.Use。
				LiquidCentrifugeV2Behaviour centrifuge = item.GetComponent<LiquidCentrifugeV2Behaviour>();
				if (centrifuge != null)
				{
					centrifuge.Use(body);
				}
			}
		}.AddSpawnComponent<LiquidCentrifugeV2Behaviour>(), sprite12);
		ItemRegistry.Register("motorcyclehelmet", new CustomItemInfo
		{
			fullName = "Motorcycle Helmet",
			description = "A helmet with a reinforced shell and padded interior. Covers the entire head and gives a sense of security.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(14),
			weight = 0.8f,
			value = 32,
			usable = false,
			usableOnLimb = false,
			destroyAtZeroCondition = true,
			wearable = true,
			desiredWearLimb = "Head",
			wearSlotId = "hat",
			wearableArmor = 1.5f,
			wearableHitDurabilityLossMultiplier = 0.55f,
			wearableIsolation = 0.14f,
			wearableVisualOffset = 8,
			SpriteScale = 1f
		}, icon27);
		ItemRegistry.Register("hardwraps", new CustomItemInfo
		{
			fullName = "Hardened Wraps",
			description = "Crushed hardened carcass shell powder mixed with resin, sacrificed insulation yet the fabric becomes resilient.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(9),
			weight = 0.18f,
			value = 15,
			decayMinutes = 360f,
			decayInfo = 6,
			usable = false,
			wearable = true,
			desiredWearLimb = "DownArmF",
			wearSlotId = "wraps",
			wearableHitDurabilityLossMultiplier = 0.25f,
			wearableArmor = 0.35f,
			wearableVisualOffset = 2,
			WornSprite = sprite11,
			MultiWornSprites = new Dictionary<string, Sprite>
			{
				["DownArmB"] = sprite11,
				["HandF"] = value7,
				["HandB"] = value6,
				["FootF"] = value5,
				["FootB"] = value5
			}
		}, sprite11);
		ItemRegistry.Register("doublewraps", new CustomItemInfo
		{
			fullName = "Double Wraps",
			description = "Two layers of gauze wound in a crisscross pattern provide a thicker buffer. A well-balanced upgrade offering both protection and warmth.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(7),
			weight = 0.12f,
			value = 13,
			decayMinutes = 300f,
			decayInfo = 6,
			usable = false,
			wearable = true,
			desiredWearLimb = "DownArmF",
			wearSlotId = "wraps",
			wearableIsolation = 0.1f,
			wearableHitDurabilityLossMultiplier = 0.3f,
			wearableArmor = 0.3f,
			wearableVisualOffset = 2,
			WornSprite = sprite10,
			MultiWornSprites = new Dictionary<string, Sprite>
			{
				["DownArmB"] = sprite10,
				["HandF"] = value4,
				["HandB"] = value3,
				["FootF"] = value2,
				["FootB"] = value2
			},
			qualities = new List<CraftingQuality>
			{
				new CraftingQuality("rippable", 1f)
			}
		}, sprite10);
		ItemRegistry.Register("bathtowel", new CustomItemInfo
		{
			fullName = "Bath Towel",
			description = "A clean, comfortable and sterile cloth, perfect for getting every speck of dirt and grime off your body. Drag it in the inventory to dry and clean your body, increase a small amount of mood.",
			category = "custom",
			tags = "medicine",
			rec = new Recognition(7),
			weight = 0.8f,
			value = 14,
			usable = true,
			rotSpeed = 0f,
			destroyAtZeroCondition = false,
			useAction = (Body body, Item item) =>
			{
				if (!(item.condition < 0.01f))
				{
					body.wetness -= 0.5f;
					body.dirtyness -= 25f;
					body.happiness += 0.05f;
					item.condition -= 0.05f;
					Sound.Play("splint", body.transform.position);
				}
			},
			usableOnLimb = false,
			SpriteScale = 0.75f
		}, icon26);
		ItemRegistry.Register("advtourniquet", new CustomItemInfo
		{
			fullName = "Gradual Tourniquet",
			description = "Advanced tourniquet, applying pressure in a gentler gradient. Effective hemostasis with reduced pain and durability loss. Still requires periodic release.",
			category = "medical",
			usable = false,
			usableOnLimb = true,
			destroyAtZeroCondition = true,
			weight = 0.24f,
			value = 14,
			tags = "medicine",
			rec = new Recognition(10),
			useLimbAction = (Limb limb, Item item) =>
			{
				if (!limb.isVital && limb != limb.body.limbs[2] && !limb.GetComponent<AdvancedTourniquetScript>())
				{
					AdvancedTourniquetScript advancedTourniquetScript = limb.gameObject.AddComponent<AdvancedTourniquetScript>();
					advancedTourniquetScript.condition = item.condition;
					if (EnhancedTools.Rewrite.MultiplayerAuthority.CanSimulate)
					{
						// 单机/主机：真实绑上并消耗物品（物品销毁由 Together 同步）。
						Object.Destroy(item.gameObject);
					}
					else
					{
						// 客机：Together 会把这次使用发给主机执行；本地只放一个预测镜像，稍后以主机列表为准。
						advancedTourniquetScript.Mirror = true;
						TourniquetSync.RequestSoon();
					}
				}
			}
		}, icon24);
		ItemRegistry.Register("aru", new CustomItemInfo
		{
			fullName = "A.R.U.",
			description = "Personal automated emergency resuscitation unit. Maintains blood pressure and monitors heart rate. Automatically analyzes cardiac arrest and performs defibrillation when necessary.It might be a little big for you, but there aren't many things that can save your life in an emergency.",
			category = "custom",
			tags = "medicine",
			rec = new Recognition(9),
			weight = 1.4f,
			value = 35,
			slotRotation = -45f,
			destroyAtZeroCondition = false,
			Battery = new BatteryProperties
			{
				Preset = BatteryItem.BatteryPreset.Large,
				SpawnWithBattery = false
			},
			usableOnLimb = false,
			wearable = true,
			wearableCanBeHeld = true,
			desiredWearLimb = "UpTorso",
			wearSlotId = "outertorso",
			wearableHitDurabilityLossMultiplier = 0f,
			wearableVisualOffset = 9
		}.AddSpawnComponent<CustomAutoPump>(), icon25);
		ItemRegistry.Register("diverope", new CustomItemInfo
		{
			fullName = "Dive Rope",
			description = "Reinforced dive rope. Longer and more durable than climbing rope. Small indicator lights at both sides make easier to locate in dark environments.",
			category = "custom",
			tags = "placeable,belttool",
			rec = new Recognition(7),
			weight = 0.8f,
			value = 14,
			destroyAtZeroCondition = true,
			combineable = true,
			usable = true,
			usableWithLMB = true,
			usableOnLimb = false,
			scaleWeightWithCondition = true,
			useAction = (Body body, Item item) =>
			{
				if (body.canPlaceBlock)
				{
					Vector2 vector = body.transform.position + (body.targetLookPos - body.transform.position).normalized * 5f;
					RaycastHit2D raycastHit2D = Physics2D.Linecast(body.transform.position, vector, LayerMask.GetMask("Ground"));
					if ((bool)raycastHit2D)
					{
						vector = raycastHit2D.point + raycastHit2D.normal * 0.2f;
					}
					RaycastHit2D raycastHit2D2 = Physics2D.Linecast(vector, vector + Vector2.down * 35f, LayerMask.GetMask("Ground"));
					Vector2 vector2 = (raycastHit2D2 ? raycastHit2D2.point : (vector + Vector2.down * 35f));
					GameObject gameObject = Utils.Create("climbingropeextended", vector, 0f);
					Climbable component = gameObject.GetComponent<Climbable>();
					component.points.Add(vector2);
					component.points.Add(vector);
					gameObject.transform.GetChild(0).localScale = new Vector2(1f, Vector2.Distance(vector, vector2) / 25f);
					CreateRopeLight(gameObject, vector, "RopeTopLight");
					CreateRopeLight(gameObject, vector2, "RopeBottomLight");
					item.condition -= 0.2f;
					if (item.condition <= 0f)
					{
						body.attackCooldown = 0.5f;
					}
					body.armsAnimator.Play("ArmsSwing", -1, 0f);
					Sound.Play("ropeplace", vector);
				}
			}
		}, icon23);
		ItemRegistry.Register("rapidchestdrain", new CustomItemInfo
		{
			fullName = "Rapid Chest Drain",
			description = "An optimized chest drain that sacrifices single‑use efficiency in favor of faster operation and longer‑lasting endurance. Capable of treating multiple instances of pleural effusion in succession.Only usable on the chest.",
			category = "custom",
			tags = "medicine",
			rec = new Recognition(13),
			weight = 0.35f,
			value = 15,
			rotSpeed = -0.2f,
			destroyAtZeroCondition = false,
			usableOnLimb = true,
			useLimbAction = (Limb limb, Item item) =>
			{
				if (item.condition >= 0.5f && limb == limb.body.limbs[1])
				{
					WoundView.view.AddImageToLimb(limb, Resources.Load<Sprite>("Special/injectionWound"), flip: false);
					item.condition -= 0.5f;
					limb.bleedAmount += 2f;
					limb.pain += 1f;
					limb.body.hemothorax -= 30f;
					Sound.Play("syringe", limb.body.transform.position);
				}
			},
			SpriteScale = 1f
		}, icon22);
		ItemRegistry.Register("rehabicepack", new CustomItemInfo
		{
			fullName = "Rehab Ice Pack",
			description = "This upgraded cold pack uses a titanium sheet shell with Turbulent crystal shard embedded inside. Its energy‑amplifying properties boost cooling efficiency and deliver longer‑lasting cold therapy.",
			category = "custom",
			tags = "medicine,belttool",
			rec = new Recognition(14),
			weight = 1.2f,
			value = 16,
			decayMinutes = 0f,
			rotSpeed = -0.25f,
			destroyAtZeroCondition = false,
			usable = false,
			usableOnLimb = true,
			useLimbAction = (Limb limb, Item item) =>
			{
				if (!(item.condition < 0.25f))
				{
					item.condition -= 0.25f;
					limb.body.temperature -= 1.25f;
					ChilledLimb chilledLimb = limb.gameObject.GetComponent<ChilledLimb>() ?? limb.gameObject.AddComponent<ChilledLimb>();
					chilledLimb.timeLeft = 240f;
					chilledLimb.maxTime = 240f;
				}
			},
			SpriteScale = 0.68f
		}, icon18);
		ItemRegistry.Register("improvedmaterialpouch", new CustomItemInfo
		{
			fullName = "Improved Material Pouch",
			description = "An improved version of the material pouch. Optimized internal compartments and expanded capacity.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(9),
			weight = 0.78f,
			value = 22,
			decayMinutes = 300f,
			decayInfo = 5,
			destroyAtZeroCondition = true,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 6.5f,
				MaxWeightPerItem = 2f,
				// 与游戏 1.1.0 原版 materialpouch 的 Container.tagRestriction 一致：material + bullet。
				// bullet 标签（弹壳、小电池等）仍可手动放入；自动拾取是否收纳由游戏自己的规则决定。
				TagRestriction = new string[] { "material", "bullet" },
				EncumbranceReduction = 0.175f
			},
			wearable = true,
			wearableHitDurabilityLossMultiplier = 0.2f,
			desiredWearLimb = "ThighB",
			wearSlotId = "thighback",
			wearableVisualOffset = -10,
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("rippable", 1f)
			},
			SpriteScale = 0.825f
		}, icon);
		ItemRegistry.Register("materialpouchadvanced", new CustomItemInfo
		{
			fullName = "Advanced Material Pouch",
			description = "An advanced variant of the improved material pouch. Designed for carrying high-grade materials and slightly providing leg protection.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(10),
			weight = 0.8f,
			value = 24,
			decayMinutes = 360f,
			decayInfo = 5,
			destroyAtZeroCondition = true,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 8f,
				MaxWeightPerItem = 2f,
				TagRestriction = new string[] { "material", "bullet" },
				EncumbranceReduction = 0.15f
			},
			wearable = true,
			desiredWearLimb = "ThighB",
			wearSlotId = "thighback",
			wearableArmor = 0.1f,
			wearableHitDurabilityLossMultiplier = 0.25f,
			wearableVisualOffset = -10,
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("rippable", 2f)
			},
			SpriteScale = 0.825f
		}, icon2);
		ItemRegistry.Register("militarymaterialpouch", new CustomItemInfo
		{
			fullName = "Military Supply Pouch",
			description = "A sturdy military‑grade canvas bag with a waterproof coating. Commonly used to carry ammunition, spare parts, medical supplies, or small tools.\nHolds a fair amount and offers extra protection as well — but don't expect it to stop a bullet.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(11),
			weight = 0.95f,
			value = 26,
			decayMinutes = 360f,
			decayInfo = 7,
			destroyAtZeroCondition = true,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 10f,
				MaxWeightPerItem = 2f,
				TagRestriction = new string[] { "material", "bullet" },
				EncumbranceReduction = 0.1f
			},
			wearable = true,
			desiredWearLimb = "ThighB",
			wearSlotId = "thighback",
			wearableArmor = 0.2f,
			wearableHitDurabilityLossMultiplier = 0.2f,
			wearableVisualOffset = -10,
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("rippable", 3f)
			},
			SpriteScale = 0.675f
		}, icon3);
		ItemRegistry.Register("labmaterialpouch", new CustomItemInfo
		{
			fullName = "Lab Material Pouch",
			description = "An experimentally modified military material pouch. Lined with insulation and fitted with a set of energy-shunt contacts, it converts battery power into an anti‑gravity field to significantly reduce carry weight.",
			category = "custom",
			tags = "battery",
			rec = new Recognition(12),
			weight = 1.2f,
			decayMinutes = 100f,
			decayInfo = 4,
			destroyAtZeroCondition = false,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 16f,
				MaxWeightPerItem = 1f,
				EncumbranceReduction = 1f
			},
			Battery = new BatteryProperties
			{
				Preset = BatteryItem.BatteryPreset.Large,
				SpawnWithBattery = false
			},
			CustomData = { ["batteryWeightMultiplier"] = 0f },
			wearable = true,
			desiredWearLimb = "ThighB",
			wearSlotId = "thighback",
			wearableHitDurabilityLossMultiplier = 0.15f,
			wearableVisualOffset = -10,
			SpriteScale = 0.625f,
			InventoryIconScale = 1.15f
		}.AddSpawnComponent<BatteryWeightReduction>(), icon4);
		ItemRegistry.Register("wovenpack", new CustomItemInfo
		{
			fullName = "Woven Backpack",
			description = "The outer layer is coated with waterproof resin and double-woven, slightly better than a duffle bag.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(10),
			weight = 0.95f,
			value = 30,
			decayMinutes = 130f,
			decayInfo = 7,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 6.5f,
				MaxWeightPerItem = 3f,
				EncumbranceReduction = 0.55f
			},
			wearable = true,
			desiredWearLimb = "UpTorso",
			wearSlotId = "back",
			wearableIsolation = 0.06f,
			wearableHitDurabilityLossMultiplier = 0.2f,
			WornSprite = sprite,
			WornSpriteOffset = new Vector2(-0.4f, -0.25f),
			wearableVisualOffset = 5,
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("rippable", 3f)
			},
			SpriteScale = 27f / 32f
		}, sprite);
		ItemRegistry.Register("explopack", new CustomItemInfo
		{
			fullName = "Explorer Backpack",
			description = "A premium civilian-grade outdoor backpack. Optimized load-bearing structure with expanded storage capacity.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(11),
			weight = 1.5f,
			value = 45,
			decayMinutes = 150f,
			decayInfo = 5,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 12.5f,
				MaxWeightPerItem = 5f,
				EncumbranceReduction = 0.5f
			},
			wearable = true,
			desiredWearLimb = "UpTorso",
			wearSlotId = "back",
			wearableIsolation = 0.05f,
			wearableArmor = 0.1f,
			wearableHitDurabilityLossMultiplier = 0.15f,
			WornSprite = sprite2,
			WornSpriteOffset = new Vector2(-1f, -0.5f),
			wearableVisualOffset = 5,
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("rippable", 4f)
			},
			SpriteScale = 1.03125f
		}, sprite2);
		ItemRegistry.Register("operpack", new CustomItemInfo
		{
			fullName = "Operation Backpack",
			description = "A heavily modified modular backpack. Not standard-issue military hardware. Can be fitted with a battery to further reduce carry weight. Rugged, durable, and built for extended exploration and combat use.",
			category = "custom",
			tags = "battery",
			rec = new Recognition(12),
			weight = 2f,
			decayMinutes = 135f,
			decayInfo = 4,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 25f,
				MaxWeightPerItem = 5f,
				EncumbranceReduction = 0.4f
			},
			Battery = new BatteryProperties
			{
				Preset = BatteryItem.BatteryPreset.Large,
				SpawnWithBattery = false
			},
			CustomData = { ["batteryWeightMultiplier"] = 0.015f },
			wearable = true,
			desiredWearLimb = "UpTorso",
			wearSlotId = "back",
			wearableIsolation = 0.1f,
			wearableHitDurabilityLossMultiplier = 0.1f,
			WornSprite = sprite3,
			WornSpriteOffset = new Vector2(-1.25f, -0.5f),
			wearableVisualOffset = 5,
			SpriteScale = 0.75f,
			InventoryIconScale = 1.2f
		}.AddSpawnComponent<BatteryWeightReduction>(), sprite3);
		ItemRegistry.Register("expandedbelt", new CustomItemInfo
		{
			fullName = "Expanded Belt",
			description = "Retains the original leather belt structure, with increased carrying capacity through additional side attachment points though slightly heavier as a result.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(10),
			weight = 0.4f,
			value = 16,
			decayMinutes = 1440f,
			decayInfo = 5,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 6f,
				MaxWeightPerItem = 4f,
				EncumbranceReduction = 0.35f,
				ItemsVisible = true,
				TagRestriction = new string[3] { "tool", "belttool", "gun" }
			},
			wearable = true,
			desiredWearLimb = "DownTorso",
			wearSlotId = "belt",
			wearableArmor = 0.05f,
			wearableHitDurabilityLossMultiplier = 0.2f,
			wearableVisualOffset = 2,
			SpriteScale = 0.9375f
		}, icon5);
		ItemRegistry.Register("lightarmordbelt", new CustomItemInfo
		{
			fullName = "Light Belt",
			description = "A thicker, reinforced belt design with layered panels and a central buckle. Lose a bit of storage space but gain more protection.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(11),
			weight = 0.6f,
			value = 18,
			decayMinutes = 1440f,
			decayInfo = 5,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 5f,
				MaxWeightPerItem = 4f,
				EncumbranceReduction = 0.4f,
				TagRestriction = new string[3] { "tool", "belttool", "gun" },
				ItemsVisible = true
			},
			wearable = true,
			desiredWearLimb = "DownTorso",
			wearSlotId = "belt",
			wearableArmor = 0.2f,
			wearableHitDurabilityLossMultiplier = 0.25f,
			wearableVisualOffset = 2,
			SpriteScale = 0.9375f
		}, icon6);
		ItemRegistry.Register("labbelt", new CustomItemInfo
		{
			fullName = "Lab Belt",
			description = "A prototype combat belt that hasn't reached mass production yet. Uses lightweight composite armor and a tiny power pack to help support your load.\nImpressive performance, but power consumption and stability issues persist.As a safety measure, the belt reduces the weight of individual items.",
			category = "custom",
			tags = "battery",
			rec = new Recognition(12),
			weight = 0.8f,
			decayMinutes = 160f,
			decayInfo = 5,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 8f,
				MaxWeightPerItem = 2.5f,
				EncumbranceReduction = 1f,
				TagRestriction = new string[3] { "tool", "belttool", "gun" },
				ItemsVisible = true
			},
			Battery = new BatteryProperties
			{
				Preset = BatteryItem.BatteryPreset.Large,
				SpawnWithBattery = false
			},
			CustomData = { ["batteryWeightMultiplier"] = 0.2f },
			wearable = true,
			wearableArmor = 0.2f,
			desiredWearLimb = "DownTorso",
			wearSlotId = "belt",
			wearableHitDurabilityLossMultiplier = 0.15f,
			wearableVisualOffset = 2,
			SpriteScale = 0.9f
		}.AddSpawnComponent<BatteryWeightReduction>(), icon7);
		ItemRegistry.Register("ivlegpouch", new CustomItemInfo
		{
			fullName = "IV Leg Pouch",
			description = "A simple setup made by strapping an IV bag to the leg with a few pieces of rope. Holds 0.5L. The needle has been removed to prevent accidental injury.",
			category = "custom",
			tags = "container",
			rec = new Recognition(10),
			weight = 0.8f,
			value = 8,
			rotSpeed = 0f,
			usable = false,
			capacity = 500f,
			autoFill = false,
			destroyAtZeroCondition = false,
			scaleWeightWithCondition = true,
			scaleConditionToward = 0.1f,
			wearableHitDurabilityLossMultiplier = 0.1f,
			wearable = true,
			desiredWearLimb = "ThighF",
			wearSlotId = "thigh",
			wearableVisualOffset = 5,
			LiquidMask = liquidMask,
			SpriteScale = 0.75f
		}, icon8);
		ItemRegistry.Register("camolegpouch", new CustomItemInfo
		{
			fullName = "Camo Leg Pouch",
			description = "A leg pouch in a familiar camouflage pattern. Offers increased carrying capacity and provides decent protection against minor impacts.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(11),
			weight = 0.65f,
			value = 27,
			decayMinutes = 180f,
			decayInfo = 5,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 5.5f,
				MaxWeightPerItem = 3.5f,
				EncumbranceReduction = 0.2f
			},
			wearable = true,
			desiredWearLimb = "ThighF",
			wearSlotId = "thigh",
			wearableArmor = 0.15f,
			wearableHitDurabilityLossMultiplier = 0.2f,
			wearableVisualOffset = 5,
			WornSprite = sprite4,
			WornSpriteOffset = new Vector2(0f, -0.02f),
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("rippable", 2f)
			},
			SpriteScale = 0.85f
		}, sprite4);
		ItemRegistry.Register("opslegpouch", new CustomItemInfo
		{
			fullName = "Spec Ops Leg Pouch",
			description = "A lightweight tactical leg pouch made from tear‑resistant fabric. Designed for rapid deployment and offers some of protection when it counts.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(13),
			weight = 0.6f,
			value = 30,
			decayMinutes = 240f,
			decayInfo = 5,
			destroyAtZeroCondition = true,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 7.6f,
				MaxWeightPerItem = 4f,
				EncumbranceReduction = 0.15f
			},
			wearable = true,
			desiredWearLimb = "ThighF",
			wearSlotId = "thigh",
			wearableArmor = 0.3f,
			wearableHitDurabilityLossMultiplier = 0.15f,
			wearableVisualOffset = 5,
			WornSprite = sprite5,
			WornSpriteOffset = new Vector2(0f, -0.3f),
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("rippable", 3f)
			},
			SpriteScale = 0.45f,
			InventoryIconScale = 1.5f
		}, sprite5);
		ItemRegistry.Register("opshydrationlegpouch", new CustomItemInfo
		{
			fullName = "Ops Hydration Leg Pouch",
			description = "A variant of Spec Ops leg pouch with its storage compartment replaced by a 1.8L food‑grade water bladder.\nStill provides decent protection.",
			category = "custom",
			tags = "container",
			rec = new Recognition(12),
			weight = 2.4f,
			value = 20,
			rotSpeed = 0f,
			usable = false,
			capacity = 1800f,
			autoFill = false,
			destroyAtZeroCondition = false,
			scaleWeightWithCondition = true,
			scaleConditionToward = 0.1f,
			wearable = true,
			wearableArmor = 0.3f,
			desiredWearLimb = "ThighF",
			wearSlotId = "thigh",
			wearableHitDurabilityLossMultiplier = 0.05f,
			wearableVisualOffset = 5,
			SpriteScale = 0.55f,
			InventoryIconScale = 1.3f
		}, icon9);
		ItemRegistry.Register("medfanny", new CustomItemInfo
		{
			fullName = "Medical Fanny Pack",
			description = "A repurposed waist pack built from a fanny pack and a medkit. The internal dividers have been stripped from the medkit and fitted into the pack, adding dedicated slots for syringes and various medications.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(8),
			weight = 0.2f,
			value = 20,
			decayMinutes = 180f,
			decayInfo = 5,
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("rippable", 1f)
			},
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 3.5f,
				MaxWeightPerItem = 0.6f,
				EncumbranceReduction = 0.35f,
				TagRestriction = new string[1] { "medicine" }
			},
			wearable = true,
			wearableHitDurabilityLossMultiplier = 0.3f,
			desiredWearLimb = "DownTorso",
			wearSlotId = "torsofront",
			WornSprite = sprite6,
			WornSpriteOffset = new Vector2(0.05f, 0.1f),
			wearableVisualOffset = 5,
			SpriteScale = 0.975f
		}, sprite6);
		ItemRegistry.Register("reinforcedmedpack", new CustomItemInfo
		{
			fullName = "Reinforced Medical Pack",
			description = "Built with elements from belly armor, featuring a reinforced abrasion‑resistant base. Offers slightly less protection but provides larger storage capacity to store medical supplies like bandages and dressings.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(10),
			weight = 1f,
			value = 22,
			decayMinutes = 300f,
			decayInfo = 5,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 7f,
				MaxWeightPerItem = 0.9f,
				EncumbranceReduction = 0.3f,
				TagRestriction = new string[1] { "medicine" }
			},
			wearable = true,
			desiredWearLimb = "DownTorso",
			wearSlotId = "torsofront",
			wearableArmor = 0.5f,
			wearableIsolation = 0.1f,
			wearableHitDurabilityLossMultiplier = 0.35f,
			wearableVisualOffset = 5,
			SpriteScale = 1.1f
		}, icon10);
		ItemRegistry.Register("surgicalrig", new CustomItemInfo
		{
			fullName = "Surgical Rig",
			description = "A specialized medical rig variant of the trauma rig. Sacrifices per-item weight for more total capacity. Designed to hold various medical supplies.\n\n<color=#CBCBCBFF>Providing protection for the torso and chest</color>",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(12),
			weight = 0.4f,
			value = 50,
			decayMinutes = 1440f,
			decayInfo = 5,
			usable = false,
			Container = new ContainerProperties
			{
				Capacity = 10f,
				MaxWeightPerItem = 1.25f,
				EncumbranceReduction = 0.2f,
				TagRestriction = new string[1] { "medicine" },
				ItemsVisible = true
			},
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("rippable", 1f)
			},
			wearable = true,
			desiredWearLimb = "DownTorso",
			wearSlotId = "torsofront",
			wearableArmor = 0.4f,
			wearableIsolation = 0.2f,
			wearableHitDurabilityLossMultiplier = 0.1f,
			WornSprite = sprite7,
			MultiWornSprites = new Dictionary<string, Sprite> { ["UpTorso"] = value },
			WornSpriteOffset = new Vector2(0f, 0f),
			WearableSortingOrder = 20,
			SpriteScale = 1.025f
		}, sprite7);
		ItemRegistry.Register("clothslipones", new CustomItemInfo
		{
			fullName = "Cloth Slip-ones",
			description = "Rough‑woven straw sandals. Lightweight and cheap but far from comfortable. Minimal protection for your feet, better than wood sandals or going barefoot, but that's about it.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(9),
			weight = 0.55f,
			value = 6,
			decayMinutes = 120f,
			decayInfo = 6,
			usable = false,
			wearable = true,
			desiredWearLimb = "FootF",
			wearSlotId = "feet",
			wearableIsolation = 0.03f,
			wearableArmor = 0.25f,
			wearableVisualOffset = 5,
			wearableHitDurabilityLossMultiplier = 1.75f,
			WornSprite = sprite8,
			MultiWornSprites = new Dictionary<string, Sprite> { ["FootB"] = sprite8 },
			MultiWornSpriteOffsets = new Dictionary<string, Vector2> { ["FootB"] = new Vector2(0f, -0.2f) },
			WornSpriteOffset = new Vector2(0f, -0.2f),
			SpriteScale = 1.05f
		}, sprite8);
		ItemRegistry.Register("trailrunners", new CustomItemInfo
		{
			fullName = "Trail Runners",
			description = "A pair of shoes designed for long‑distance trekking, striking a balance between durability and protection. Suitable for light outdoor activities. Not as comfortable as sneakers, but capable of handling most terrain.",
			category = "custom",
			tags = "repairable",
			rec = new Recognition(0),
			weight = 0.7f,
			value = 20,
			decayMinutes = 350f,
			decayInfo = 6,
			usable = true,
			wearable = true,
			desiredWearLimb = "FootF",
			wearSlotId = "feet",
			wearableIsolation = 0.15f,
			wearableArmor = 1.5f,
			wearableVisualOffset = 5,
			wearableHitDurabilityLossMultiplier = 0.35f,
			WornSprite = sprite9,
			MultiWornSprites = new Dictionary<string, Sprite> { ["FootB"] = sprite9 },
			MultiWornSpriteOffsets = new Dictionary<string, Vector2> { ["FootB"] = new Vector2(-0.1f, -0.2f) },
			WornSpriteOffset = new Vector2(-0.1f, -0.2f),
			SpriteScale = 0.95f
		}, sprite9);
		ItemRegistry.Register("schematic", new CustomItemInfo
		{
			fullName = "Schematic",
			description = "A military-grade engineering schematic. The blueprint slowly unfolds and folds itself through its internal mechanical structure — it seems far more than just a paper document. Precise assembly steps, material specifications, and circuit pathways are clearly marked, with small yet legible handwriting. But what truly stands out are the multiple handwritten notes crammed into the corners of the diagram:\n\n<i>\"Energy loop optimized.\"\n\"Overload threshold raised to 210%.\"\n\"Revision 4 — previous three failures archived. No further review required.\"\n\"Weld reinforcement standard upgraded. Double-layer structure is a design requirement, not redundancy.\"\n\"Quartermaster says this doesn't count as a weapon — they don't get to decide that.\"\n\"If you're reading this, you've passed clearance. Or you found something you weren't supposed to.\"\n\"...\"\n</i>\nIn the lab, a drained battery usually means rolling the dice — but military-grade standards are a different story.\n\n<color=yellow>Used as a crafting material for advanced equipment</color>",
			category = "custom",
			tags = "cangetwet,material",
			rec = new Recognition(11),
			weight = 0.4f,
			value = 60,
			DropPool = (DropPool.Trader1 | DropPool.Trader2),
			SpawnFrequency = 1,
			rotSpeed = 0f,
			destroyAtZeroCondition = true,
			usable = false,
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("engineering", 2f)
			},
			SpriteScale = 0.9f
		}, icon11);
		ItemRegistry.Register("refittedwrench1", new CustomItemInfo
		{
			fullName = "Refitted Wrench",
			description = "A modified multi-purpose wrench has been reinforced for greater durability with a re-gripped handle and a reworked head.\n<color=#CBCBCBFF>Drag advanced equipment onto the wrench to repair</color> \n\n<color=#CBCBCBFF>Can be used to remove shrapnel and correct joint dislocations</color> \n\n<color=yellow>Used for modifying and crafting advanced equipment</color>",
			category = "custom",
			tags = "tool,belttool,backflip",
			slotRotation = -90f,
			rec = new Recognition(12),
			weight = 0.8f,
			rotSpeed = 0f,
			destroyAtZeroCondition = true,
			usable = true,
			usableWithLMB = true,
			autoAttack = true,
			Tool = new ToolProperties
			{
				Damage = 20f,
				StructuralDamage = 30f,
				StaminaUse = 1.2f,
				Distance = 4.75f,
				Cooldown = 0.2f,
				KnockBack = 100f,
				AttackCooldownMultiplier = 0.65f,
				ConditionLossOnHit = 0.001f,
				Piercing = false,
				Volume = 0.65f,
				RotateAmount = 15f
			},
			usableOnLimb = true,
			useLimbAction = (Limb limb, Item item) =>
			{
				if (limb.hasShrapnel)
				{
					MinigameBase.main.StartMinigame(new ShrapnelMinigame(limb, tweezers: true), item);
					item.condition -= 0.005f;
					Sound.Play("tweezeruse", limb.body.transform.position);
				}
				if (limb.dislocated)
				{
					MinigameBase.main.StartMinigame(new DislocationMinigame(limb, wrench: true), item);
					Sound.Play("wrenchhit", item.transform.position);
				}
			},
			qualities = new List<CraftingQuality>(2)
			{
				new CraftingQuality("modification", 160f),
				new CraftingQuality("hammering", 200f)
			},
			SpriteScale = 0.6f,
			InventoryIconScale = 1.5f
		}.AddSpawnComponent<RefittedWrenchRepairScript>(), icon12);
		ItemRegistry.Register("standardcanteen", new CustomItemInfo
		{
			fullName = "Standard Canteen",
			description = "A classic olive‑green canteen with a leak‑proof screw cap. Seals tight and holds up to the trail — the bare minimum you need to stay alive out there.1.2L capacity.",
			category = "custom",
			tags = "belttool",
			rec = new Recognition(7),
			weight = 1.35f,
			usable = true,
			useAction = (Body body, Item item) =>
			{
				item.GetComponent<WaterContainerItem>().Drink(body);
			},
			slotRotation = -40f,
			rotSpeed = 0f,
			capacity = 1200f,
			autoFill = false,
			destroyAtZeroCondition = false,
			scaleWeightWithCondition = true,
			scaleConditionToward = 0.1f,
			SpriteScale = 0.6f,
			InventoryIconScale = 1.1f
		}, icon13);
		ItemRegistry.Register("bushwhacker", new CustomItemInfo
		{
			fullName = "Bush Whacker",
			description = "A row of sawback has been hammered into the spine of the blade for extreme environments like the broken teeth of a beast. The sole purpose of this knife is to cut down anything that stands in your way, before the trees even fall.\nBetter than a Machete in every way.</color>\n\n<color=\"red\">Can amputate severely infected limbs in the medical panel.",
			category = "custom",
			tags = "tool,belttool,backflip,repairable",
			rec = new Recognition(11),
			weight = 1.55f,
			value = 28,
			usable = true,
			usableWithLMB = true,
			autoAttack = true,
			slotRotation = -90f,
			rotSpeed = 0f,
			destroyAtZeroCondition = true,
			Tool = new ToolProperties
			{
				Damage = 65f,
				StructuralDamage = 45f,
				StaminaUse = 0.7f,
				Distance = 5.85f,
				Cooldown = 0.335f,
				KnockBack = 270f,
				AttackCooldownMultiplier = 0.6f,
				ConditionLossOnHit = 0.0014824f,
				Piercing = false,
				Volume = 0.65f,
				RotateAmount = 16f
			},
			usableOnLimb = true,
			useLimbAction = (Limb limb, Item item) =>
			{
				CUCoreUtils.DoAmputate(item, limb);
			},
			qualities = new List<CraftingQuality>(2)
			{
				new CraftingQuality("cutting", 350f),
				new CraftingQuality("hammering", 30f)
			},
			SpriteScale = 0.85f,
			InventoryIconScale = 1.2f
		}, icon14);
		ItemRegistry.Register("mattock", new CustomItemInfo
		{
			fullName = "Mattock",
			description = "This heavy pickaxe has been ground into a flat-edged blade. The wide face is made for turning earth and severing roots — while the horizontal point splits frozen ground and crushes stone with ease.\nBetter than a Pickaxe in every way.</color>",
			category = "custom",
			tags = "tool,belttool,backflip,repairable",
			rec = new Recognition(11),
			weight = 2.05f,
			value = 45,
			usable = true,
			usableWithLMB = true,
			autoAttack = true,
			slotRotation = -90f,
			rotSpeed = 0f,
			destroyAtZeroCondition = true,
			Tool = new ToolProperties
			{
				Damage = 65f,
				StructuralDamage = 125f,
				StaminaUse = 1.7f,
				Distance = 5.2f,
				Cooldown = 0.51f,
				KnockBack = 300f,
				AttackCooldownMultiplier = 0.65f,
				ConditionLossOnHit = 0.0010757f,
				Piercing = false,
				Volume = 0.65f,
				RotateAmount = 19f
			},
			qualities = new List<CraftingQuality>(2)
			{
				new CraftingQuality("cutting", 40f),
				new CraftingQuality("hammering", 60f)
			},
			SpriteScale = 0.95f
		}, icon15);
		ItemRegistry.Register("enhancedmachete", new CustomItemInfo
		{
			fullName = "Enhanced Machete",
			description = "The blade tip has been aggressively reground with a steeper piercing profile, reducing lateral wrist strain — cost of its 'Cutting' quality traded for better penetration. A noticeable upgrade over standard tools. \nIncludes a small battery‑powered light.\n\n<color=yellow>Without power becomes less effective.</color>\n\n<color=\"red\">Can amputate severely infected limbs in the medical panel.</color>",
			category = "custom",
			tags = "tool,belttool,backflip,battery",
			rec = new Recognition(15),
			weight = 1.6f,
			usable = true,
			usableWithLMB = true,
			autoAttack = true,
			slotRotation = -90f,
			rotSpeed = 0f,
			destroyAtZeroCondition = false,
			useAction = (Body body, Item item) =>
			{
				float num = 1f;
				float num2 = 1f;
				if (item.condition <= 0f)
				{
					num = 0.334f;
					num2 = 1.5f;
				}
				float damage = 120f * num;
				float structuralDamage = 60f * num;
				float staminaUse = 0.6f * num2;
				float cooldown = 0.28f * num2;
				float knockBack = item.condition > 0f ? 250f : 150f;
				float attackCooldownMult = 0.4f * num2;
				if (body.Attack(new AttackInfo
				{
					damage = damage,
					structuralDamage = structuralDamage,
					staminaUse = staminaUse,
					distance = 6.25f,
					cooldown = cooldown,
					knockBack = knockBack,
					attackCooldownMult = attackCooldownMult,
					piercing = true,
					volume = 0.8f,
					rotateAmount = 20f,
					swingSounds = new string[4] { "BSSwing1", "BSSwing2", "BSSwing3", "BSSwing4" },
					attackAnim = Resources.Load<GameObject>("SwingAnim")
				}, 0))
				{
					item.condition -= 0.001f;
					if (item.condition <= 0f)
					{
						CustomLightControl component = item.GetComponent<CustomLightControl>();
						if (component != null)
						{
							component.DisableLight();
						}
					}
				}
			},
			Battery = new BatteryProperties
			{
				Preset = BatteryItem.BatteryPreset.Large,
				SpawnWithBattery = false
			},
			Light = new LightProperties
			{
				Intensity = 0.5f,
				Color = new Color(0.1608f, 0.9412f, 0.7451f, 0.8f),
				FalloffIntensity = 0.5f,
				LightType = CustomLightType.Point,
				PointLightInnerRadius = 1f,
				PointLightOuterRadius = 6f,
				Offset = new Vector2(0f, -0.5f)
			},
			usableOnLimb = true,
			useLimbAction = (Limb limb, Item item) =>
			{
				CUCoreUtils.DoAmputate(item, limb);
			},
			SpriteScale = 0.85f,
			InventoryIconScale = 1.4f
		}.AddSpawnComponent<CustomLightControl>(), icon16);
		ItemRegistry.Register("enhancedpickaxe", new CustomItemInfo
		{
			fullName = "Enhanced Pickaxe",
			description = "Due to the pickaxe tip has been reground for significantly improved penetration, new blade geometry no longer aligns with standard processing specifications — the 'Hammering' quality have been lost in exchange for enhanced durability and efficiency. \nWith a small battery‑powered light.\n\n<color=yellow>Without power becomes less effective.</color>",
			category = "custom",
			tags = "tool,belttool,backflip,battery",
			rec = new Recognition(15),
			weight = 2.15f,
			usable = true,
			usableWithLMB = true,
			autoAttack = true,
			slotRotation = -90f,
			rotSpeed = 0f,
			destroyAtZeroCondition = false,
			useAction = (Body body, Item item) =>
			{
				float num = 1f;
				float num2 = 1f;
				if (item.condition <= 0f)
				{
					num = 0.334f;
					num2 = 1.5f;
				}
				float damage = 80f * num;
				float structuralDamage = 200f * num;
				float staminaUse = 1.1f * num2;
				float cooldown = 0.4f * num2;
				float knockBack = item.condition > 0f ? 250f : 150f;
				float attackCooldownMult = 0.55f * num2;
				if (body.Attack(new AttackInfo
				{
					damage = damage,
					structuralDamage = structuralDamage,
					staminaUse = staminaUse,
					distance = 6f,
					cooldown = cooldown,
					knockBack = knockBack,
					attackCooldownMult = attackCooldownMult,
					piercing = false,
					volume = 0.8f,
					rotateAmount = 22.5f,
					swingSounds = new string[4] { "BSSwing1", "BSSwing2", "BSSwing3", "BSSwing4" },
					attackAnim = Resources.Load<GameObject>("SwingAnim")
				}, 0))
				{
					item.condition -= 0.001f;
					if (item.condition <= 0f)
					{
						CustomLightControl component = item.GetComponent<CustomLightControl>();
						if (component != null)
						{
							component.DisableLight();
						}
					}
				}
			},
			Battery = new BatteryProperties
			{
				Preset = BatteryItem.BatteryPreset.Large,
				SpawnWithBattery = false
			},
			Light = new LightProperties
			{
				Intensity = 0.5f,
				Color = new Color(0.1608f, 0.9412f, 0.7451f, 0.8f),
				FalloffIntensity = 0.5f,
				LightType = CustomLightType.Point,
				PointLightInnerRadius = 1f,
				PointLightOuterRadius = 6f,
				Offset = new Vector2(0f, 0.8f)
			},
			SpriteScale = 0.95f,
			InventoryIconScale = 1.1f
		}.AddSpawnComponent<CustomLightControl>(), icon17);
		ItemRegistry.Register("autocharger", new CustomItemInfo
		{
			fullName = "Auto Charger",
			description = "Upgraded charging unit that replaces the hand crank with an internal motor. Just pop in your battery and let the machine do the rest — easier, quieter and faster.",
			category = "custom",
			tags = "belttool,battery",
			rec = new Recognition(10),
			weight = 0.5f,
			value = 10,
			usable = false,
			rotSpeed = -0.16f,
			destroyAtZeroCondition = false,
			Battery = new BatteryProperties
			{
				Preset = BatteryItem.BatteryPreset.Large,
				SpawnWithBattery = false
			},
			SpriteScale = 1f
		}.AddSpawnComponent<AutoChargerStatus>(), icon19);
		ItemRegistry.Register("gravbagv2", new CustomItemInfo
		{
			fullName = "GravBag V2",
			description = "The personal improved version of the GravBag, optimizing the power storage method and expanding its capacity. It can reduce the weight of items inside the container by generating negative gravity, and when the battery power is about to be depleted, it still has a tendency to explode.",
			category = "custom",
			tags = "battery",
			rec = new Recognition(10),
			weight = 1.2f,
			value = 30,
			decayMinutes = 80f,
			decayInfo = 21,
			usable = false,
			slotRotation = -40f,
			destroyAtZeroCondition = false,
			Container = new ContainerProperties
			{
				Capacity = 12f,
				MaxWeightPerItem = 4f,
				EncumbranceReduction = 1f
			},
			Battery = new BatteryProperties
			{
				Preset = BatteryItem.BatteryPreset.Large,
				MaxCharge = 300f,
				SpawnWithBattery = true
			},
			CustomData = { ["batteryWeightMultiplier"] = 0.005f },
			SpriteScale = 1.15f,
			InventoryIconScale = 1.1f
		}.AddSpawnComponent<BatteryWeightReduction>().AddSpawnComponent<ExplodeAtZero>(), icon21);
		ItemRegistry.Register("heatingcage", new CustomItemInfo
		{
			fullName = "Heating Cage",
			description = "A processed fragment is mounted inside the titanium cage, radiating a comforting warmth like a small furnace.\n<color=#CBCBCBFF>Drag to use in the inventory to toggle the light on and off</color>\n<color=#CBCBCBFF>Repairable</color>",
			category = "custom",
			tags = "belttool,cangetwet",
			rec = new Recognition(10),
			weight = 1.15f,
			value = 25,
			decayMinutes = 180f,
			usable = true,
			useAction = (Body body, Item item) =>
			{
				HeatingCageFire component = item.GetComponent<HeatingCageFire>();
				if (component != null)
				{
					component.Toggle();
				}
				Sound.Play("flashlighttoggle", item.transform.position);
			},
			slotRotation = -35f,
			destroyAtZeroCondition = true,
			qualities = new List<CraftingQuality>(1)
			{
				new CraftingQuality("heatsource", 100f)
			},
			Light = new LightProperties
			{
				Color = new Color(0.9098f, 0.4398f, 0.149f, 1f),
				Intensity = 1f,
				PointLightInnerRadius = 5f,
				PointLightOuterRadius = 35f
			},
			SpriteScale = 1f
		}.AddSpawnComponent<FireLightFlicker>().AddSpawnComponent<HeatingCageFire>(), icon20);
	}
}
