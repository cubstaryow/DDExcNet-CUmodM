using System;
using System.Reflection;
using CUCoreLib.Registries;
using HarmonyLib;

namespace EnhancedTools.Rewrite;

/// <summary>
/// 写物品运行时 CustomData（随 CCL 物品存档保存），但不触发 CCL 的整份注册表快照广播。
/// CUCoreLib 1.1 的 ItemRegistry.SetCustomData 每次调用都会在主机排队一次完整快照广播
/// （本地化、液体、物品清单、配方、掉落池、地块、建筑……），而快照并不包含物品的 CustomData，
/// 频繁调用只会白白增加联机流量与卡顿。这里直接写 CCL 内部的运行时状态；接口不匹配时退回公开方法。
/// 物品 CustomData 不会同步到客机，需要联机可见的状态请另行同步。
/// </summary>
internal static class QuietCustomData
{
	private static bool resolved;

	private static MethodInfo ensureState;

	private static MethodInfo setValue;

	internal static void Set(Item item, string key, object value)
	{
		if (item == null || string.IsNullOrWhiteSpace(key)) return;
		Resolve();
		if (ensureState != null && setValue != null)
		{
			try
			{
				object[] args = { item, null };
				if (ensureState.Invoke(null, args) is bool ok && ok && args[1] != null)
				{
					setValue.Invoke(args[1], new[] { key, value });
				}
				return;
			}
			catch (Exception ex)
			{
				ensureState = null;
				EnhancedTools.Plugin.Logger?.LogWarning("[CustomData] 静默写入失败，改用 CCL 公开接口：" + ex.Message);
			}
		}
		ItemRegistry.SetCustomData(item, key, value);
	}

	/// <summary>只有值变化时才写入。</summary>
	internal static void SetIfChanged<T>(Item item, string key, T value) where T : IEquatable<T>
	{
		if (item == null) return;
		if (ItemRegistry.HasCustomData(item, key) && ItemRegistry.GetCustomData(item, key, value).Equals(value)) return;
		Set(item, key, value);
	}

	private static void Resolve()
	{
		if (resolved) return;
		resolved = true;
		try
		{
			ensureState = AccessTools.Method(typeof(ItemRegistry), "EnsureRuntimeCustomDataState");
			Type state = AccessTools.Inner(typeof(ItemRegistry), "ItemCustomDataState");
			setValue = state == null ? null : AccessTools.Method(state, "SetValue", new[] { typeof(string), typeof(object) });
		}
		catch
		{
			ensureState = null;
			setValue = null;
		}
	}
}
