using DDEN.LoongNova;

internal static class DisposableSupplyChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var pool=DisposableSupplyRules.Candidates(_=>true);
        var expected=new Dictionary<string,double>
        {
            [Registration.BeltId]=5,[Registration.DragonId]=7,[Registration.WrenchId]=4,
            [Registration.NutritionId]=5,[Registration.SmelterId]=5,[Registration.CellId]=6,
            [MedicalCatalog.InjectorId]=7,[Registration.GunId]=1,[Registration.PickaxeId]=10,
            [Registration.ShieldId]=5,[FluidCatalog.Id]=5,[DisposableSupplyRules.AmmoPair]=4,[DisposableSupplyRules.AmpoulePair]=4
        };
        check(pool.Count==13 && pool.Sum(e=>e.Weight)==68
            && pool.All(e=>expected.TryGetValue(e.Id,out var w)&&w==e.Weight),
            "Station crate has exactly the thirteen requested groups with total weight 68");
        check(!pool.Any(e=>e.Id==Registration.ChargeGunId || e.Id==SpatialCatalog.ChargerId || e.Id==Registration.MatterId),
            "Limited station crate does not inherit unrelated CCL rewards");
        var filtered=DisposableSupplyRules.Candidates(id=>id==Registration.PickaxeId);
        check(filtered.Count==1 && DisposableSupplyRules.Pick(filtered,0.99)==Registration.PickaxeId,
            "Unregistered groups are excluded rather than replaced by an unrelated item");
        check(!DisposableSupplyRules.Candidates(id=>id==MedicalCatalog.InjectorId).Any(),
            "Injector requires both the registered gun and its included medical ampoule");
        double total=pool.Sum(e=>e.Weight),start=0;
        foreach(var entry in pool)
        {
            check(DisposableSupplyRules.Pick(pool,(start+entry.Weight/2)/total)==entry.Id,
                "Every group is reachable once in its weighted interval");
            start+=entry.Weight;
            var items=DisposableSupplyRules.Contents(entry.Id,_=>true,()=>0.5);
            check(items.Count==(entry.Id==DisposableSupplyRules.AmmoPair||entry.Id==DisposableSupplyRules.AmpoulePair?2:1),
                "Only the ammunition and ampoule groups produce two independent items");
        }
        var ammoRolls=new Queue<double>(new[]{0.0,1.0});
        var pair=DisposableSupplyRules.Contents(DisposableSupplyRules.AmmoPair,_=>true,()=>ammoRolls.Dequeue());
        check(pair.SequenceEqual(new[]{CannonAmmoState.BioId,CannonAmmoState.RevivalId}) && ammoRolls.Count==0,
            "Two ammunition rolls are independent and include the full dedicated cannon family");
        for(int i=0;i<LootRules.RoundCount;i++)
        {
            var rounds=DisposableSupplyRules.Contents(DisposableSupplyRules.AmmoPair,_=>true,()=>((double)i+0.5)/LootRules.RoundCount);
            check(rounds.Count==2&&rounds.All(id=>id==LootRules.BonusRound(i)),
                "Every cannon type is eligible and duplicate rolls still yield two rounds");
        }
        var ampoules=new[]{MedicalCatalog.MedicalId,MedicalCatalog.RegenerationId,MedicalCatalog.CirculationId,MedicalCatalog.AwakeningId,MedicalCatalog.ResilienceId};
        for(int i=0;i<ampoules.Length;i++)
        {
            var doses=DisposableSupplyRules.Contents(DisposableSupplyRules.AmpoulePair,_=>true,()=>((double)i+0.5)/ampoules.Length);
            check(doses.Count==2&&doses.All(id=>id==ampoules[i]),"Every filled medical ampoule has one equal inner-group weight");
        }
        check(DisposableSupplyRules.Contents(DisposableSupplyRules.AmpoulePair,id=>id==MedicalCatalog.AwakeningId,()=>1).SequenceEqual(new[]{MedicalCatalog.AwakeningId,MedicalCatalog.AwakeningId}),
            "A partially registered ampoule family never creates a missing type");
        check(DisposableSupplyRules.Contents(DisposableSupplyRules.AmmoPair,_=>false,()=>0).Count==0
            && DisposableSupplyRules.Contents(DisposableSupplyRules.AmpoulePair,_=>true,()=>double.NaN).Count==0
            && DisposableSupplyRules.Contents(Registration.ChargeGunId,_=>true,()=>0).Count==0,
            "Empty, invalid and unlisted contents preserve the original crate");
        check(DisposableSupplyRules.Pick(pool,0)==pool[0].Id && DisposableSupplyRules.Pick(pool,1)==pool[^1].Id,
            "Random endpoints select valid groups");
        check(DisposableSupplyRules.Pick(pool,double.NaN)==null && DisposableSupplyRules.Pick(DisposableSupplyRules.Candidates(_=>false),0)==null,
            "Invalid or empty reward pools do not manufacture a fallback");
        var opening=new SingleSupplyOpening();int made=0,consumed=0,destroyed=0;
        check(!opening.TryOpen<object>(()=>null,_=>{},_=>destroyed++,()=>consumed++,out var error)&&error!=null&&consumed==0,
            "Failed creation preserves the source crate");
        check(!opening.TryOpen(()=>new object(),_=>throw new Exception("prepare"),_=>destroyed++,()=>consumed++,out error)
            && destroyed==1&&consumed==0,"Failed initialization cleans only its reward and permits retry");
        check(opening.TryOpen(()=>{made++;return new object();},reward=>
            check(!opening.TryOpen(()=>new object(),x=>{},x=>{},()=>consumed++,out _),"Reentrant use cannot create a second reward"),
            _=>destroyed++,()=>consumed++,out error)&&made==1&&consumed==1,"Successful use consumes one crate");
        check(!opening.TryOpen(()=>{made++;return new object();},_=>{},_=>{},()=>consumed++,out error)&&made==1&&consumed==1,
            "Repeated use before deferred destruction cannot duplicate rewards");
        var paired=new SingleSupplyOpening();int pairsConsumed=0,pairsDestroyed=0;
        check(!paired.TryOpen(()=>new List<object>(),list=>
            {list.Add(new object());throw new Exception("second item creation");},
            list=>pairsDestroyed+=list.Count,()=>pairsConsumed++,out error)&&error!=null&&pairsDestroyed==1&&pairsConsumed==0,
            "If the second reward fails, the first is rolled back and the unopened crate remains");
        check(paired.TryOpen(()=>new List<object>(),list=>
            {list.Add(new object());list.Add(new object());},
            list=>pairsDestroyed+=list.Count,()=>pairsConsumed++,out error)&&pairsConsumed==1&&pairsDestroyed==1,
            "Retry can deliver the full pair while consuming the source only once");
        check(!paired.TryOpen(()=>new List<object>(),list=>list.Add(new object()),
            list=>pairsDestroyed+=list.Count,()=>pairsConsumed++,out error)&&pairsConsumed==1,
            "A completed pair cannot be opened twice");
    }
}
