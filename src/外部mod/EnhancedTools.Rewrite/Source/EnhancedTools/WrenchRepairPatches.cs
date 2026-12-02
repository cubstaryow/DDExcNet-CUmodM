using System;
using System.Reflection;
using EnhancedTools.Rewrite;
using HarmonyLib;

namespace EnhancedTools;

/// <summary>
/// 扳手 + 可维修物品的合并。
/// 单机：Body.CombineItems 前缀直接维修。
/// 联机：Together 接管 Body.CombineItems，并在客机预测与主机执行时调用 Together.Body_CombineItems_MultiplayerPatch.Body_CombineItems；
/// 我们在那里拦截：客机只做检查并让 Together 把请求发给主机（沿用其距离/意识/可合并校验），主机执行维修并回传结果。
/// 这样既不会触发原版“耐久转移”，也不会在客机与主机各修一次。
/// </summary>
[HarmonyPatch(typeof(Body))]
internal static class WrenchRepairPatches
{
	internal static bool TryGetRepairPair(Item a, Item b, out Item wrench, out Item target)
	{
		wrench = null;
		target = null;
		if (a == null || b == null || a == b)
		{
			return false;
		}
		if (a.GetComponent<RefittedWrenchRepairScript>() != null && b.Stats != null && b.Stats.HasTag("repairable"))
		{
			wrench = a;
			target = b;
			return true;
		}
		if (b.GetComponent<RefittedWrenchRepairScript>() != null && a.Stats != null && a.Stats.HasTag("repairable"))
		{
			wrench = b;
			target = a;
			return true;
		}
		return false;
	}

	[HarmonyPatch("CanCombine")]
	[HarmonyPostfix]
	private static void CanCombine_Postfix(Item it1, Item it2, ref bool __result)
	{
		if (!__result && TryGetRepairPair(it1, it2, out _, out _))
		{
			__result = true;
		}
	}

	/// <summary>
	/// HarmonyX 2.9 会执行所有前缀；放在最后并读取 __runOriginal：Together 已接管（返回 false）时不再重复处理。
	/// 只有原方法确实要运行（单机，或 Together 判定为无需联网的物品）时才在本地维修。
	/// </summary>
	[HarmonyPatch("CombineItems")]
	[HarmonyPrefix]
	[HarmonyPriority(Priority.Last)]
	private static bool CombineItems_Prefix(Item it1, Item it2, bool __runOriginal)
	{
		if (!__runOriginal || !TryGetRepairPair(it1, it2, out Item wrench, out Item target))
		{
			return __runOriginal;
		}
		RefittedWrenchRepairScript script = wrench.GetComponent<RefittedWrenchRepairScript>();
		if (script == null)
		{
			return true;
		}
		script.TryRepair(target);
		return false;
	}
}

[HarmonyPatch]
internal static class WrenchRepairTogetherPatch
{
	private const string Target = "Together.Body_CombineItems_MultiplayerPatch:Body_CombineItems";

	private static bool Prepare() => AccessTools.Method(Target) != null;

	private static MethodBase TargetMethod() => AccessTools.Method(Target);

	[HarmonyPrefix]
	private static bool Prefix(Body combinerguy, Item it1, Item it2, ref bool __result)
	{
		try
		{
			if (!WrenchRepairPatches.TryGetRepairPair(it1, it2, out Item wrench, out Item target))
			{
				return true;
			}
			RefittedWrenchRepairScript script = wrench.GetComponent<RefittedWrenchRepairScript>();
			if (script == null)
			{
				return true;
			}
			__result = false;
			if (MultiplayerAuthority.CanSimulate)
			{
				// 主机：真实维修，耐久经 Together 同步到所有端；__result 保持 false，主机不必再向自己发合并消息。
				RefittedWrenchRepairScript.Result result = script.Repair(target);
				WrenchRepairSync.Report(combinerguy, wrench, result);
				return false;
			}
			if (!MultiplayerAuthority.IsLocalBody(combinerguy))
			{
				// 客机上其他玩家的合并：结果以主机为准，本地不做任何事。
				return false;
			}
			RefittedWrenchRepairScript.Outcome check = script.Check(target);
			if (check != RefittedWrenchRepairScript.Outcome.Repaired)
			{
				// 明显无法维修时就地提示，不必发请求。
				RefittedWrenchRepairScript.ShowFeedback(new RefittedWrenchRepairScript.Result(check), wrench.transform.position, showAlert: true);
				return false;
			}
			WrenchRepairSync.Expect(wrench);
			__result = true;
			return false;
		}
		catch (Exception ex)
		{
			Plugin.Logger.LogWarning("[扳手维修] 联机合并处理失败：" + ex.Message);
			__result = false;
			return false;
		}
	}
}
