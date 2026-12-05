using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using BepInEx.Configuration;

namespace EnhancedTools.Fixes;

/// <summary>
/// 常驻内嵌修复及唯一的可选 DDEN 配方覆写配置。
/// 配置写在 Enhanced Tools 自己的 cfg（com.a4kk.enhancedtools.cfg）中，不再依赖独立的 ET-Fix 插件。
/// </summary>
internal static class FixSettings
{
	/// <summary>独立 ET-Fix 的 GUID：若同时安装，内嵌修复全部让位，避免重复补丁。</summary>
	internal const string StandaloneETFixGuid = "com.dden.heatingcagefix";

	internal static ConfigEntry<bool> DdenOverride;
	internal static ConfigEntry<bool> DeepRecipeOptimization;

	/// <summary>检测到独立 ET-Fix 时为 true，所有内嵌修复不再生效。</summary>
	internal static bool StandaloneETFix { get; private set; }

	/// <summary>固定的无电池修复物品 id。</summary>
	internal static readonly HashSet<string> NoBatteryIds = new HashSet<string>();

	internal static event Action Changed;

	internal static void Bind(ConfigFile config)
	{
		DdenOverride = config.Bind("DDEN", "DDEN覆写", false, "仅新建存档生效，不支持修改已有存档的配方模式；切换后需要新建存档。用通用组件归并零散材料。设置随存档保存，读档以存档配置为准；联机以主机本局配置为准，不改写本机偏好。");
		NoBatteryIds.Add("enhancedmachete");
		DeepRecipeOptimization = config.Bind("DDEN", "DDEN深度配方优化", false, "仅新建存档生效，不支持修改已有存档的配方模式；切换后需要新建存档。需要开启 DDEN覆写，调整组件用量并增加跨级路线。设置随存档保存，读档以存档配置为准；联机以主机本局配置为准，不改写本机偏好。");
		NoBatteryIds.Add("enhancedpickaxe");
	}

	/// <summary>在所有插件 Awake 之后调用：独立 ET-Fix 依赖本插件，加载顺序在后，只能在 Start 时检测。</summary>
	internal static void DetectStandaloneETFix()
	{
		bool found = Chainloader.PluginInfos.ContainsKey(StandaloneETFixGuid);
		if (found == StandaloneETFix) return;
		StandaloneETFix = found;
		if (found)
		{
			Plugin.Logger.LogWarning("[修复] 检测到独立 ET-Fix（" + StandaloneETFixGuid + "）。Enhanced Tools 已内置相同修复，本次内嵌修复停用以免重复；请移除独立 ET-Fix.dll。");
		}
		Notify();
	}

	internal static bool Enabled => !StandaloneETFix;

	internal static void Warn(Exception ex, string action) => Plugin.Logger?.LogWarning("[修复] " + action + "：" + ex.Message);
	internal static void Debug(string message) => Plugin.Logger?.LogDebug("[修复] " + message);

	private static void Notify()
	{
		try { Changed?.Invoke(); }
		catch (Exception ex) { Warn(ex, "应用修复配置"); }
	}
}
