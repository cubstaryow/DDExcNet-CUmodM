using DDEN.LoongNova;
using Newtonsoft.Json.Linq;

internal static class DisposableSupplyChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var pool = DisposableSupplyRules.Candidates(_ => true);
        check(pool.Count > 20 && pool.Select(e=>e.Id).Distinct().Count()==pool.Count, "Disposable rewards merge eligible categories without duplicated weights");
        check(!pool.Any(e=>e.Id==DisposableSupplyRules.Id || e.Id==SupplyCrateRules.SealedId || e.Id==SupplyCrateRules.OpenId
            || e.Id==SpatialCatalog.CrateId || e.Id==Registration.MatterId || e.Id==Registration.JiahaoId),
            "Disposable rewards exclude recursive crates, crafted-only items and Easter eggs");
        check(pool.Single(e=>e.Id==CannonAmmoState.RevivalId).Weight==LootRules.RevivalMedicalChance,
            "A round eligible in two sources has one reference weight, not the sum");
        var filtered=DisposableSupplyRules.Candidates(id=>id==Registration.PickaxeId);
        check(filtered.Count==1 && DisposableSupplyRules.Pick(filtered,0.99)==Registration.PickaxeId,"Unregistered items must never be selected");
        double total=pool.Sum(e=>e.Weight), start=0;
        foreach(var entry in pool)
        {
            check(DisposableSupplyRules.Pick(pool,(start+entry.Weight/2)/total)==entry.Id,"Each registered reward is reachable in its weighted interval");
            start+=entry.Weight;
        }
        check(DisposableSupplyRules.Pick(pool,0)==pool[0].Id && DisposableSupplyRules.Pick(pool,1)==pool[^1].Id,"Random endpoints select a valid reward");
        check(DisposableSupplyRules.Pick(pool,double.NaN)==null && DisposableSupplyRules.Pick(DisposableSupplyRules.Candidates(_=>false),0)==null,"Invalid or empty reward pools do not manufacture a fallback item");
        var opening=new SingleSupplyOpening();int made=0, consumed=0, destroyed=0;
        check(!opening.TryOpen<object>(()=>null,_=>{},_=>destroyed++,()=>consumed++,out var error) && error!=null && consumed==0,"A failed creation must preserve the original crate");
        check(!opening.TryOpen(()=>new object(),_=>throw new Exception("prepare"),_=>destroyed++,()=>consumed++,out error)
            && destroyed==1 && consumed==0,"Failed reward initialization must clean only the reward and allow retry");
        check(opening.TryOpen(()=>{made++;return new object();},reward=>
            check(!opening.TryOpen(()=>new object(),x=>{},x=>{},()=>consumed++,out _),"Reentrant use must not create a second reward"),
            _=>destroyed++,()=>consumed++,out error) && made==1 && consumed==1,"One successful use yields one reward and consumes one crate");
        check(!opening.TryOpen(()=>{made++;return new object();},_=>{},_=>{},()=>consumed++,out error) && made==1 && consumed==1,
            "Repeated use before deferred destruction cannot duplicate rewards");
        string root=Directory.GetCurrentDirectory();
        var structure=JObject.Parse(File.ReadAllText(Path.Combine(root,"src/DDEN.LoongNova/Structures/relic-test-site.json")));
        var rows=structure["layers"]![0]!["rows"]!.Values<string>().ToArray();
        check(structure["metadata"]!["spawnCounts"]!.Values<int>().Count()==12
            && structure["metadata"]!["spawnCounts"]!.Values<int>().All(n=>n==0),"Prototype must never generate naturally on any supported layer");
        check(rows.Length==12 && rows.All(r=>r!.Length==18) && string.Concat(rows).Count(c=>c=='@')==1,
            "Test site dimensions and single supply placement must match the command footprint");
        check(structure["metadata"]!["customIds"]!.Value<string>("@")==DisposableSupplyRules.Id,"The structure must spawn the disposable item, not an ordinary reusable crate");
    }
}
