using DDEN.LoongNova;
using Mono.Cecil;

internal static class LootRateChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (int source in new[] { 2, 8, 16, 32, 64, 112, 128, 256 })
        foreach (string category in new[] { "tool", "utility", "ammo", "container", "medical" })
        {
            // Expected outcomes in 100,000 successful category draws; keep these independent of production constants.
            var expected = new Dictionary<string, int>();
            if (LootRules.Eligible(source, category))
            {
                if (category == "tool")
                {
                    if (LootRules.IsTrader(source)) expected[Registration.DragonId] = 1000;
                    else if (source == 8) expected[Registration.DragonId] = 500;
                    expected[Registration.WrenchId] = 500;
                    expected[Registration.PickaxeId] = 2000;
                    expected[Registration.SmelterId] = 1500;
                    expected[Registration.ShieldId] = 1000;
                }
                else if (category == "container") expected[Registration.BeltId] = 100;
                else if (category == "medical")
                {
                    expected[MedicalCatalog.InjectorId] = 1000;
                    expected[MedicalCatalog.MedicalId] = 800;
                    expected[CannonAmmoState.RevivalId] = 100;
                    if (source == 2 || LootRules.IsTrader(source)) expected[MedicalCatalog.RegenerationId] = 400;
                }
                else
                {
                    if (category == "utility")
                    {
                        expected[Registration.GunId] = 100;
                        expected[Registration.ChargeGunId] = 100;
                        expected[Registration.CellId] = 800;
                        expected[SpatialCatalog.ChargerId] = 400;
                    }
                    for (int n = 0; n < 6; n++) expected[LootRules.BonusRound(n)] = 600;
                    expected[CannonAmmoState.RevivalId] = 100;
                }
            }
            var effective = expected.ToDictionary(p=>p.Key, p=>p.Value*10);
            if(LootRules.Eligible(source,category) && category=="utility")effective[Registration.NutritionId]=8000;
            if(LootRules.Eligible(source,category) && category=="medical")
            {
                effective[MedicalCatalog.CirculationId]=8000;effective[MedicalCatalog.AwakeningId]=8000;
                if(source==2 || LootRules.IsTrader(source))effective[MedicalCatalog.ResilienceId]=4000;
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
            var direct = new Dictionary<string, int>();
            for (int i = 0; i < 100000; i++)
            {
                string id = LootRules.Select(source, category, (i + 0.5) / 100000);
                if (id != null) direct[id] = direct.GetValueOrDefault(id) + 1;
            }
            check(direct.Count == expected.Count && expected.All(p => direct.GetValueOrDefault(p.Key) == p.Value),
                $"Exact revised direct rates, source {source}, category {category}");
            var bonus = new Dictionary<string, int>();
            int samples = effective.Values.Sum() * 20;
            for (int i = 0; i < samples; i++)
            {
                string id = ArsenalLootPool.Pick(source, category, (i + 0.5) / samples);
                bonus[id] = bonus.GetValueOrDefault(id) + 1;
            }
            check(bonus.Count == effective.Count && effective.All(p => bonus.GetValueOrDefault(p.Key) == p.Value * 20),
                $"The extra pool must normalize existing probabilities into weights without a second rarity roll: {source}/{category}");
            check(ArsenalLootPool.Pick(source, category, 0) == (expected.Count == 0 ? null : expected.Keys.First())
                && (expected.Count == 0 || expected.ContainsKey(ArsenalLootPool.Pick(source, category, 1))),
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
        check(ArsenalLootPool.Pick(8, "battery", 0) == null && LootRules.Select(8, "battery", 0) == null,
            "Battery-specific handling was explicitly declined");
        var replaceable = new[] { Registration.WrenchId, Registration.NutritionId, SpatialCatalog.ChargerId, Registration.SmelterId };
        var preserved = new[]
        {
            Registration.DragonId, Registration.CellId, Registration.BeltId, Registration.GunId, Registration.ChargeGunId,
            Registration.ShieldId, Registration.PickaxeId, Registration.SupplyAccessCardId, Registration.TacticalGogglesId,
            MedicalCatalog.InjectorId, MedicalCatalog.MedicalId, MedicalCatalog.RegenerationId,
            MedicalCatalog.CirculationId, MedicalCatalog.AwakeningId, MedicalCatalog.ResilienceId,
            MedicalCatalog.EmptyId, Registration.MatterId, "unknown-item"
        }.Concat(Enumerable.Range(0,LootRules.RoundCount).Select(LootRules.BonusRound)).ToArray();
        foreach (int source in new[] { 0, 1, 2, 4, 8, 16, 32, 64, 112, 128, 256, 511 })
        {
            foreach (string selected in replaceable)
            {
                check(ArsenalLootPool.PermissionCardCandidate(source,selected)==LootRules.IsTrader(source),
                    "Only the four requested items in trader sources are permission replacement candidates");
                int cards = 0;
                for (int i = 0; i < 1000; i++)
                    if (ArsenalLootPool.UsePermissionCard(source, selected, (i + 0.5) / 1000)) cards++;
                check(cards == (LootRules.IsTrader(source) ? 600 : 0),
                    "Eligible trader awards retain exactly sixty-percent conversion; container and unsupported sources never convert");
            }
            foreach (string selected in preserved)
            {
                check(!ArsenalLootPool.PermissionCardCandidate(source,selected),
                    "Ampoules, dedicated rounds, Dragon and all other awards stay outside the explicit replacement list");
                foreach(double roll in new[]{0d,0.25,0.59999,0.6,1})
                    check(!ArsenalLootPool.UsePermissionCard(source,selected,roll),
                        "Nonmatching awards keep their original item regardless of conversion random value");
            }
        }
        check(!ArsenalLootPool.UsePermissionCard(16, null, 0) && !ArsenalLootPool.UsePermissionCard(16, "", 0)
            && !ArsenalLootPool.UsePermissionCard(16, Registration.WrenchId, double.NaN)
            && !ArsenalLootPool.UsePermissionCard(16, Registration.WrenchId, double.PositiveInfinity)
            && !ArsenalLootPool.UsePermissionCard(16, Registration.WrenchId, -1)
            && !ArsenalLootPool.UsePermissionCard(16, Registration.WrenchId, 0.6)
            && ArsenalLootPool.UsePermissionCard(16, Registration.WrenchId, 0)
            && ArsenalLootPool.UsePermissionCard(16, Registration.WrenchId, 0.59999),
            "Permission replacement cannot bypass a failed award or its exact sixty-percent boundary");
    }

    internal static void Inspect(AssemblyDefinition assembly, Action<bool, string> check)
    {
        var bridge = assembly.MainModule.Types.Single(t => t.Name == "LootPoolPatches");
        var prefix = bridge.Methods.Single(m => m.Name == "Prefix");
        var calls = prefix.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Any(m => m.DeclaringType.Name == "ArsenalLootPool" && m.Name == "TryPick")
            && calls.Any(m => m.DeclaringType.Name == "ArsenalLootPool" && m.Name == "EntryChance")
            && prefix.Parameters.Any(p => p.Name == "__state" && p.IsOut),
            "The installed CCL prefix must actually sample and resolve the extra entry and pass its outcome to the postfix");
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
            && after.Body.Instructions.Any(i=>i.Operand is float f && f==0.06f),
            "Trader-only permission card uses a four-percent initial roll and six-percent empty-arsenal fallback");
        check(after.Body.Instructions.Count(i=>i.Operand is MethodReference m && m.Name=="RemoveAt")==1
            && after.Body.Instructions.Count(i=>i.Operand is MethodReference m && m.Name=="Add")==1,
            "Permission card removes at most one selected common equipment entry and appends one card");
        check(prefix.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "pool")
            && prefix.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "_sourcePools")
            && calls.Any(m => m.Name == "get_IsServer"),
            "The CCL gate must count ordinary category and explicit source entries and remain authoritative on the host");
        var legacy = bridge.Methods.Single(m => m.Name == "LegacyDirectReplacement");
        check(!bridge.Methods.Any(m => m.Name == "Postfix" || m.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPostfix"))
            && legacy.Body.Instructions.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "LootRules" && m.Name == "Select")
            && !bridge.Methods.Where(m => m != legacy && m.HasBody).SelectMany(m => m.Body.Instructions)
                .Any(i => i.Operand is MethodReference m && m.Name == legacy.Name),
            "Direct replacement code must remain dormant, with no postfix registration or live caller");
        using var ccl = AssemblyDefinition.ReadAssembly(File.Exists(@"L:\SteamLibrary\steamapps\common\Casualties Unknown\BepInEx\plugins\CUCoreLib.dll") ? @"L:\SteamLibrary\steamapps\common\Casualties Unknown\BepInEx\plugins\CUCoreLib.dll" : @"L:\SteamLibrary\steamapps\common\Casualties Unknown\BepInEx\plugins\Together\CUCoreLib.dll");
        var registry = ccl.MainModule.Types.Single(t => t.FullName == "CUCoreLib.Registries.DropPoolRegistry");
        check(registry.Fields.Any(f => f.Name == "ExplicitPools" && f.IsStatic && f.FieldType.FullName.Contains("DropPool"))
            && registry.Methods.Any(m => m.Name == "TryGetRandomItemId" && m.Parameters.Count == 3 && m.Parameters[2].IsOut),
            "The bonus bridge must match the installed CCL source pools and draw API");
    }
}
