using System;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using EnhancedTools.Fixes;
using HarmonyLib;
using UnityEngine;

namespace EnhancedTools;

[BepInPlugin("com.a4kk.enhancedtools", "EnhancedTools.Rewrite", "1.0.0")]
[BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("net.cucorelib", BepInDependency.DependencyFlags.HardDependency)]
public class Plugin : BaseUnityPlugin
{
	public const string ModGUID = "com.a4kk.enhancedtools";

	public const string ModName = "EnhancedTools.Rewrite";

	public const string ModVersion = "1.0.0";

	internal new static ManualLogSource Logger;

	private readonly Harmony _harmony = new Harmony("com.a4kk.enhancedtools");

	public static Plugin Instance { get; private set; }

	public static AudioClip CampfireLoop { get; private set; }

	public static AudioClip GetCampfireLoop()
	{
		if (CampfireLoop == null)
		{
			CampfireLoop = Resources.FindObjectsOfTypeAll<AudioClip>().FirstOrDefault((AudioClip x) => x.name == "campfireLoop");
		}
		return CampfireLoop;
	}

	private float _nextFixTick;

	public void Awake()
	{
		Logger = base.Logger;
		Instance = this;
		FixSettings.Bind(Config);
		EnhancedTools.Rewrite.MultiplayerAuthority.Initialize();
		foreach (var type in typeof(Plugin).Assembly.GetTypes())
		{
			if (type.Namespace != "EnhancedTools" && type.Namespace != "EnhancedTools.Patches" && type.Namespace != "EnhancedTools.Fixes")
				continue;
			// 单个补丁目标缺失只停用该补丁，不影响其余补丁与物品注册。
			try { _harmony.CreateClassProcessor(type).Patch(); }
			catch (Exception ex) { Logger.LogWarning("补丁 " + type.Name + " 未能应用：" + ex.Message); }
		}
		HeatingCageSync.Install();
		// 联机消息通道（CUCoreLib MultiplayerBridge）；单机时不会收发。
		WrenchRepairSync.Install();
		TourniquetSync.Install();
		LiquidCentrifugeV2Behaviour.Install();
		CustomAutoPump.Install();
		FixSettings.Changed += OnFixSettingsChanged;
		Logger.LogInfo(ModName + " is loaded!");
		CustomItems.RegisterCustomItems();
		RecipeComponents.Register();
		RecipeOverrides.Initialize(FixSettings.DdenOverride.Value, FixSettings.DeepRecipeOptimization.Value);
		CustomRecipes.RegisterCustomRecipes();
		RecipeOverrides.RegisterKitRecipes();
		CUCoreLib.Registries.SaveRegistry.RegisterBodyProvider(EnhancedTools.Rewrite.RecipeProgressSaveProvider.Key,
			new EnhancedTools.Rewrite.RecipeProgressSaveProvider());
		EnhancedTools.Rewrite.HostRecipeAuthority.Install();
	}

	private void Start()
	{
		FixSettings.DetectStandaloneETFix();
	}

	private void Update()
	{
		if (Time.unscaledTime < _nextFixTick) return;
		_nextFixTick = Time.unscaledTime + 0.25f;
		try
		{
			EnhancedTools.Rewrite.RecipeMenuControl.Tick();
			HeatingCageFire.Tick();
			HeatingCageSync.Tick();
			TourniquetSync.Tick();
		}
		catch (Exception ex) { FixSettings.Warn(ex, "更新加热笼状态"); }
	}

	private static void OnFixSettingsChanged()
	{
		HeatingCageFire.ApplySettings();
		HeatingCageSync.Reset();
	}

	private void OnDestroy()
	{
		FixSettings.Changed -= OnFixSettingsChanged;
	}
}


