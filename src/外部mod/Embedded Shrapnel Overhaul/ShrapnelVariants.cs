using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using BepInEx;
using HarmonyLib;
using Together;
using UnityEngine;
using UnityEngine.UI;

namespace EmbeddedShrapnelOverhaul;

[BepInPlugin("local.casualtiesunknown.randomshrapnelpieces", "Embedded Shrapnel Overhaul", "1.2.4")]
[BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BaseUnityPlugin
{
	public const string PluginGuid = "local.casualtiesunknown.randomshrapnelpieces";

	public const string PluginName = "Embedded Shrapnel Overhaul";

	public const string PluginVersion = "1.2.4";

	internal static Sprite MetalSprite { get; private set; }

	internal static Sprite GlassSprite { get; private set; }

	internal static Plugin Instance;
	internal static bool DebugLog = false;
	private BepInEx.Configuration.ConfigEntry<bool> _debugLog;

	internal static void LogInfo(string message) { if (Instance != null) Instance.Logger.LogInfo((object)message); }
	internal static void LogWarning(string message) { if (Instance != null) Instance.Logger.LogWarning((object)message); }

	private void Update()
	{
		ShrapnelNetwork.Tick();
	}

	private void Awake()
	{
		Instance = this;
		_debugLog = Config.Bind("General", "DebugLog", true, "Log shrapnel gains and sync state changes.");
		DebugLog = _debugLog.Value;
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		MetalSprite = LoadEmbeddedSprite("metalSplinter.png", "Random Shrapnel Metal Splinter");
		GlassSprite = LoadEmbeddedSprite("glassSplinter.png", "Random Shrapnel Glass Splinter");
		var harmony = new Harmony("local.casualtiesunknown.randomshrapnelpieces");
		harmony.PatchAll(typeof(Plugin).Assembly);
		foreach (var patchedMethod in harmony.GetPatchedMethods())
		{
			Logger.LogInfo((object)("[Embedded Shrapnel Overhaul] patched: " + (patchedMethod.DeclaringType != null ? patchedMethod.DeclaringType.Name : "?") + "." + patchedMethod.Name));
		}
		TogetherShrapnelPatches.Install(harmony);
		Logger.LogInfo((object)"Random shrapnel source patch applied.");
	}

	private Sprite LoadEmbeddedSprite(string resourceName, string spriteName)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Expected O, but got Unknown
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			byte[] array = ReadEmbeddedResource(resourceName);
			Texture2D val = new Texture2D(2, 2, (TextureFormat)4, false);
			((UnityEngine.Object)val).name = spriteName + " Texture";
			((Texture)val).filterMode = (FilterMode)0;
			if (!ImageConversion.LoadImage(val, array, false))
			{
				Logger.LogError((object)("Failed to decode embedded image '" + resourceName + "'."));
				UnityEngine.Object.Destroy((UnityEngine.Object)(object)val);
				return null;
			}
			Rect val2 = default(Rect);
			val2 = new Rect(0f, 0f, (float)((Texture)val).width, (float)((Texture)val).height);
			Sprite obj = Sprite.Create(val, val2, new Vector2(0.5f, 0.5f), 100f, 0u, (SpriteMeshType)0);
			((UnityEngine.Object)obj).name = spriteName;
			return obj;
		}
		catch (Exception arg)
		{
			Logger.LogError((object)$"Failed to load embedded shrapnel sprite '{resourceName}': {arg}");
			return null;
		}
	}

	private static byte[] ReadEmbeddedResource(string resourceName)
	{
		using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
		if (stream == null)
		{
			throw new FileNotFoundException("Embedded resource was not found.", resourceName);
		}
		using MemoryStream memoryStream = new MemoryStream();
		stream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}
}
internal enum ShrapnelVisualCategory
{
	Wood,
	Glass,
	Metal
}
internal sealed class ShrapnelProfile
{
	public int MinCountInclusive { get; }

	public int MaxCountInclusive { get; }

