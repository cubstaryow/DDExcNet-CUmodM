using System.Reflection;
using EnhancedTools.Rewrite;
using HarmonyLib;

namespace EnhancedTools.Patches;

/// <summary>单机：伤口界面“摘下”渐进式止血带。联机时由 Together 的流程处理（见 <see cref="TogetherWoundSpecialActionPatch"/>）。</summary>
[HarmonyPatch(typeof(PlayerCamera), "WoundSpecialAction")]
public static class WoundSpecialActionPatch
{
	[HarmonyPrefix]
	private static bool Prefix(PlayerCamera __instance)
	{
		if (MultiplayerAuthority.IsRunning)
		{
			return true;
		}
		Limb selectedLimb = __instance.selectedLimb;
		if (selectedLimb == null || __instance.body == null || !__instance.body.conscious)
		{
			return true;
		}
		AdvancedTourniquetScript component = selectedLimb.GetComponent<AdvancedTourniquetScript>();
		if (component != null)
		{
			component.TakeOff(__instance.body);
			return false;
		}
		return true;
	}
}

/// <summary>
/// 联机：Together 在客机本地（预测）和主机（收到客机请求后）都会调用 OG_WoundSpecialAction(healer, limb)，
/// 但它只认识原版止血带/夹板。这里补上渐进式止血带：主机真实摘下并把物品交给操作者，客机只移除镜像。
/// </summary>
[HarmonyPatch]
internal static class TogetherWoundSpecialActionPatch
{
	private const string Target = "Together.PlayerCamera_WoundSpecialAction_MultiplayerPatch:OG_WoundSpecialAction";

	private static bool Prepare() => AccessTools.Method(Target) != null;

	private static MethodBase TargetMethod() => AccessTools.Method(Target);

	[HarmonyPrefix]
	private static bool Prefix(Body healer, Limb targetLimb)
	{
		if (healer == null || targetLimb == null || !healer.conscious)
		{
			return true;
		}
		AdvancedTourniquetScript component = targetLimb.GetComponent<AdvancedTourniquetScript>();
		if (component == null)
		{
			return true;
		}
		component.TakeOff(healer);
		return false;
	}
}
