using DDEN.LoongNova;
using Mono.Cecil;

internal static class LootRateChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (int source in new[] { 2, 8, 16, 32, 64, 112, 128, 256 })
        foreach (string category in new[] { "tool", "utility", "ammo", "container", "medical" })
        {
            // Expected outcomes in 1,000,000 successful category draws; keep these independent of production constants.
            var effective = new Dictionary<string, int>();
            if (LootRules.Eligible(source, category))
            {
                if (category == "tool")
                {
                    if (LootRules.IsTrader(source)) effective[Registration.DragonId] = 10000;
                    else if (source == 8) effective[Registration.DragonId] = 5000;
                    effective[Registration.WrenchId] = 2000;
                    effective[Registration.PickaxeId] = 10000;
                    effective[Registration.SmelterId] = 7500;
                    effective[Registration.ShieldId] = 8000;
                }
                else if (category == "container") effective[Registration.BeltId] = 1000;
                else if (category == "medical")
                {
                    effective[MedicalCatalog.InjectorId] = 7000;
                    effective[MedicalCatalog.MedicalId] = 4000;
                    effective[MedicalCatalog.CirculationId] = 4000;
                    effective[MedicalCatalog.AwakeningId] = 4000;
                    effective[CannonAmmoState.RevivalId] = 1000;
                    if (source == 2 || LootRules.IsTrader(source))
                    {
                        effective[MedicalCatalog.RegenerationId] = 2000;
                        effective[MedicalCatalog.ResilienceId] = 2000;
                    }
                }
                else
                {
                    if (category == "utility")
                    {
                        effective[Registration.GunId] = 1000;
                        effective[Registration.ChargeGunId] = 1000;
                        effective[Registration.CellId] = 2000;
                        effective[SpatialCatalog.ChargerId] = 1000;
                        effective[Registration.NutritionId] = 3000;
                    }
                    for (int n = 0; n < 6; n++) effective[LootRules.BonusRound(n)] = 5000;
                    effective[CannonAmmoState.RevivalId] = 1000;
                }
            }
            double chance = ArsenalLootPool.EntryChance(source, category);
            double totalWeight = ArsenalLootPool.Entries(source, category).Sum(e=>e.Chance);
            check(Math.Abs(chance * ArsenalLootPool.AwardChance - effective.Values.Sum()/1000000d)<1e-12,
                "Dynamic CCL gate must yield the intended rare total, independent of ordinary candidates");
            foreach (var entry in ArsenalLootPool.Entries(source, category))
                check(Math.Abs(chance * ArsenalLootPool.AwardChance * entry.Chance / totalWeight - effective[entry.Id]/1000000d)<1e-12,
                    "Each item must retain its target rarity after both CCL gates and weighted selection");
            int baseline = ArsenalLootPool.BaselineEntries(category);
            foreach (int count in new[]{0,1,baseline,baseline*2,baseline*10})
            {
                double diluted = ArsenalLootPool.EntryChance(source, category,count);
                double expectedFactor = (double)baseline / Math.Max(baseline,count);
                check(Math.Abs(diluted-chance*expectedFactor)<1e-12,
                    "Native-sized or smaller pools retain rarity; doubling/tenfold candidates dilutes every item proportionally");
            }
            var bonus = new Dictionary<string, int>();
            int samples = effective.Values.Sum() * 20;
            for (int i = 0; i < samples; i++)
            {
                string id = ArsenalLootPool.Pick(source, category, (i + 0.5) / samples);
                bonus[id] = bonus.GetValueOrDefault(id) + 1;
            }
            check(bonus.Count == effective.Count && effective.All(p => bonus.GetValueOrDefault(p.Key) == p.Value * 20),
                $"The extra pool must normalize existing probabilities into weights without a second rarity roll: {source}/{category}");
            check(ArsenalLootPool.Pick(source, category, 0) == (effective.Count == 0 ? null : ArsenalLootPool.Entries(source, category).First().Id)
                && (effective.Count == 0 || effective.ContainsKey(ArsenalLootPool.Pick(source, category, 1))),
                "Inclusive zero/one random endpoints must stay inside the eligible bonus pool");
        }
        int awarded = 0;
        for (int i = 0; i < 100000; i++)
            if (ArsenalLootPool.TryPick(8, "tool", (i + 0.5) / 100000, 0.9) != null) awarded++;
        check(awarded == 40000 && ArsenalLootPool.TryPick(8, "tool", 0.4, 0) == null
            && ArsenalLootPool.TryPick(8, "tool", 1, 0) == null && ArsenalLootPool.TryPick(8, "tool", 0, 0) != null,
            "A CCL bonus-entry hit must award an item exactly 40 percent of the time, excluding the 0.4 boundary");
        foreach (int source in new[] { 0, 1, 4, 511 })
        foreach (string category in new[] { "tool", "utility", "medical", "ammo", "battery", "food", "custom", "", null! })
            check(ArsenalLootPool.TryPick(source, category, 0, 0) == null,
                "The extra pool must not bypass unsupported sources or add a separate battery pathway");
        foreach (double invalid in new[] { -1d, double.NaN, double.PositiveInfinity })
            check(ArsenalLootPool.TryPick(8, "tool", invalid, 0) == null
                && ArsenalLootPool.TryPick(8, "tool", 0, invalid) == null,
                "Invalid randomness must not manufacture an extra-pool item");
        check(ArsenalLootPool.Pick(8, "battery", 0) == null,
            "Battery-specific handling was explicitly declined");
    }

    internal static void Inspect(AssemblyDefinition assembly, Action<bool, string> check)
    {
        var bridge = assembly.MainModule.Types.Single(t => t.Name == "LootPoolPatches");
        var prefix = bridge.Methods.Single(m => m.Name == "Prefix");
        var calls = prefix.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Any(m => m.DeclaringType.Name == "ArsenalLootPool" && m.Name == "TryPick")
            && calls.Any(m => m.DeclaringType.Name == "ArsenalLootPool" && m.Name == "EntryChance"),
            "The installed CCL prefix must actually sample and resolve the extra entry");
        check(!calls.Any(m => m.Name == "UsePermissionCard"),
            "CCL awards no longer execute the obsolete per-item card replacement");
        var cardTrade=assembly.MainModule.Types.Single(t=>t.Name=="PermissionCardTrade");
        var awake=assembly.MainModule.Types.Single(t=>t.Name=="LoongNovaPlugin").Methods.Single(m=>m.Name=="Awake");
        foreach(var patchName in new[]{"PermissionCardTrade","LootPoolPatches"})
            check(awake.Body.Instructions.Count(i=>i.Operand is TypeReference t && t.Name==patchName)==1,
                "Trader card and CCL entry patches must each be installed exactly once: "+patchName);
        var before=cardTrade.Methods.Single(m=>m.Name=="Prefix");
        var after=cardTrade.Methods.Single(m=>m.Name=="Postfix");
        check(before.Body.Instructions.Any(i=>i.Operand is float f && f==0.04f)
            && after.Body.Instructions.Any(i=>i.Operand is float f && f==0.10f),
            "Trader-only permission card uses a four-percent initial roll and ten-percent empty-arsenal fallback");
        check(after.Body.Instructions.Count(i=>i.Operand is MethodReference m && m.Name=="RemoveAt")==1
            && after.Body.Instructions.Count(i=>i.Operand is MethodReference m && m.Name=="Add")==1,
            "Permission card removes at most one selected common equipment entry and appends one card");
        check(prefix.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "pool")
            && prefix.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "_sourcePools")
            && calls.Any(m => m.Name == "get_IsServer"),
            "The CCL gate must count ordinary category and explicit source entries and remain authoritative on the host");
        var poolType = assembly.MainModule.Types.Single(t => t.Name == "ArsenalLootPool");
        check(!bridge.Methods.Any(m => m.Name == "Postfix" || m.Name == "LegacyDirectReplacement" || m.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPostfix"))
            && !poolType.Methods.Any(m => m.Name == "UsePermissionCard" || m.Name == "PermissionCardCandidate"),
            "Legacy direct-replacement and obsolete permission-card methods must be removed");
        using var ccl = AssemblyDefinition.ReadAssembly(File.Exists(@"L:\SteamLibrary\steamapps\common\Casualties Unknown\BepInEx\plugins\CUCoreLib.dll") ? @"L:\SteamLibrary\steamapps\common\Casualties Unknown\BepInEx\plugins\CUCoreLib.dll" : @"L:\SteamLibrary\steamapps\common\Casualties Unknown\BepInEx\plugins\Together\CUCoreLib.dll");
        var registry = ccl.MainModule.Types.Single(t => t.FullName == "CUCoreLib.Registries.DropPoolRegistry");
        check(registry.Fields.Any(f => f.Name == "ExplicitPools" && f.IsStatic && f.FieldType.FullName.Contains("DropPool"))
            && registry.Methods.Any(m => m.Name == "TryGetRandomItemId" && m.Parameters.Count == 3 && m.Parameters[2].IsOut),
            "The bonus bridge must match the installed CCL source pools and draw API");
    }
}
