using DDEN.LoongNova;

internal static class EquipmentStatusChecks
{
    internal static void Run(Action<bool,string> check)
    {
        string Text(string key) => key + ":{0}";
        var ammo = new CannonAmmoState();
        check(ammo.Load(CannonAmmoState.BioId, 1, false), "Load test magazine");
        string hint = EquipmentStatusText.Cannon(ammo, Text, id => id);
        var lines = hint.Split('\n');
        check(lines.Length == 2 && lines[0].Contains("cannonChamberEmpty") && lines[1].Contains(CannonAmmoState.BioId),
            "Unchambered ammunition belongs only to the magazine line");
        ammo.Rack(); ammo.Load(CannonAmmoState.DemolitionId, 1, false);
        hint = EquipmentStatusText.Cannon(ammo, Text, id => id); lines = hint.Split('\n');
        check(lines.Length == 2 && lines[0].Contains(CannonAmmoState.BioId) && !lines[0].Contains(CannonAmmoState.DemolitionId)
            && lines[1].Contains(CannonAmmoState.DemolitionId), "Mixed loads must show distinct chamber and magazine types");
        ammo.Consume(out _);
        hint = EquipmentStatusText.Cannon(ammo, Text, id => id); lines = hint.Split('\n');
        check(lines[0].Contains("cannonChamberSpent") && !lines[0].Contains(CannonAmmoState.BioId)
            && lines[1].Contains(CannonAmmoState.DemolitionId), "Firing changes only the chamber line to a spent casing");
        ammo.UnloadMagazine(); hint = EquipmentStatusText.Cannon(ammo, Text, id => id);
        check(hint.Contains("cannonChamberSpent") && hint.Contains("cannonMagazineEmpty"), "Unloading reserve preserves spent-chamber feedback");
        ammo.Rack(); hint = EquipmentStatusText.Cannon(ammo, Text, id => id);
        check(hint.Contains("cannonChamberEmpty") && hint.Contains("cannonMagazineEmpty"), "Empty bolt cycle clears both slot descriptions");
        check(EquipmentStatusText.Card(false,true,1000,Text).Contains("waiting")
            && !EquipmentStatusText.Card(false,true,1000,Text).Contains("1000"), "Unknown MP state must not advertise a full card");
        check(EquipmentStatusText.Card(true,false,0,Text).Contains("beltSocketEmpty"), "An absent card is distinct from a depleted installed card");
        check(EquipmentStatusText.Card(true,true,0,Text).Contains("cellSocketDepleted"), "A depleted card must not claim to be ready");
        check(EquipmentStatusText.Card(true,true,49,Text,50).Contains("cellSocketInsufficient")
            && EquipmentStatusText.Card(true,true,50,Text,50).Contains("cellSocketLow"), "Shield guard threshold uses one full interception cost");
        check(EquipmentStatusText.Card(true,true,19,Text,20).Contains("cellSocketInsufficient")
            && !EquipmentStatusText.Card(true,true,20,Text,20).Contains("cellSocketInsufficient"), "Rifle status uses one full shot cost");
        check(EquipmentStatusText.Nutrition(true,0,Text).Contains("nutritionStoredEmpty")
            && EquipmentStatusText.Nutrition(true,200,Text).Contains("nutritionStoredLow")
            && !EquipmentStatusText.Nutrition(true,201,Text).Contains("nutritionStoredLow"), "Nutrition distinguishes empty, low and sufficient reserves");
        check(!EquipmentStatusText.Nutrition(false,1000,Text).Contains("1000"), "Unknown nutrition state hides stale reserve values");
        foreach (var tone in Enum.GetValues<EquipmentStatusText.Tone>())
        {
            string line = EquipmentStatusText.Line("test",tone,15);
            check(line.StartsWith("<color=#") && line.EndsWith("</color>") && !line.Contains('\n'),
                "Each status line must close its color before the normal description");
        }
    }
}
