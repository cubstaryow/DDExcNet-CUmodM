using System;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using EnhancedTools.Fixes;
using HarmonyLib;
using UnityEngine;

namespace EnhancedTools;

[BepInPlugin("com.a4kk.enhancedtools", "EnhancedTools.Rewrite", "1.0.1")]
[BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("net.cucorelib", BepInDependency.DependencyFlags.HardDependency)]
public class Plugin : BaseUnityPlugin
{
	public const string ModGUID = "com.a4kk.enhancedtools";

	public const string ModName = "EnhancedTools.Rewrite";

	public const string ModVersion = "1.0.1";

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
		try { InitializePlugin(); }
		catch
		{
			// Never leave global save conversion active after a failed catalog
			// startup, or expose all reserved recipes without their guards.
			_harmony.UnpatchSelf();
			CUCoreLib.Registries.RecipeRegistry.ClearOwnerEntries(RecipeOverrides.Owner, null);
			throw;
		}
	}

	private void InitializePlugin()
	{
		FixSettings.Bind(Config);
		EnhancedTools.Rewrite.MultiplayerAuthority.Initialize();
		bool recipeGuardsReady = true;
		foreach (var type in typeof(Plugin).Assembly.GetTypes())
		{
			if (type.Namespace != "EnhancedTools" && type.Namespace != "EnhancedTools.Patches" && type.Namespace != "EnhancedTools.Fixes")
				continue;
		// 普通修复可单独失败；固定配方的显示／保存保护必须完整安装。
			try { _harmony.CreateClassProcessor(type).Patch(); }
			catch (Exception ex)
			{
				if (type == typeof(EnhancedTools.Patches.RecipeActivationPatch)) recipeGuardsReady = false;
				Logger.LogWarning("补丁 " + type.Name + " 未能应用：" + ex.Message);
			}
		}
		if (!recipeGuardsReady) throw new InvalidOperationException("ET recipe visibility/crafting guards failed; fixed recipe registration stopped.");
		EnhancedTools.Patches.RecipeActivationPatch.InstallMultiplayer(_harmony);
		if (!EnhancedTools.Patches.RecipeLayoutSavePatch.Install(_harmony))
			throw new InvalidOperationException("ET recipe layout load guards failed; fixed recipe registration stopped to protect saved recipe progress.");
		if (!EnhancedTools.Patches.SavedRecipeModePatch.Install(_harmony))
			throw new InvalidOperationException("ET saved recipe mode guards failed; fixed recipe registration stopped to protect saved configuration.");
		HeatingCageSync.Install();
		// 联机消息通道（CUCoreLib MultiplayerBridge）；单机时不会收发。
		WrenchRepairSync.Install();
		TourniquetSync.Install();
		LiquidCentrifugeV2Behaviour.Install();
		CustomAutoPump.Install();
		FixSettings.Changed += OnFixSettingsChanged;
		Logger.LogInfo(ModName + " " + ModVersion + " is loaded!");
		CustomItems.RegisterCustomItems();
		RecipeComponents.Register();
		EnhancedTools.Rewrite.FixedRecipeCatalog.Initialize(FixSettings.DdenOverride.Value, FixSettings.DeepRecipeOptimization.Value);
		EnhancedTools.Rewrite.RecipeLayoutState.CaptureDefinitions();
		EnhancedTools.Rewrite.RecipeLayoutState.RegisterProvider();
		EnhancedTools.Rewrite.SavedRecipeMode.InstallProvider();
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
			EmiCompat.Tick();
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



