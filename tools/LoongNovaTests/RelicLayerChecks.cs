using DDEN.LoongNova;
using Newtonsoft.Json.Linq;

internal static class RelicLayerChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var lease=new RelicLayerLease();var terrain=new object();
        check(!lease.Claim(null)&&lease.Claim(terrain)&&!lease.Claim(terrain),"A live map can start automatic placement only once");
        check(lease.Claim(new object())&&!lease.Claim(terrain),"A regenerated terrain array gets a new budget; reconnecting the old map does not");
        check(lease.Claim(terrain,1)&&!lease.Claim(terrain,1)&&lease.Claim(terrain,3)&&!lease.Claim(terrain,0),
            "Reused terrain buffers grant separate layer budgets while repeated visits cannot reroll a layer");
        var counts=Enumerable.Range(0,100).Select(RelicLayerSites.Count).ToArray();
        check(counts.All(c=>c>=1&&c<=3)&&counts.Distinct().Count()==3,"Automatic budget varies from one through three");
        var facilityBudgets=Enumerable.Range(0,10000).Select(RelicLayerSites.MaintenanceCount).ToArray();
        check(facilityBudgets.All(c=>c is 0 or 1)&&facilityBudgets.Sum() is >=1900 and <=2100,
            "A layer has an approximately twenty-percent chance of one facility, never two or more");
        check(Enumerable.Range(0,10000).All(seed=>RelicLayerSites.MaintenanceCount(seed)==facilityBudgets[seed]),
            "Repeated placement attempts cannot reroll the seeded maintenance budget");
        foreach(int relayBudget in new[]{1,2,3})
        {
            var subset=Enumerable.Range(0,10000).Where(seed=>RelicLayerSites.Count(seed)==relayBudget).ToArray();
            double fraction=subset.Average(seed=>RelicLayerSites.MaintenanceCount(seed));
            check(fraction is >=0.17 and <=0.23,
                "The maintenance chance is independent of the existing small-relay budget: relays="+relayBudget+", fraction="+fraction);
        }
        var templates=JObject.Parse(File.ReadAllText("src/DDEN.LoongNova/Modules/World/Structures/relay-rooms.json"));
        foreach(var module in (JArray)templates["modules"])module["chance"]=0;
        var compact=new RelicPlan(templates,17);
        check(compact.Rooms.Count==1&&compact.Rooms[0].Name=="core","Fallback retains the required core and its rewards");
        foreach(int step in new[]{4,8})foreach(int seed in new[]{0,17,83,int.MaxValue})
        {
            var sites=RelicLayerSites.Candidates(compact,121,99,seed,step).ToArray();
            var again=RelicLayerSites.Candidates(compact,121,99,seed,step).ToArray();
            int spanX=121-compact.Width-32,spanY=99-compact.Height-32;
            int expected=((spanX+step-1)/step+1)*((spanY+step-1)/step+1);
            check(sites.Length==expected&&sites.Select(p=>(p.X,p.Y)).Distinct().Count()==expected,
                "Whole-layer permutation visits every grid site once, including short edge intervals");
            check(sites.All(p=>compact.Fits(p.X,p.Y,121,99))&&sites.Select(p=>(p.X,p.Y)).SequenceEqual(again.Select(p=>(p.X,p.Y))),
                "Global sites are bounded and deterministic for host seed");
            check(sites.Any(p=>p.X==16&&p.Y==16)&&sites.Any(p=>p.X==16+spanX&&p.Y==16+spanY),"Fallback reaches both distant map corners");
        }
        check(!RelicLayerSites.Candidates(compact,20,20,1,4).Any(),"Undersized worlds produce no out-of-bounds site");
        check(RelicLayerSites.Candidates(compact,compact.Width+32,compact.Height+32,1,4).Count()==1,"An exactly fitting map has one candidate");
        check(new ushort[]{5,6,7,8,9,10,11,14,20,21,42}.All(RelicLayerSites.ProtectedTile)
            &&new ushort[]{0,1,2,3,4,12,13,15,16,27,35,37,39}.All(t=>!RelicLayerSites.ProtectedTile(t)),
            "Automatic placement preserves artificial construction and infinite boundaries while allowing native ground");
    }
}
