using DDEN.LoongNova;
using Mono.Cecil;
internal static class TacticalChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var v in new[]{(100f,0f),(0f,100f),(-100f,0f),(0f,-100f),(100f,100f),(-100f,-100f)})
        {
            TacticalScreenGeometry.Edge(400,300,400+v.Item1*20,300+v.Item2*20,60,60,740,540,out float x,out float y);
            check(Math.Abs((x-400)*v.Item2-(y-300)*v.Item1)<0.05f,"Edge arrows stay on the true player-to-source bearing");
            check(x>=60&&x<=740&&y>=60&&y<=540,"Direction markers remain in the safe screen rectangle");
        }
        check(TacticalScreenGeometry.Span(0,5,10,5,4,4,6,6,out float enter,out float exit)&&Math.Abs(enter-0.4f)<0.001&&Math.Abs(exit-0.6f)<0.001,"HUD clipping removes only the intersecting part of a terrain edge");
        check(!TacticalScreenGeometry.Span(0,0,10,0,4,4,6,6,out _,out _),"Terrain outside protected native UI remains unchanged");
        check(TacticalRules.LocatorAvailable(true,true)&&!TacticalRules.LocatorAvailable(false,true)&&!TacticalRules.LocatorAvailable(true,false),"Locator data requires a live actor in a loaded scene, not enabled simulation components");
        check(TacticalRules.ShouldScanDisplay(true,true,true,false,false,false,false,false,false,false,false),
            "Goggles scan is active when world/camera/canvas are ready and no suppressing UI is open");
        check(!TacticalRules.ShouldScanDisplay(false,true,true,false,false,false,false,false,false,false,false)
            && !TacticalRules.ShouldScanDisplay(true,true,true,true,false,false,false,false,false,false,false)
            && !TacticalRules.ShouldScanDisplay(true,true,true,false,true,false,false,false,false,false,false)
            && !TacticalRules.ShouldScanDisplay(true,true,true,false,false,true,false,false,false,false,false)
            && !TacticalRules.ShouldScanDisplay(true,true,true,false,false,false,true,false,false,false,false)
            && !TacticalRules.ShouldScanDisplay(true,true,true,false,false,false,false,true,false,false,false)
            && !TacticalRules.ShouldScanDisplay(true,true,true,false,false,false,false,false,true,false,false)
            && !TacticalRules.ShouldScanDisplay(true,true,true,false,false,false,false,false,false,true,false)
            && !TacticalRules.ShouldScanDisplay(true,true,true,false,false,false,false,false,false,false,true),
            "Goggles scan stops when paused or suppressed by any modal/menu UI");
        var gogglesState = new SpatialPowerState();
        gogglesState.Load(1000f, false);
        gogglesState.Advance(10, TacticalRules.ShouldScanDisplay(true, true, true, false, false, false, false, false, false, false, false));
        check(Math.Abs(gogglesState.Energy - 999.0) < 1e-6, "Goggles drain when scan overlay is visible");
        gogglesState.Advance(20, TacticalRules.ShouldScanDisplay(true, true, true, false, false, true, false, false, false, false, false));
        gogglesState.Advance(15, TacticalRules.ShouldScanDisplay(true, true, true, false, false, false, false, true, false, false, false));
        check(Math.Abs(gogglesState.Energy - 999.0) < 1e-6, "Goggles stop draining while suppressed by crafting/wound UI");
        gogglesState.Advance(5, TacticalRules.ShouldScanDisplay(true, true, true, false, false, false, false, false, false, false, false));
        check(Math.Abs(gogglesState.Energy - 998.5) < 1e-6, "Goggles resume draining when scan overlay becomes visible again");
        check(TacticalRules.TraderSignal(500*500)&&!TacticalRules.TraderSignal(500*500+1)
            &&!TacticalRules.TraderSignal(float.NaN),"Trader guidance stops at exactly 500m and rejects invalid distances");
        foreach(var kind in Enum.GetValues<TacticalKind>())
        {
            check(!TacticalRules.InOffscreenMargin(kind, -20, -12, 20, 12, float.NaN, 0, out _, out _),
                "Invalid coordinates never create warnings: " + kind);
            check(!TacticalRules.InOffscreenMargin(kind, -20, -12, 20, 12, 0, 0, out _, out _),
                "In-viewport targets do not trigger off-screen margin arrows: " + kind);
        }
        foreach(var kind in new[]{TacticalKind.Trap, TacticalKind.Electric, TacticalKind.Turret, TacticalKind.Sound})
        {
            check(TacticalRules.InOffscreenMargin(kind, -20, -12, 20, 12, 36f, 0f, out float dRight, out bool dropRight)
                && Math.Abs(dRight - 16f) < 0.001f && !dropRight
                && !TacticalRules.InOffscreenMargin(kind, -20, -12, 20, 12, 36.01f, 0f, out _, out _)
                && TacticalRules.InOffscreenMargin(kind, -20, -12, 20, 12, 0f, 24f, out _, out _)
                && !TacticalRules.InOffscreenMargin(kind, -20, -12, 20, 12, 0f, 24.01f, out _, out _)
                && TacticalRules.InOffscreenMargin(kind, -20, -12, 20, 12, 0f, -36f, out float dDown, out bool dropDown)
                && Math.Abs(dDown - 24f) < 0.001f && dropDown
                && !TacticalRules.InOffscreenMargin(kind, -20, -12, 20, 12, 0f, -36.01f, out _, out _),
                "Direct-damage hazards use L/R 16, Top 12, Bottom 24 viewport margins: " + kind);
        }
        check(TacticalRules.InOffscreenMargin(TacticalKind.Creature, -20, -12, 20, 12, 36f, 0f, out _, out bool cDrop) && !cDrop
            && !TacticalRules.InOffscreenMargin(TacticalKind.Creature, -20, -12, 20, 12, 36.01f, 0f, out _, out _)
            && TacticalRules.InOffscreenMargin(TacticalKind.Creature, -20, -12, 20, 12, 0f, -24f, out _, out _)
            && !TacticalRules.InOffscreenMargin(TacticalKind.Creature, -20, -12, 20, 12, 0f, -24.01f, out _, out _),
            "Off-screen creatures use L/R 16 and Top/Bottom 12 viewport margins without drop inflation");
        check(TacticalRules.InOffscreenMargin(TacticalKind.Radiation, -20, -12, 20, 12, -32f, 0f, out _, out bool rDrop) && !rDrop
            && !TacticalRules.InOffscreenMargin(TacticalKind.Radiation, -20, -12, 20, 12, -32.01f, 0f, out _, out _)
            && TacticalRules.InOffscreenMargin(TacticalKind.Radiation, -20, -12, 20, 12, 0f, -22f, out _, out _)
            && !TacticalRules.InOffscreenMargin(TacticalKind.Radiation, -20, -12, 20, 12, 0f, -22.01f, out _, out _),
            "Off-screen radiation sources use tight L/R 12 and Top/Bottom 10 viewport margins");
        check(Math.Abs(TacticalRules.EdgeProximity(TacticalKind.Trap, 0f) - 1f) < 0.001f
            && Math.Abs(TacticalRules.EdgeProximity(TacticalKind.Trap, 24f)) < 0.001f
            && TacticalRules.EdgeProximity(TacticalKind.Trap, 6f) > TacticalRules.EdgeProximity(TacticalKind.Trap, 18f),
            "Edge proximity scales smoothly from 1 at the screen edge to 0 at the outer margin");
        foreach(string harmless in new[]{"LampScript","BatteryRecharger","ScrapEaterScript","TraderScript","DamagingCrate","CrystalBehaviour"})
            check(!TacticalRules.HazardScript(harmless),"Benign or low-risk facilities do not become hazard markers: "+harmless);
        foreach(string danger in new[]{"BearTrap","SawbladeScript","SpikeStabberScript","SoundCannon","CoilScript","GrabberPlant","BounceShroom","CactusScript","BloodSuckerScript","CrystalEnemy"})
            check(TacticalRules.HazardScript(danger),"Stationary and creature hazard components remain detectable: "+danger);
        check(TacticalRules.ElderSignal(4,true,true,1000000)&&!TacticalRules.ElderSignal(4,true,true,1000001)
            &&!TacticalRules.ElderSignal(3,true,true,100)&&!TacticalRules.ElderSignal(4,false,true,100)
            &&!TacticalRules.ElderSignal(4,true,false,100),"Elder signals require the native layer, a living active entity and a bounded range");

        // Collinear terrain contour merging tests
        var floor = new ushort[30, 10];
        var dangerTable = new bool[64];
        dangerTable[39] = true;
        for (int x = 5; x < 25; x++) floor[x, 5] = 1;
        var edges = new List<ContourEdge>();
        TacticalTerrainContour.Build(floor, dangerTable, 1, 1, 28, 8, 15f, 5f, edges);
        check(edges.Count == 4
            && edges.Count(e => !e.Danger && Math.Abs(e.Ay - e.By) < 0.001f && Math.Abs(Math.Abs(e.Bx - e.Ax) - 20f) < 0.001f) == 2
            && edges.Count(e => !e.Danger && Math.Abs(e.Ax - e.Bx) < 0.001f && Math.Abs(Math.Abs(e.By - e.Ay) - 1f) < 0.001f) == 2
            && edges.Any(e => Math.Abs(e.Ay - 1f) < 0.001f && Math.Abs(e.By - 1f) < 0.001f && e.Nx == 0 && e.Ny == -1)
            && edges.Any(e => Math.Abs(e.Ay) < 0.001f && Math.Abs(e.By) < 0.001f && e.Nx == 0 && e.Ny == 1)
            && edges.Any(e => Math.Abs(e.Ax + 10f) < 0.001f && Math.Abs(e.Bx + 10f) < 0.001f && e.Nx == 1 && e.Ny == 0)
            && edges.Any(e => Math.Abs(e.Ax - 10f) < 0.001f && Math.Abs(e.Bx - 10f) < 0.001f && e.Nx == -1 && e.Ny == 0),
            "20-tile flat floor must merge into 4 edges with inward normals pointing into the solid block");

        var split = new ushort[20, 10];
        for (int x = 4; x < 10; x++) split[x, 5] = 1;
        for (int x = 10; x < 16; x++) split[x, 5] = 39;
        TacticalTerrainContour.Build(split, dangerTable, 1, 1, 18, 8, 0f, 0f, edges);
        check(edges.Count == 6
            && edges.Count(e => !e.Danger && Math.Abs(e.Ay - e.By) < 0.001f) == 2
            && edges.Count(e => e.Danger && Math.Abs(e.Ay - e.By) < 0.001f) == 2,
            "Adjacent normal and danger tiles must split cleanly at the danger boundary");

        var solid = new ushort[10, 10];
        for (int x = 0; x < 10; x++)
        for (int y = 0; y < 10; y++) solid[x, y] = 1;
        TacticalTerrainContour.Build(solid, dangerTable, 1, 1, 8, 8, 0f, 0f, edges);
        check(edges.Count == 0, "Enclosed interior solid tiles must emit zero contour edges");
    }
    internal static void Inspect(AssemblyDefinition assembly,Action<bool,string> check)
    {
        var types=assembly.MainModule.Types;
        var overlay=types.Single(t=>t.Name=="TacticalGogglesOverlay");
        check(!overlay.Methods.Any(m=>m.Name=="OnGUI"),"Tactical graphics no longer draw above native UI through IMGUI");
        var surface=types.Single(t=>t.Name=="TacticalCanvasSurface");
        check(surface.Methods.Single(m=>m.Name=="Root").Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="SetAsFirstSibling"),"Tactical graphics are placed below all native canvas children");
        check(overlay.Methods.Single(m=>m.Name=="VisibleOverlay").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="craftingPanel"),"Crafting explicitly hides the tactical overlay");
        check(overlay.Methods.Single(m=>m.Name=="LateUpdate").Body.Instructions.Count(i=>i.Operand is MethodReference m&&m.Name.StartsWith("FindObjects"))>=2,"Discovery reconciles newly loaded and re-enabled regions after the initial snapshot");
        check(!overlay.Methods.Single(m=>m.Name=="ScanTargets").Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="SetActive"),"Locating sleeping actors must not wake them or expand simulation");
        var instructions=overlay.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions);
        check(!instructions.Any(i=>i.Operand is MethodReference m&&(m.Name=="Broadcast"||m.Name=="RequestServer")),"Local goggles overlay must never transmit player/terrain/target data");
        foreach(string name in new[]{"ScanTargets","ScanTerrain"})
            check(!overlay.Methods.Single(m=>m.Name==name).Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name.StartsWith("FindObjects")),"Steady scans must use cached objects/world tiles rather than scene searches: "+name);
        var scanTerrain=overlay.Methods.Single(m=>m.Name=="ScanTerrain").Body.Instructions;
        check(scanTerrain.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="TacticalTerrainContour"&&m.Name=="Build")
            &&!scanTerrain.Any(i=>i.Operand is MethodReference m&&m.Name=="GetBlockInfo"),
            "ScanTerrain must merge collinear edges via TacticalTerrainContour.Build without per-tile GetBlockInfo allocations");
        var registration=types.Single(t=>t.Name=="Registration").Methods.Single(m=>m.Name=="RegisterTacticalGoggles").Body.Instructions;
        check(registration.Any(i=>i.Operand as string=="nospawn")&&registration.Any(i=>i.Operand as string=="eyes"),"Direct-spawn-only goggles use the native eyes wear slot");
        check(!types.Single(t=>t.Name=="ArsenalRecipes").Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Any(i=>i.Operand as string==Registration.TacticalGogglesId),"Tactical goggles must not acquire a crafting recipe");
        var pluginAwake = types.Single(t => t.Name == "LoongNovaPlugin").Methods.Single(m => m.Name == "Awake").Body.Instructions;
        check(pluginAwake.Any(i => i.Operand is FieldReference f && f.Name == "GogglesScanActive")
            && pluginAwake.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "TacticalGogglesOverlay" && m.Name == "IsScanActiveFor"),
            "LoongNovaPlugin.Awake wires goggles battery drain directly to visible scan state");
        var crateType = types.Single(t => t.Name == "MicroSpaceCrate");
        var operatingGogglesGetter = crateType.Methods.Single(m => m.Name == "get_OperatingGoggles").Body.Instructions;
        var crateSettle = crateType.Methods.Single(m => m.Name == "Settle").Body.Instructions;
        check(operatingGogglesGetter.Any(i => i.Operand is FieldReference f && f.Name == "GogglesScanActive")
            && crateSettle.Count(i => i.Operand is MethodReference m && m.Name == "get_OperatingGoggles") >= 2,
            "MicroSpaceCrate gates both authoritative and client-predicted goggles drain on OperatingGoggles");
    }
}
