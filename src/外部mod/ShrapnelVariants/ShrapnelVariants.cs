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
using UnityEngine;
using UnityEngine.UI;

namespace ShrapnelVariants;

[BepInPlugin("local.casualtiesunknown.randomshrapnelpieces", "ShrapnelVariants", "1.1.0")]
[BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BaseUnityPlugin
{
	public const string PluginGuid = "local.casualtiesunknown.randomshrapnelpieces";

	public const string PluginName = "ShrapnelVariants";

	public const string PluginVersion = "1.1.0";

	internal static Sprite MetalSprite { get; private set; }

	internal static Sprite GlassSprite { get; private set; }

	internal static Plugin Instance;
	internal static bool DebugLog = false;

	internal static void LogInfo(string message) { if (Instance != null) Instance.Logger.LogInfo((object)message); }
	internal static void LogWarning(string message) { if (Instance != null) Instance.Logger.LogWarning((object)message); }

	private void Update()
	{
		ShrapnelNetwork.Tick();
	}

	private void Awake()
	{
		Instance = this;
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		MetalSprite = LoadEmbeddedSprite("metalSplinter.png", "Random Shrapnel Metal Splinter");
		GlassSprite = LoadEmbeddedSprite("glassSplinter.png", "Random Shrapnel Glass Splinter");
		new Harmony("local.casualtiesunknown.randomshrapnelpieces").PatchAll(typeof(Plugin).Assembly);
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

	public static readonly ShrapnelProfile MineExplosion = new ShrapnelProfile(4, 5, (ShrapnelVisualCategory.Metal, 0.8f), (ShrapnelVisualCategory.Wood, 0.2f));

	public static readonly ShrapnelProfile DynamiteExplosion = new ShrapnelProfile(4, 5, (ShrapnelVisualCategory.Wood, 1f));

	public static readonly ShrapnelProfile TurretExplosion = new ShrapnelProfile(4, 5, (ShrapnelVisualCategory.Metal, 0.9f), (ShrapnelVisualCategory.Wood, 0.1f));

	public static readonly ShrapnelProfile GenericExplosion = new ShrapnelProfile(4, 5, (ShrapnelVisualCategory.Wood, 1f / 3f), (ShrapnelVisualCategory.Glass, 1f / 3f), (ShrapnelVisualCategory.Metal, 1f / 3f));

	public static readonly ShrapnelProfile Syringe = new ShrapnelProfile(1, 1, (ShrapnelVisualCategory.Metal, 1f));
}
internal static class ShrapnelState
{
	private static readonly Dictionary<Limb, List<ShrapnelVisualCategory>> CategoriesByLimb = new Dictionary<Limb, List<ShrapnelVisualCategory>>();

	public static void ApplyProfile(Limb limb, ShrapnelProfile profile)
	{
		if (limb != null)
		{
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

	public static void SetRemote(Limb limb, int count, List<ShrapnelVisualCategory> categories)
	{
		if (limb == null) return;
		limb.shrapnel = count;
		List<ShrapnelVisualCategory> list = new List<ShrapnelVisualCategory>(count);
		for (int i = 0; i < count; i++)
		{
			if (categories != null && i < categories.Count) list.Add(categories[i]);
			else list.Add(ChooseFallbackCategory());
		}
		CategoriesByLimb[limb] = list;
	}

	public static List<ShrapnelVisualCategory> GetVisuals(Limb limb, int count)
	{
		if (limb == null)
		{
			return new List<ShrapnelVisualCategory>(count);
		}
		List<ShrapnelVisualCategory> orCreateList = GetOrCreateList(limb);
		while (orCreateList.Count < count)
		{
			orCreateList.Add(ChooseFallbackCategory());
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

	private static ShrapnelVisualCategory ChooseFallbackCategory()
	{
		return UnityEngine.Random.Range(0, 3) switch
		{
			1 => ShrapnelVisualCategory.Metal, 
			2 => ShrapnelVisualCategory.Glass, 
			_ => ShrapnelVisualCategory.Wood, 
		};
	}
}
internal static class ShrapnelHooks
{
	public static void AddGroundGlass(Limb limb)
	{
		ShrapnelNetwork.Gain(limb, ShardSource.GroundGlass);
	}

	public static void AddLightbulb(Limb limb)
	{
		ShrapnelNetwork.Gain(limb, ShardSource.Lightbulb);
	}

	public static void AddBullet(Limb limb)
	{
		ShrapnelNetwork.Gain(limb, ShardSource.Bullet);
	}

	public static void AddSyringe(Limb limb)
	{
		ShrapnelNetwork.Gain(limb, ShardSource.Syringe);
	}

	public static void AddExplosion(Limb limb, int ignoredOriginalAssignment, ExplosionParams param)
	{
		if (limb != null && param != null && !(param.shrapnelChance <= 0f) && !(UnityEngine.Random.value >= param.shrapnelChance))
		{
			ShrapnelNetwork.Gain(limb, ResolveExplosionSource());
		}
	}

	private static ShardSource ResolveExplosionSource()
	{
		StackTrace stackTrace = new StackTrace();
		for (int i = 0; i < stackTrace.FrameCount; i++)
		{
			MethodBase methodBase = stackTrace.GetFrame(i)?.GetMethod();
			if (!(methodBase == null))
			{
				string text = methodBase.DeclaringType?.Name;
				string name = methodBase.Name;
				if (text == "MineScript" && (name == "Update" || name == "OnDestroy")) return ShardSource.MineExplosion;
				if (text == "CustomItemBehaviour" && name == "DynamiteExplode") return ShardSource.DynamiteExplosion;
				if (text == "TurretScript" && name == "Update") return ShardSource.TurretExplosion;
			}
		}
		return ShardSource.GenericExplosion;
	}
}

[HarmonyPatch(typeof(GroundGlass), "OnCollisionEnter2D")]
internal static class GroundGlassPatch
{
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		return ShrapnelTranspilers.ReplaceFixedAssignment(instructions, "AddGroundGlass");
	}
}
[HarmonyPatch(typeof(CustomItemBehaviour), "Update")]
internal static class CustomItemBehaviourUpdatePatch
{
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		return ShrapnelTranspilers.ReplaceSequentialAssignments(instructions, "AddLightbulb", "AddExplosion");
	}
}
[HarmonyPatch(typeof(TurretScript), "Shoot")]
internal static class TurretShootPatch
{
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		return ShrapnelTranspilers.ReplaceFixedAssignment(instructions, "AddBullet");
	}
}
[HarmonyPatch(typeof(SyringeMinigame), "Update")]
internal static class SyringeMinigamePatch
{
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		return ShrapnelTranspilers.ReplaceSyringeAssignment(instructions);
	}
}
[HarmonyPatch(typeof(WorldGeneration), "CreateExplosion")]
internal static class WorldGenerationCreateExplosionPatch
{
	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		return ShrapnelTranspilers.ReplaceExplosionBlock(instructions);
	}
}
internal static class ShrapnelTranspilers
{
	private static readonly FieldInfo LimbShrapnelField = AccessTools.Field(typeof(Limb), "shrapnel");

	private static readonly MethodInfo LimbHasShrapnelGetter = AccessTools.PropertyGetter(typeof(Limb), "hasShrapnel");

	private static readonly MethodInfo MathMaxMethod = AccessTools.Method(typeof(Math), "Max", new Type[2]
	{
		typeof(int),
		typeof(int)
	}, (Type[])null);

	public static IEnumerable<CodeInstruction> ReplaceFixedAssignment(IEnumerable<CodeInstruction> instructions, string helperName)
	{
		List<CodeInstruction> list = new List<CodeInstruction>(instructions);
		MethodInfo operand = AccessTools.Method(typeof(ShrapnelHooks), helperName, (Type[])null, (Type[])null);
		for (int i = 1; i < list.Count; i++)
		{
			if (IsShrapnelStore(list[i]) && LoadsInt(list[i - 1], 5))
			{
				list[i - 1].opcode = OpCodes.Nop;
				list[i - 1].operand = null;
				list[i].opcode = OpCodes.Call;
				list[i].operand = operand;
				break;
			}
		}
		return list;
	}

	public static IEnumerable<CodeInstruction> ReplaceSequentialAssignments(IEnumerable<CodeInstruction> instructions, string firstHelperName, string secondHelperName)
	{
		List<CodeInstruction> list = new List<CodeInstruction>(instructions);
		MethodInfo operand = AccessTools.Method(typeof(ShrapnelHooks), firstHelperName, (Type[])null, (Type[])null);
		MethodInfo operand2 = AccessTools.Method(typeof(ShrapnelHooks), secondHelperName, (Type[])null, (Type[])null);
		bool flag = false;
		for (int i = 1; i < list.Count; i++)
		{
			if (IsShrapnelStore(list[i]))
			{
				if (LoadsInt(list[i - 1], 5) && !flag)
				{
					list[i - 1].opcode = OpCodes.Nop;
					list[i - 1].operand = null;
					list[i].opcode = OpCodes.Call;
					list[i].operand = operand;
					flag = true;
				}
				else if (LoadsInt(list[i - 1], 5))
				{
					list[i - 1].opcode = OpCodes.Ldarg_0;
					list[i - 1].operand = null;
					list[i].opcode = OpCodes.Call;
					list[i].operand = operand2;
					break;
				}
			}
		}
		return list;
	}

	public static IEnumerable<CodeInstruction> ReplaceSyringeAssignment(IEnumerable<CodeInstruction> instructions)
	{
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Expected O, but got Unknown
		List<CodeInstruction> list = new List<CodeInstruction>(instructions);
		MethodInfo operand = AccessTools.Method(typeof(ShrapnelHooks), "AddSyringe", (Type[])null, (Type[])null);
		for (int i = 0; i < list.Count - 1; i++)
		{
			if (CallsMethod(list[i], MathMaxMethod) && IsShrapnelStore(list[i + 1]))
			{
				list[i].opcode = OpCodes.Pop;
				list[i].operand = null;
				list.Insert(i + 1, new CodeInstruction(OpCodes.Pop, (object)null));
				list[i + 2].opcode = OpCodes.Call;
				list[i + 2].operand = operand;
				break;
			}
		}
		return list;
	}

	public static IEnumerable<CodeInstruction> ReplaceExplosionBlock(IEnumerable<CodeInstruction> instructions)
	{
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Expected O, but got Unknown
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00af: Expected O, but got Unknown
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c0: Expected O, but got Unknown
		List<CodeInstruction> list = new List<CodeInstruction>(instructions);
		MethodInfo methodInfo = AccessTools.Method(typeof(ShrapnelHooks), "AddExplosion", (Type[])null, (Type[])null);
		for (int i = 1; i < list.Count; i++)
		{
			if (!CallsMethod(list[i], LimbHasShrapnelGetter))
			{
				continue;
			}
			int num = i - 1;
			int num2 = -1;
			for (int j = i + 1; j < list.Count; j++)
			{
				if (IsShrapnelStore(list[j]))
				{
					num2 = j;
					break;
				}
			}
			if (num2 >= 0)
			{
				List<CodeInstruction> list2 = new List<CodeInstruction>
				{
					CloneWithoutLabels(list[num]),
					new CodeInstruction(OpCodes.Ldc_I4_0, (object)null),
					new CodeInstruction(OpCodes.Ldarg_0, (object)null),
					new CodeInstruction(OpCodes.Call, (object)methodInfo)
				};
				list.RemoveRange(num, num2 - num + 1);
				list.InsertRange(num, list2);
			}
			break;
		}
		return list;
	}

	private static CodeInstruction CloneWithoutLabels(CodeInstruction instruction)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Expected O, but got Unknown
		return new CodeInstruction(instruction.opcode, instruction.operand);
	}

	private static bool CallsMethod(CodeInstruction instruction, MethodInfo method)
	{
		if (!(instruction.opcode == OpCodes.Callvirt) && !(instruction.opcode == OpCodes.Call))
		{
			return false;
		}
		return object.Equals(instruction.operand, method);
	}

	private static bool IsShrapnelStore(CodeInstruction instruction)
	{
		if (instruction.opcode == OpCodes.Stfld)
		{
			return object.Equals(instruction.operand, LimbShrapnelField);
		}
		return false;
	}

	private static bool LoadsInt(CodeInstruction instruction, int value)
	{
		if (instruction.opcode == OpCodes.Ldc_I4_M1)
		{
			return value == -1;
		}
		if (instruction.opcode == OpCodes.Ldc_I4_0)
		{
			return value == 0;
		}
		if (instruction.opcode == OpCodes.Ldc_I4_1)
		{
			return value == 1;
		}
		if (instruction.opcode == OpCodes.Ldc_I4_2)
		{
			return value == 2;
		}
		if (instruction.opcode == OpCodes.Ldc_I4_3)
		{
			return value == 3;
		}
		if (instruction.opcode == OpCodes.Ldc_I4_4)
		{
			return value == 4;
		}
		if (instruction.opcode == OpCodes.Ldc_I4_5)
		{
			return value == 5;
		}
		if (instruction.opcode == OpCodes.Ldc_I4_6)
		{
			return value == 6;
		}
		if (instruction.opcode == OpCodes.Ldc_I4_7)
		{
			return value == 7;
		}
		if (instruction.opcode == OpCodes.Ldc_I4_8)
		{
			return value == 8;
		}
		if (instruction.opcode == OpCodes.Ldc_I4_S)
		{
			return (sbyte)instruction.operand == value;
		}
		if (instruction.opcode == OpCodes.Ldc_I4)
		{
			return (int)instruction.operand == value;
		}
		return false;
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
		int num = Math.Min(count, val.shrapnel);
		int templateHiddenCount = Math.Max(0, count - num);
		EnsureAllPiecesExist(list, val.shrapnel);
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