	public (ShrapnelVisualCategory category, float chance)[] Distribution { get; }

	public ShrapnelProfile(int minCountInclusive, int maxCountInclusive, params (ShrapnelVisualCategory category, float chance)[] distribution)
	{
		MinCountInclusive = minCountInclusive;
		MaxCountInclusive = maxCountInclusive;
		Distribution = distribution;
	}

	public int RollCount()
	{
		return UnityEngine.Random.Range(MinCountInclusive, MaxCountInclusive + 1);
	}

	public ShrapnelVisualCategory RollCategory()
	{
		float value = UnityEngine.Random.value;
		float num = 0f;
		for (int i = 0; i < Distribution.Length; i++)
		{
			num += Distribution[i].chance;
			if (value <= num || i == Distribution.Length - 1)
			{
				return Distribution[i].category;
			}
		}
		return ShrapnelVisualCategory.Wood;
	}
}
internal static class ShrapnelProfiles
{
	public static readonly ShrapnelProfile GroundGlass = new ShrapnelProfile(3, 5, (ShrapnelVisualCategory.Glass, 1f));

	public static readonly ShrapnelProfile Lightbulb = new ShrapnelProfile(2, 4, (ShrapnelVisualCategory.Glass, 1f));

	public static readonly ShrapnelProfile Bullet = new ShrapnelProfile(4, 5, (ShrapnelVisualCategory.Metal, 1f));

	// Weak gun hits: the employee guard's pistol writes 1-2 in the original (playerDamageMultiplier 0.35),
	// so it rolls 1-2 metal instead of the turret's 4-5.
	public static readonly ShrapnelProfile SmallBullet = new ShrapnelProfile(1, 2, (ShrapnelVisualCategory.Metal, 1f));

	public static readonly ShrapnelProfile MineExplosion = new ShrapnelProfile(4, 5, (ShrapnelVisualCategory.Metal, 0.8f), (ShrapnelVisualCategory.Wood, 0.2f));

	public static readonly ShrapnelProfile DynamiteExplosion = new ShrapnelProfile(4, 5, (ShrapnelVisualCategory.Wood, 1f));

	public static readonly ShrapnelProfile TurretExplosion = new ShrapnelProfile(4, 5, (ShrapnelVisualCategory.Metal, 0.9f), (ShrapnelVisualCategory.Wood, 0.1f));

	public static readonly ShrapnelProfile GenericExplosion = new ShrapnelProfile(4, 5, (ShrapnelVisualCategory.Wood, 1f / 3f), (ShrapnelVisualCategory.Glass, 1f / 3f), (ShrapnelVisualCategory.Metal, 1f / 3f));

	public static readonly ShrapnelProfile Syringe = new ShrapnelProfile(1, 1, (ShrapnelVisualCategory.Metal, 1f));
}
internal static class ShrapnelState
{
	private static readonly Dictionary<Limb, List<ShrapnelVisualCategory>> CategoriesByLimb = new Dictionary<Limb, List<ShrapnelVisualCategory>>();

	/// <summary>
	/// Brings the recorded category list in line with Limb.shrapnel after a write made outside this
	/// mod (Together's own damage code, pulling the last shard, Limb.Heal, ...). Shrinking drops
	/// categories from the end; a missing category is filled with Metal (the vanilla shard) instead
	/// of a random kind, so an uncategorised count can never turn into surprise glass or wood.
	/// </summary>
	public static void Reconcile(Limb limb)
	{
		if (limb == null) return;
		int count = Math.Max(0, limb.shrapnel);
		List<ShrapnelVisualCategory> list;
		if (!CategoriesByLimb.TryGetValue(limb, out list) || list == null)
		{
			if (count == 0)
			{
				CategoriesByLimb.Remove(limb);
				return;
			}
			list = new List<ShrapnelVisualCategory>(count);
			CategoriesByLimb[limb] = list;
		}
		if (list.Count > count) list.RemoveRange(count, list.Count - count);
		while (list.Count < count) list.Add(ShrapnelVisualCategory.Metal);
		if (count == 0) CategoriesByLimb.Remove(limb);
	}

