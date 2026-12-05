using HarmonyLib;

namespace EnhancedTools.Patches;

[HarmonyPatch(typeof(WoundView), "UpdateView")]
public static class WoundViewPatch
{
	[HarmonyPostfix]
	private static void Postfix(WoundView __instance)
	{
		if (__instance.body == null)
		{
			return;
		}
		Limb limb = __instance.body.limbs[__instance.limbLookingAt];
		if (!(limb == null))
		{
			AdvancedTourniquetScript component = limb.GetComponent<AdvancedTourniquetScript>();
			if (component != null)
			{
				__instance.specialUseButton.SetActive(value: true);
				__instance.specialUseText.text = Locale.GetOther("removetourniquet");
				__instance.specialUseTip.tipName = "";
			}
		}
	}
}
