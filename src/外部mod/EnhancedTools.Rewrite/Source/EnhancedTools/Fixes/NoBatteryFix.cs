using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EnhancedTools.Fixes;

/// <summary>
/// 增强钛砍刀/钛镐没有电池时也能使用（不改 condition，仍显示 0%；useAction 内部按无电降低伤害与速度）。
/// 原版 Body.UseItemInHand 并不检查电池，单机本就可用；挡住它的是 Together 的 ItemSync.TooSpentToUse
/// （condition ≤ 0.0001 视为耗尽，客机前缀直接拒绝、主机也拒绝）。这里只把目标工具从“耗尽”判定中排除，
/// 其余仍走 Together 原有的攻击/使用同步流程（原 ET-Fix 抢先调用 useAction 会绕过 Together 的攻击往返设置）。
/// </summary>
[HarmonyPatch]
internal static class NoBatteryTooSpentPatch
{
	private const string Target = "Together.ItemSync:TooSpentToUse";

	private static readonly HashSet<string> Reported = new HashSet<string>();

	private static bool Prepare() => AccessTools.Method(Target) != null;

	private static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(Target);

	[HarmonyPostfix]
	private static void Postfix(Item item, ref bool __result)
	{
		try
		{
			if (!__result || item == null || !FixSettings.Enabled || !FixSettings.NoBatteryIds.Contains(item.id))
			{
				return;
			}
			ItemInfo stats = item.Stats;
			if (stats == null || stats.destroyAtZeroCondition || item.condition > 0.0001f)
			{
				return;
			}
			// 物品的联机实体已销毁时（取不到网络 id）保持 Together 的判定。
			if (EnhancedTools.Rewrite.MultiplayerAuthority.IsRunning && !EnhancedTools.Rewrite.MultiplayerAuthority.TryGetItemId(item, out _))
			{
				return;
			}
			__result = false;
			if (Reported.Add(item.id))
			{
				FixSettings.Debug($"[无电池] {item.id} 允许以 0 耐久使用");
			}
		}
		catch (Exception ex)
		{
			FixSettings.Warn(ex, "无电池使用判定");
		}
	}
}

/// <summary>
/// 装电池后重新点亮工具灯。BatteryItem.LoadBattery 在联机时各端都会执行，这里每端都点亮本地灯：
/// 灯光亮度与 decayMultiplier（耗电）都按本端 lightOn 计算，而耗电由主机结算，只点亮本地玩家的物品会导致
/// 客机装电池后主机侧不耗电、其他玩家看不到灯。lightOn 现为静默本地写入，不再触发 CCL 快照广播，各端执行的开销很小。
/// 电量即物品 condition（LoadBattery 直接复制电池耐久），不再像原 ET-Fix 那样把空电池的 0 改成 0.001。
/// </summary>
[HarmonyPatch(typeof(BatteryItem), "LoadBattery")]
internal static class NoBatteryRelightPatch
{
	[HarmonyPostfix]
	private static void Postfix(BatteryItem __instance)
	{
		try
		{
			if (!FixSettings.Enabled || __instance == null || !__instance.hasBattery)
			{
				return;
			}
			Item item = __instance.GetComponent<Item>();
			if (item == null || !FixSettings.NoBatteryIds.Contains(item.id))
			{
				return;
			}
			CustomLightControl light = item.GetComponent<CustomLightControl>();
			if (light != null)
			{
				light.RelightAfterBattery();
			}
		}
		catch (Exception ex)
		{
			FixSettings.Warn(ex, "装电池后点灯");
		}
	}
}