	public static void ApplyProfile(Limb limb, ShrapnelProfile profile)
	{
		if (limb != null && profile != null)
		{
			Reconcile(limb);
			int num = profile.RollCount();
			limb.shrapnel += num;
			List<ShrapnelVisualCategory> orCreateList = GetOrCreateList(limb);
			for (int i = 0; i < num; i++)
			{
				orCreateList.Add(profile.RollCategory());
			}
		}
	}

	public static void TrimToCount(Limb limb, int count)
	{
		if (limb == null)
		{
			return;
		}
		List<ShrapnelVisualCategory> value;
		if (count <= 0)
		{
			CategoriesByLimb.Remove(limb);
		}
		else if (CategoriesByLimb.TryGetValue(limb, out value))
		{
			if (value.Count > count)
			{
				value.RemoveRange(count, value.Count - count);
			}
			if (value.Count == 0)
			{
				CategoriesByLimb.Remove(limb);
			}
		}
	}

	public static void SetVisuals(Limb limb, List<ShrapnelVisualCategory> categories)
	{
		if (limb != null)
		{
			if (categories == null || categories.Count == 0)
			{
				CategoriesByLimb.Remove(limb);
			}
			else
			{
				CategoriesByLimb[limb] = new List<ShrapnelVisualCategory>(categories);
			}
		}
	}

	public static int RecordedCount(Limb limb)
	{
		if (limb == null) return 0;
		List<ShrapnelVisualCategory> list;
		return CategoriesByLimb.TryGetValue(limb, out list) && list != null ? list.Count : 0;
	}

	public static void SetRemote(Limb limb, int count, List<ShrapnelVisualCategory> categories)
	{
		if (limb == null) return;
		limb.shrapnel = count;
		List<ShrapnelVisualCategory> list = new List<ShrapnelVisualCategory>(count);
		for (int i = 0; i < count; i++)
		{
			if (categories != null && i < categories.Count) list.Add(categories[i]);
			else list.Add(ShrapnelVisualCategory.Metal);
		}
		CategoriesByLimb[limb] = list;
	}

	public static List<ShrapnelVisualCategory> GetVisuals(Limb limb, int count)
	{
		if (limb == null)
		{
			return new List<ShrapnelVisualCategory>(count);
		}
		Reconcile(limb);
		List<ShrapnelVisualCategory> orCreateList = GetOrCreateList(limb);
		while (orCreateList.Count < count)
		{
			orCreateList.Add(ShrapnelVisualCategory.Metal);
		}
		if (orCreateList.Count > count)
		{
			orCreateList.RemoveRange(count, orCreateList.Count - count);
		}
		return new List<ShrapnelVisualCategory>(orCreateList);
	}

	public static Sprite ResolveSprite(ShrapnelVisualCategory category, Sprite original)
	{
		switch (category)
		{
		case ShrapnelVisualCategory.Metal:
			if (Plugin.MetalSprite == null)
			{
				return original;
			}
			return Plugin.MetalSprite;
		case ShrapnelVisualCategory.Glass:
			if (Plugin.GlassSprite == null)
			{
				return original;
			}
			return Plugin.GlassSprite;
		case ShrapnelVisualCategory.Wood:
			return original;
		default:
			return original;
		}
	}

