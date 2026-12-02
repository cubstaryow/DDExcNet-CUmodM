using System;
using System.Collections.Generic;
using System.Reflection;
using CUCoreLib.Saving;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace EnhancedTools.Fixes;

/// <summary>加热笼规则：热源判定与 cagefix 存档字段（与原 ET-Fix 格式一致，旧存档可直接读取）。</summary>
internal static class HeatingCageRules
{
	private const string SaveKey = "cagefix";

	internal static bool IsHeatRequest(RecipeItem recipe) => recipe != null && !recipe.specific && !recipe.isLiquid && recipe.quality?.id == "heatsource";

	internal static JToken Save(JToken original, bool on)
	{
		if (original != null && !(original is JObject))
		{
			return original;
		}
		JObject result = original as JObject ?? new JObject();
		result[SaveKey] = new JObject
		{
			["version"] = 1,
			["on"] = on
		};
		return result;
	}

	internal static bool? Load(JToken payload)
	{
		if (!(payload is JObject root) || !(root[SaveKey] is JObject data) || data["version"]?.Type != JTokenType.Integer || data["version"].ToString() != "1" || data["on"]?.Type != JTokenType.Boolean)
		{
			return null;
		}
		return data.Value<bool>("on");
	}
}

/// <summary>CCL 在 Item.Start 中可能重置倍率：初始化最后再按开关写一次。</summary>
[HarmonyPatch(typeof(Item), "Start")]
internal static class HeatingCageItemStartPatch
{
	[HarmonyPostfix]
	[HarmonyAfter("net.cucorelib")]
	[HarmonyPriority(Priority.Last)]
	private static void Postfix(Item __instance)
	{
		try
		{
			HeatingCageFire.Find(__instance)?.ApplyDecay();
		}
		catch (Exception ex)
		{
			FixSettings.Warn(ex, "完成加热笼初始化");
		}
	}
}

/// <summary>通用非液体热源匹配时排除关闭的加热笼；不改共享候选池和调用方的排除表。</summary>
[HarmonyPatch(typeof(RecipeItem), "GetMatchingItem")]
internal static class HeatingCageMatchPatch
{
	[HarmonyPrefix]
	private static void Prefix(RecipeItem __instance, List<Item> items, ref List<Item> exclusions)
	{
		try
		{
			if (!FixSettings.Enabled || items == null || !HeatingCageRules.IsHeatRequest(__instance))
			{
				return;
			}
			List<Item> filtered = null;
			foreach (Item item in items)
			{
				if (item == null || item.id != HeatingCageFire.ItemId || HeatingCageFire.IsOn(item) || (exclusions != null && exclusions.Contains(item)))
				{
					continue;
				}
				if (filtered == null)
				{
					filtered = exclusions == null ? new List<Item>() : new List<Item>(exclusions);
				}
				if (!filtered.Contains(item))
				{
					filtered.Add(item);
				}
			}
			if (filtered != null)
			{
				exclusions = filtered;
			}
		}
		catch (Exception ex)
		{
			FixSettings.Warn(ex, "筛选关闭的热源");
		}
	}
}

[HarmonyPatch(typeof(RecipeItem), "DoesUseItemType")]
internal static class HeatingCageUseTypePatch
{
	[HarmonyPostfix]
	private static void Postfix(RecipeItem __instance, Item item, ref bool __result)
	{
		try
		{
			if (__result && FixSettings.Enabled && item != null && item.id == HeatingCageFire.ItemId && HeatingCageRules.IsHeatRequest(__instance) && !HeatingCageFire.IsOn(item))
			{
				__result = false;
			}
		}
		catch (Exception ex)
		{
			FixSettings.Warn(ex, "核对热源用途");
		}
	}
}

/// <summary>在 CCL 内置物品存档结果中附加 cagefix 字段，保留未知字段，不直接写存档。</summary>
[HarmonyPatch]
internal static class HeatingCageSaveCapturePatch
{
	private const string Target = "CUCoreLib.Saving.BuiltInItemRuntimeSaveProvider:Capture";

	private static MethodBase TargetMethod() => AccessTools.Method(Target) ?? throw new MissingMethodException("CUCoreLib 物品存档接口 Capture");

	[HarmonyPostfix]
	private static void Postfix(Item item, ref JToken __result)
	{
		try
		{
			if (FixSettings.Enabled && item != null && item.id == HeatingCageFire.ItemId)
			{
				__result = HeatingCageRules.Save(__result, HeatingCageFire.IsOn(item));
			}
		}
		catch (Exception ex)
		{
			FixSettings.Warn(ex, "记录加热笼开关");
		}
	}
}

[HarmonyPatch]
internal static class HeatingCageSaveRestorePatch
{
	private const string Target = "CUCoreLib.Saving.BuiltInItemRuntimeSaveProvider:Restore";

	private static MethodBase TargetMethod() => AccessTools.Method(Target) ?? throw new MissingMethodException("CUCoreLib 物品存档接口 Restore");

	[HarmonyPostfix]
	private static void Postfix(Item item, JToken payload, SaveRestoreContext context)
	{
		try
		{
			if (!FixSettings.Enabled)
			{
				return;
			}
			HeatingCageFire fire = HeatingCageFire.Find(item);
			bool? on = HeatingCageRules.Load(payload);
			if (fire == null || !on.HasValue)
			{
				return;
			}
			bool desired = on.Value;
			fire.SetFromAuthority(desired);
			// 物品后续初始化可能覆盖状态：延迟再应用一次，但期间玩家若已切换（修订号变化）则放弃。
			fire.DeferredRestore = desired;
			int revision = fire.DeferredRevision = fire.Revision;
			context?.Defer(() =>
			{
				try
				{
					if (fire != null && FixSettings.Enabled && fire.Revision == revision)
					{
						fire.DeferredRestore = null;
						fire.SetFromAuthority(desired);
					}
				}
				catch (Exception ex)
				{
					FixSettings.Warn(ex, "完成加热笼状态恢复");
				}
			});
		}
		catch (Exception ex)
		{
			FixSettings.Warn(ex, "恢复加热笼开关");
		}
	}
}
