using System;
using System.Collections.Generic;
using System.Linq;
using DDEN.LoongNova;
using Mono.Cecil;

internal static class DemolitionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        float Health(ushort id) => id switch
        {
            1 => 100f,
            2 => 25f,
            3 => 60f,
            6 => 5000f,
            7 => 30f,
            9 => 150f,
            10 => 15000f,
            11 => 100f,
            14 => 420133760f,
            25 => 50f,
            34 => 2000f,
            35 => 4000f,
            42 => 420133760f,
            _ => 0f
        };

        // 1. Full charge (1000 structure damage) penetrates 6 lightrock tiles along the ray + tip burst.
        var rockMap = new ushort[30, 20];
        for (int x = 5; x <= 20; x++)
        for (int y = 5; y <= 15; y++)
            rockMap[x, y] = 1;
        var fullPlan = DemolitionRules.Simulate(rockMap, Health, 1.5, 10.5,
            new[] { (1.0, 0.0) }, 1000f, 5f, 5f, 200, () => 0f);
        check(fullPlan.Pellets.Count == 1 && fullPlan.Pellets[0].BrokenCount == 6 && fullPlan.Destroyed.Count == 9,
            "Full-charge demolition needle must pierce 6 lightrock tiles and crack 3 orthogonal tip neighbors");
        check(fullPlan.Bursts.Count == 1 && fullPlan.Bursts[0].X == 10 && fullPlan.Bursts[0].Y == 10,
            "Tip burst must anchor at the final penetrated cell");
        check(fullPlan.Drops.Count == 0, "Ordinary rock must not drop loot");

        // 2. Uncharged (200 structure damage) pierces 1 lightrock tile; tip burst leaves 80 on tile 2 and 50 on side neighbors.
        var basePlan = DemolitionRules.Simulate(rockMap, Health, 1.5, 10.5,
            new[] { (1.0, 0.0) }, 200f, 1f, 5f, 200, () => 0f);
        check(basePlan.Pellets[0].BrokenCount == 1 && basePlan.Destroyed.Count == 1
            && basePlan.Residuals.Any(r => r.X == 6 && r.Y == 10 && Math.Abs(r.Damage - 80f) < 0.01f)
            && basePlan.Residuals.Any(r => r.X == 5 && r.Y == 9 && Math.Abs(r.Damage - 50f) < 0.01f),
            "Uncharged demolition needle pierces 1 lightrock tile and leaves residual burst damage on neighbors");

        // 3. Soft block (gravel = 25) is capped at 8 ray tiles at full charge.
        var gravelMap = new ushort[30, 20];
        for (int x = 5; x <= 25; x++)
        for (int y = 5; y <= 15; y++)
            gravelMap[x, y] = 2;
        var softPlan = DemolitionRules.Simulate(gravelMap, Health, 1.5, 10.5,
            new[] { (1.0, 0.0) }, 1000f, 5f, 5f, 200, () => 0f);
        check(softPlan.Pellets[0].BrokenCount == 8 && softPlan.Destroyed.Count == 11,
            "Soft-block penetration along the ray must respect the 8-tile cap");

        // 4. Indestructible blocks (14, 42) stop needles immediately.
        foreach (ushort solid in new ushort[] { 14, 42 })
        {
            var wallMap = new ushort[20, 20];
            wallMap[5, 10] = 1;
            wallMap[6, 10] = solid;
            wallMap[7, 10] = 1;
            var wallPlan = DemolitionRules.Simulate(wallMap, Health, 1.5, 10.5,
                new[] { (1.0, 0.0) }, 1000f, 5f, 5f, 200, () => 0f);
            check(wallPlan.Pellets[0].HitIndestructible && !wallPlan.Destroyed.Any(c => c.BlockId == solid)
                && !wallPlan.Destroyed.Any(c => c.X == 7),
                "Indestructible block " + solid + " must halt penetration without taking damage");
        }

        // 5. Multi-needle focus breaks copper (34) and titanium (35) and drops rawcopper / ilmenitechunk only.
        var oreMap = new ushort[20, 20];
        oreMap[5, 10] = 34;
        oreMap[6, 10] = 35;
        oreMap[5, 11] = 7;
        oreMap[5, 9] = 9;
        var oreDirs = new List<(double, double)>();
        for (int i = 0; i < 8; i++) oreDirs.Add((1.0, 0.0));
        var orePlan = DemolitionRules.Simulate(oreMap, Health, 1.5, 10.5,
            oreDirs, 1000f, 5f, 5f, 200, () => 0f);
        check(orePlan.Drops.Count(d => d.ItemId == "rawcopper") == 1
            && orePlan.Drops.Count(d => d.ItemId == "ilmenitechunk") == 1
            && orePlan.Drops.Count == 2,
            "Copper and titanium ores must drop rawcopper and ilmenitechunk while non-ore blocks drop nothing");

        // 6. Scrapmetal drops are merged into consolidated condition stacks (<= 1.0 per item).
        var scrapMap = new ushort[20, 20];
        scrapMap[5, 10] = 3;
        scrapMap[6, 10] = 3;
        scrapMap[7, 10] = 3;
        var scrapPlan = DemolitionRules.Simulate(scrapMap, Health, 1.5, 10.5,
            new[] { (1.0, 0.0) }, 1000f, 5f, 5f, 200, () => 0.25f);
        check(scrapPlan.Drops.Count == 1 && scrapPlan.Drops[0].ItemId == "scrapmetal"
            && Math.Abs(scrapPlan.Drops[0].Condition - 0.2625f) < 0.001f,
            "Broken scrap piles must merge into one scrapmetal item");

        var steelMap = new ushort[20, 20];
        steelMap[5, 10] = 6;
        steelMap[6, 10] = 6;
        var steelDirs = Enumerable.Repeat((1.0, 0.0), 12).ToList();
        var steelPlan = DemolitionRules.Simulate(steelMap, Health, 1.5, 10.5,
            steelDirs, 1000f, 5f, 5f, 200, () => 0.5f);
        var steelDrops = steelPlan.Drops.Where(d => d.ItemId == "scrapmetal").ToList();
        check(steelDrops.Count == 2 && Math.Abs(steelDrops.Sum(d => d.Condition) - 1.5f) < 0.001f
            && steelDrops.All(d => d.Condition <= 1f && d.Condition > 0f),
            "Merged scrapmetal exceeding 1.0 condition must split cleanly into full stacks plus remainder");
    }

    internal static void Inspect(AssemblyDefinition assembly, Action<bool, string> check)
    {
        var types = assembly.MainModule.Types;
        var serviceFire = types.Single(t => t.Name == "CannonService").Methods.Single(m => m.Name == "Fire");
        check(serviceFire.Body.Instructions.Any(i => i.Operand is Mono.Cecil.MethodReference m && m.DeclaringType.Name == "CannonDemolition" && m.Name == "Fire"),
            "CannonService.Fire must route demolition rounds through CannonDemolition.Fire");

        var demoFire = types.Single(t => t.Name == "CannonDemolition").Methods.Single(m => m.Name == "Fire").Body.Instructions;
        check(demoFire.Any(i => i.Operand as string == "Ground")
            && demoFire.Any(i => i.Operand is Mono.Cecil.MethodReference m && m.DeclaringType.Name == "LayerMask" && m.Name == "GetMask"),
            "CannonDemolition.Fire must include the Ground layer so BuildingEntity creatures and props are hit");

        var utilityTick = types.Single(t => t.Name == "CannonUtility").Methods.Single(m => m.Name == "Tick");
        check(utilityTick.Body.Instructions.Any(i => i.Operand is Mono.Cecil.MethodReference m && m.DeclaringType.Name == "CannonDemolition" && m.Name == "Tick"),
            "CannonUtility.Tick must step queued demolition jobs");

        var demoTick = types.Single(t => t.Name == "CannonDemolition").Methods.Single(m => m.Name == "Tick").Body.Instructions;
        check(demoTick.Any(i => i.Operand is Mono.Cecil.MethodReference m && m.Name == "SetBlockNoUpdate")
            && demoTick.Count(i => i.Operand is Mono.Cecil.MethodReference m && m.DeclaringType.Name == "UtilityNativeSync" && m.Name == "FlushBlocks") == 2,
            "Demolition staggered block updates must flush the Together block queue before and after writing");

        var pulseVisual = types.Single(t => t.Name == "PulseVisual");
        check(pulseVisual.Methods.Any(m => m.Name == "PlayBursts")
            && pulseVisual.Methods.Single(m => m.Name == "PlayPellet").Body.Instructions
                .Any(i => i.Operand is Mono.Cecil.MethodReference m && m.DeclaringType.Name == "Shaker" && m.Name == "Shake"),
            "PulseVisual must render demolition burst flashes and trigger camera shake");
    }
}