	private static List<ShrapnelVisualCategory> GetOrCreateList(Limb limb)
	{
		if (!CategoriesByLimb.TryGetValue(limb, out var value))
		{
			value = new List<ShrapnelVisualCategory>();
			CategoriesByLimb[limb] = value;
		}
		return value;
	}

}
// Together's host-side ShrapnelMinigameSession only tracks the five vanilla shard positions.
// This mod lets a limb carry more than five, so the host session's location list is grown to
// limb.shrapnel before Init() computes how many positions to hide (5 - shrapnel). Without this,
// the host counts only five pieces: pulling those five ends the minigame and the rest vanish.
[HarmonyPatch(typeof(MinigameMPManager.ShrapnelMinigameSession), nameof(MinigameMPManager.ShrapnelMinigameSession.Init))]
internal static class ShrapnelSessionInitPatch
{
	[HarmonyPriority(Priority.First)]
	private static void Prefix(MinigameMPManager.ShrapnelMinigameSession __instance)
	{
		try
		{
			if (!Net.IsRunning || !Net.IsServer) return;
			Limb limb = __instance.limb;
			if (limb == null) return;
			List<Vector2> locations = __instance.shrapnel_locations;
			if (locations == null || locations.Count == 0) return;
			int need = limb.shrapnel;
			if (need <= locations.Count) return;
			int baseCount = locations.Count;
			for (int i = locations.Count; i < need; i++)
			{
				Vector2 pos = locations[i % baseCount] + UnityEngine.Random.insideUnitCircle * 20f;
				locations.Add(pos);
			}
			if (Plugin.DebugLog)
				Plugin.LogInfo("[Embedded Shrapnel Overhaul] shrapnel session locations extended: " + baseCount + " -> " + locations.Count);
		}
		catch (Exception ex)
		{
			Plugin.LogWarning("[Embedded Shrapnel Overhaul] shrapnel session init failed: " + ex.Message);
		}
	}
}
[HarmonyPatch(typeof(ShrapnelMinigame), "Start")]
internal static class ShrapnelMinigameStartPatch
{
	internal static readonly Dictionary<ShrapnelMinigame, List<(RectTransform piece, ShrapnelVisualCategory category)>> SessionVisuals = new Dictionary<ShrapnelMinigame, List<(RectTransform, ShrapnelVisualCategory)>>();

	private static readonly FieldInfo ObjectsRef = AccessTools.Field(typeof(ShrapnelMinigame), "objects");

	private static readonly FieldInfo LimbRef = AccessTools.Field(typeof(ShrapnelMinigame), "limb");

	private static void Postfix(ShrapnelMinigame __instance)
	{
		if (Minigame.game?.spawnedMiniGame == null)
		{
			return;
		}
		Limb val = (Limb)LimbRef.GetValue(__instance);
		List<RectTransform> list = (List<RectTransform>)ObjectsRef.GetValue(__instance);
		if ((UnityEngine.Object)(object)val == (UnityEngine.Object)null || list == null || list.Count == 0)
		{
			return;
		}
		int count = list.Count;
		if (Plugin.DebugLog)
			Plugin.LogInfo("[Embedded Shrapnel Overhaul] minigame start limb.shrapnel=" + val.shrapnel + " objects=" + count);
		int num = Math.Min(count, val.shrapnel);
		int templateHiddenCount = Math.Max(0, count - num);
		EnsureAllPiecesExist(list, val.shrapnel);
		if (Net.IsRunning)
		{
			// Together 5.5.9 only knows 5 shrapnel owner slots / 5 synced locations. Make room for the extra pieces this mod allows.
			try
			{
				var owners = MinigameMPManager.ShrapnelMinigameSession.client_shrapnel_owners;
				int need = Math.Max(list.Count, val.shrapnel);
				while (owners.Count < need) owners.Add(null);
			}
			catch { }
		}
		int num2 = Math.Min(list.Count, val.shrapnel);
		int num3 = Math.Max(0, list.Count - num2);
		RedistributeVisiblePieces(list, num3, num2, templateHiddenCount, num);
		List<ShrapnelVisualCategory> visuals = ShrapnelState.GetVisuals(val, num2);
		List<(RectTransform, ShrapnelVisualCategory)> list2 = new List<(RectTransform, ShrapnelVisualCategory)>(num2);
		for (int i = num3; i < list.Count; i++)
		{
			Image component = ((Component)list[i]).GetComponent<Image>();
			if (component != null)
			{
				ShrapnelVisualCategory shrapnelVisualCategory = visuals[i - num3];
				component.sprite = ShrapnelState.ResolveSprite(shrapnelVisualCategory, component.sprite);
				list2.Add((list[i], shrapnelVisualCategory));
			}
		}
		SessionVisuals[__instance] = list2;
	}

