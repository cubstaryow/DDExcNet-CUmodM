using DDEN.LoongNova;

internal static class RelayMaterialChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var expected=new Dictionary<string,int>
        {
            [Registration.MatterId]=40,[Registration.ComputeChipId]=30,[Registration.EnergyComponentId]=30,
            [Registration.QuantumRegisterId]=20,[Registration.ElectromagneticDriveId]=20
        };
        var counts=new Dictionary<string,int>();
        for(int i=0;i<140;i++)
        {
            string id=RelayMaterialRules.Pick((i+0.5f)/140);
            counts[id]=counts.TryGetValue(id,out int count)?count+1:1;
        }
        check(counts.Count==5&&expected.All(pair=>counts.TryGetValue(pair.Key,out int count)&&count==pair.Value),
            "Core rewards use only five LN materials at exact 4/3/3/2/2 weights");
        check(RelayMaterialRules.Pick(0)==Registration.MatterId&&RelayMaterialRules.Pick(1)==Registration.ElectromagneticDriveId,
            "Weighted selection handles both Unity random endpoints");
        int created=0,removed=0;
        check(RelayMaterialRules.Prepare(()=>0.2f,id=>{created++;return new object();},o=>removed++,out var full)
            &&created==6&&full.Count==6&&removed==0,"The wrench route prepares exactly six material items and never adds a dragon");
        for(int failure=0;failure<6;failure++)
        {
            created=removed=0;int slot=failure;
            bool ok=RelayMaterialRules.Prepare(()=>0.5f,id=>created++==slot?null:new object(),o=>removed++,out var partial);
            check(!ok&&partial.Count==0&&removed==slot,"Any partial creation failure removes every already-created reward before either source is consumed");
        }
        foreach(float roll in new[]{0f,0.499f,0.5f,1f})
        {
            var ids=new List<string>();
            bool ok=RelayMaterialRules.Prepare(()=>roll,id=>{ids.Add(id);return id;},id=>{},out var rewards,true);
            check(ok&&rewards.Count==(roll<0.5f?9:8)&&ids.Count(id=>id==DisposableSupplyRules.Id)==2
                &&ids.Count(id=>id==Registration.DragonId)==(roll<0.5f?1:0),
                "The permission route adds exactly two disposable supply crates and at most one dragon after its six LN materials");
        }
        removed=0;
        check(!RelayMaterialRules.Prepare(()=>0.1f,id=>id==Registration.DragonId?null:id,id=>removed++,out var failedBonus,true)
            &&removed==8&&failedBonus.Count==0,"A failed optional dragon spawn rolls back all six LN materials and both crates before consuming core or card");
        for(int failure=6;failure<=7;failure++)
        {
            created=removed=0;int slot=failure;
            bool ok=RelayMaterialRules.Prepare(()=>0.9f,id=>created++==slot?null:new object(),o=>removed++,out var partial,true);
            check(!ok&&partial.Count==0&&removed==slot,"A failure in either permission-only crate rolls back the entire prepared reward group");
        }
    }
}
