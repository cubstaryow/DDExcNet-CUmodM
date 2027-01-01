// SPDX-License-Identifier: MPL-2.0
using System.IO;
using CUCharacterLib;
using CUCoreLib.Registries;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace WhiteDragon;

[HarmonyPatch]
internal static class DragonText
{
    private static JObject Read(string language)
    {
        using var stream = typeof(DragonText).Assembly.GetManifestResourceStream($"WhiteDragon.Locales.{language}.json");
        using var reader = new StreamReader(stream);
        return JObject.Parse(reader.ReadToEnd());
    }

    private static readonly JObject Zh = Read("zh-CN"), En = Read("EN");
    private static LocalizedText Pair(string key) => new((string)Zh[key], (string)En[key]);
    internal static readonly LocalizedText Name = Pair("name");
    internal static readonly LocalizedText Description = Pair("description");
    internal static readonly LocalizedText Traits = new(
        string.Join("\n", Zh["traits"].ToObject<string[]>()),
        string.Join("\n", En["traits"].ToObject<string[]>()));
    internal static readonly LocalizedText FlameName = Pair("flameName");
    internal static readonly LocalizedText Breath = Pair("breath");
    internal static readonly LocalizedText Exhausted = Pair("exhausted");
    internal static readonly LocalizedText FlameDescription = Pair("flameDescription");
    internal static readonly LocalizedText Summary = Pair("summary");

    [HarmonyPatch(typeof(Locale), nameof(Locale.LoadLanguage))]
    [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyAfter("net.cucorelib")]
    internal static void Refresh()
    {
        LocaleRegistry.Register("item", Flame.Id, FlameName.Resolve());
        LocaleRegistry.Register("item", Flame.Id + "dsc", FlameDescription.Resolve());
        if (Item.GlobalItems != null && Item.GlobalItems.TryGetValue(Flame.Id, out var info))
            RefreshItem(Flame.Id, info);
    }

    // CUCoreLib can replace the item definition on a multiplayer content refresh.
    [HarmonyPatch(typeof(Item), nameof(Item.GetItem))]
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void RefreshItem(string id, ItemInfo __result)
    {
        if (id != Flame.Id || __result == null) return;
        __result.fullName = FlameName.Resolve();
        __result.description = FlameDescription.Resolve();
    }
}