	private static void EnsureAllPiecesExist(List<RectTransform> objects, int targetCount)
	{
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_007f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		//IL_0095: Unknown result type (might be due to invalid IL or missing references)
		if (targetCount > objects.Count)
		{
			int count = objects.Count;
			while (objects.Count < targetCount)
			{
				RectTransform val = objects[objects.Count % count];
				GameObject obj = UnityEngine.Object.Instantiate<GameObject>(((Component)val).gameObject, ((Transform)val).parent);
				((UnityEngine.Object)obj).name = $"{((UnityEngine.Object)((Component)val).gameObject).name}_extra_{objects.Count}";
				RectTransform component = obj.GetComponent<RectTransform>();
				((Transform)component).SetSiblingIndex(((Transform)val).GetSiblingIndex());
				((Transform)component).position = ((Transform)val).position + (Vector3)(UnityEngine.Random.insideUnitCircle * 20f);
				((Transform)component).localScale = ((Transform)val).localScale;
				objects.Add(component);
			}
		}
	}

	private static void RedistributeVisiblePieces(List<RectTransform> objects, int hiddenCount, int visibleCount, int templateHiddenCount, int templateVisibleCount)
	{
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c1: Unknown result type (might be due to invalid IL or missing references)
		if (visibleCount > 0 && templateVisibleCount > 0)
		{
			float num = float.MaxValue;
			float num2 = float.MinValue;
			float num3 = float.MaxValue;
			float num4 = float.MinValue;
			for (int i = templateHiddenCount; i < templateHiddenCount + templateVisibleCount; i++)
			{
				Vector2 anchoredPosition = objects[i].anchoredPosition;
				num = Mathf.Min(num, anchoredPosition.x);
				num2 = Mathf.Max(num2, anchoredPosition.x);
				num3 = Mathf.Min(num3, anchoredPosition.y);
				num4 = Mathf.Max(num4, anchoredPosition.y);
			}
			float num5 = 15f;
			float num6 = 10f;
			float num7 = num - num5;
			float num8 = num2 + num5;
			float num9 = num3 - num6;
			float num10 = num4 + num6;
			for (int j = hiddenCount; j < hiddenCount + visibleCount; j++)
			{
				objects[j].anchoredPosition = new Vector2(UnityEngine.Random.Range(num7, num8), UnityEngine.Random.Range(num9, num10));
			}
		}
	}
}
[HarmonyPatch(typeof(ShrapnelMinigame), "Update")]
internal static class ShrapnelMinigameUpdatePatch
{
	private static readonly FieldInfo ObjectsRef = AccessTools.Field(typeof(ShrapnelMinigame), "objects");

	private static readonly FieldInfo LimbRef = AccessTools.Field(typeof(ShrapnelMinigame), "limb");

	private static void Postfix(ShrapnelMinigame __instance)
	{
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		Limb val = (Limb)LimbRef.GetValue(__instance);
		List<RectTransform> list = (List<RectTransform>)ObjectsRef.GetValue(__instance);
		List<(RectTransform, ShrapnelVisualCategory)> value = null;
		if (val == null || list == null || !ShrapnelMinigameStartPatch.SessionVisuals.TryGetValue(__instance, out value))
		{
			return;
		}
		List<ShrapnelVisualCategory> list2 = new List<ShrapnelVisualCategory>(val.shrapnel);
		for (int i = 0; i < value.Count; i++)
		{
			RectTransform item = value[i].Item1;
			if (item != null && item.anchoredPosition.y < 35f)
			{
				list2.Add(value[i].Item2);
			}
		}
		ShrapnelState.SetVisuals(val, list2);
		if (val.shrapnel == 0)
		{
			ShrapnelMinigameStartPatch.SessionVisuals.Remove(__instance);
		}
	}
}
