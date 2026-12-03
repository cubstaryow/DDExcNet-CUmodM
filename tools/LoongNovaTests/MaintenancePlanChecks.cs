using DDEN.LoongNova;
using Newtonsoft.Json.Linq;
using Mono.Cecil;
using System.Security.Cryptography;

internal static class MaintenancePlanChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var variants=new HashSet<string>();var functions=new HashSet<string>();
        var topologyShapes=new Dictionary<string,HashSet<string>>();
        var counts=new HashSet<int>();bool left=false,right=false,damaged=false;
        for(int seed=0;seed<512;seed++)
        {
            var plan=RelicPlan.Maintenance(seed);var same=RelicPlan.Maintenance(seed);
            check(plan.IsMaintenance && plan.Width is >=3 and <=32 && plan.Height is >=10 and <=24,
                "Manual maintenance station fits a compact 32x24 maximum footprint; seed="+seed);
            var roofLevels=Enumerable.Range(2,plan.Width-4).Select(x=>Enumerable.Range(0,plan.Height)
                .Where(y=>plan.At(x,y) is 6 or 7).DefaultIfEmpty(-1).Max()).ToArray();
            var broadRoofs=roofLevels.GroupBy(y=>y).Where(g=>g.Count()>=3).Select(g=>g.Key).ToArray();
            check(broadRoofs.Length>=2 && broadRoofs.Max()-broadRoofs.Min()>=2 && roofLevels.Distinct().Count()>=3,
                "The maintenance silhouette retains distinct low/high roofs and stepped corners rather than a row of equal-height boxes; seed="+seed);
            check(plan.Width==same.Width && plan.Height==same.Height && plan.Mirrored==same.Mirrored
                && plan.EntryX==same.EntryX && plan.EntryY==same.EntryY && plan.Tiles.SequenceEqual(same.Tiles)
                && plan.Entities.Select(EntityKey).SequenceEqual(same.Entities.Select(EntityKey))
                && plan.Rooms.Select(RoomKey).SequenceEqual(same.Rooms.Select(RoomKey)),
                "Identical maintenance seeds reproduce geometry, room functions, entrance and all entity sockets");
            variants.Add(Convert.ToHexString(SHA256.HashData(plan.Tiles.SelectMany(BitConverter.GetBytes).ToArray()))
                +string.Join("|",plan.Rooms.Select(RoomKey)));
            counts.Add(plan.Rooms.Count);left|=!plan.Mirrored;right|=plan.Mirrored;
            string topology=Topology(plan);
            if(!topologyShapes.TryGetValue(topology,out var shapes))topologyShapes[topology]=shapes=new HashSet<string>();
            shapes.Add(Silhouette(plan));
            check(Enumerable.Range(0,plan.Width).Any(x=>plan.At(x,0)!=RelicPlan.Keep)
                &&Enumerable.Range(0,plan.Width).Any(x=>plan.At(x,plan.Height-1)!=RelicPlan.Keep)
                &&Enumerable.Range(0,plan.Height).Any(y=>plan.At(0,y)!=RelicPlan.Keep)
                &&Enumerable.Range(0,plan.Height).Any(y=>plan.At(plan.Width-1,y)!=RelicPlan.Keep),
                "Omitted modules leave no all-Keep border in the final cropped footprint");
            foreach(var room in plan.Rooms){functions.Add(room.Name);damaged|=room.Damaged;}
            check(plan.Rooms.Count is >=2 and <=4 && plan.Rooms.Count(r=>r.Name=="core")==1
                && plan.Rooms.All(r=>r.Height>=8) && !plan.Rooms.Single(r=>r.Name=="core").Damaged,
                "A protected standing-height core anchors a small set of functional rooms");
            check(plan.Entities.Count(e=>e.Id==RelicPlan.BeaconId)==1 && plan.Entities.Last().Id==RelicPlan.BeaconId,
                "Core is placed only once and after the rest of the test station");
            check(plan.Entities.All(e=>e.Id is "ladder" or "LifePodLight" or "medcrate" or "foodbox"
                or "containercrate" or "rechargingstation" || e.Id==RelicPlan.BeaconId),
                "Environment uses existing utility fixtures and native rewards without a second core-reward payout");
            var rewards=plan.Entities.Where(e=>e.Id is "medcrate" or "foodbox" or "containercrate" or "rechargingstation").ToArray();
            check(rewards.Length is >=1 and <=3,"Functional environmental rewards scale from one to three points with the selected modules");
            var reachable=RelicPlanChecks.Reachable(plan);
            check(reachable.Count>0,"Test station entrance admits a three-wide eight-high actor");
            var entranceRoom=plan.Rooms.Where(r=>r.Y==plan.EntryY)
                .OrderBy(r=>Math.Max(r.X-plan.EntryX,Math.Max(0,plan.EntryX-(r.X+r.Width-1)))).First();
            int edge=plan.EntryX<plan.Width/2?0:plan.Width-1;
            int inner=edge==0?entranceRoom.X:entranceRoom.X+entranceRoom.Width-1;
            for(int x=Math.Min(edge,inner);x<=Math.Max(edge,inner);x++)
            {
                check(Enumerable.Range(plan.EntryY,8).All(y=>plan.At(x,y)==0)
                    &&plan.At(x,plan.EntryY-1)==6,
                    "Recessed doorway has eight-high cleared access and a supported landing all the way to the outer edge; seed="+seed);
            }
            check(Enumerable.Range(plan.EntryY,8).All(y=>plan.Entrance(edge,y)),
                "The final entrance-opening pass addresses the actual outside edge instead of an interior recess");
            foreach(var e in plan.Entities)
            {
                check(e.X>=0&&e.X<plan.Width&&e.Y>=0&&e.Y<plan.Height&&plan.At(e.X,e.Y)==0,
                    "Fixture sockets occupy clear cells: seed="+seed+", socket="+EntityKey(e));
                if(e.Id=="LifePodLight")
                {
                    check(e.Floor==e.Y+1 && e.Floor<plan.Height && plan.At(e.X,e.Floor)==6,
                        "Each fixed light has real ceiling support");
                    continue;
                }
                if(e.Id=="ladder")
                {
                    check(e.LadderHeight>0 && e.LadderHeight<=20,
                        "A short ladder connects the floors without an oversized central shaft");
                    continue;
                }
                check(e.Y==e.Floor+1 && e.Floor>=0 && e.X>=2 && e.X+2<plan.Width
                    && Enumerable.Range(-2,5).All(dx=>plan.At(e.X+dx,e.Floor)==6),
                    "Core and resource fixtures have five continuous floor tiles: seed="+seed+", socket="+EntityKey(e));
                check(reachable.Contains(e.Y*plan.Width+e.X),
                    "Core and resources are accessible through standing-height paths: seed="+seed+", socket="+EntityKey(e));
            }
            var changes=new List<(int Index,ushort Tile)>();
            for(int phase=0;phase<3;phase++)for(int start=0;start<plan.Tiles.Length;start+=RelicPlan.CellsPerFrame)
                plan.WriteFrame(phase,start,(x,y,tile)=>changes.Add((y*plan.Width+x,tile)));
            var copy=Enumerable.Repeat((ushort)37,plan.Tiles.Length).ToArray();
            foreach(var change in changes.AsEnumerable().Reverse())copy[change.Index]=change.Tile;
            check(changes.Count==plan.Footprint.Count && changes.Select(c=>c.Index).Distinct().Count()==changes.Count
                && plan.Footprint.All(i=>copy[i]==plan.Tiles[i])
                && Enumerable.Range(0,copy.Length).Where(i=>plan.Tiles[i]==RelicPlan.Keep).All(i=>copy[i]==37),
                "Unordered native terrain updates preserve the exact maintenance plan and untouched terrain");
            check(plan.Fits(16,16,plan.Width+32,plan.Height+32)
                && !plan.Fits(15,16,plan.Width+32,plan.Height+32)
                && !plan.Fits(16,15,plan.Width+32,plan.Height+32),
                "Manual test sites retain the native relay map-edge setback");
            var template=new RelicInteriorTemplate{Id=Guid.NewGuid().ToString("N"),Layer=3,X=100,Y=200,
                Width=plan.Width,Height=plan.Height,Seed=seed,Foreground=(ushort[])plan.Tiles.Clone(),Background=new ushort[plan.Tiles.Length]};
            foreach(var room in plan.Rooms)template.Rooms.Add(new JObject{["name"]=room.Name,["x"]=room.X,["y"]=room.Y,
                ["width"]=room.Width,["height"]=room.Height,["damaged"]=room.Damaged,["style"]="maintenance",["mirrored"]=plan.Mirrored});
            foreach(var e in plan.Entities)template.Entities.Add(new JObject{["id"]=e.Id,["x"]=e.X,["y"]=e.Y,["support"]=e.Floor,["ladderHeight"]=e.LadderHeight});
            check(RelicInteriorTemplate.TryRead(JObject.Parse(template.Pack().ToString()),out var received)
                && received.Foreground.SequenceEqual(plan.Tiles)
                && JToken.DeepEquals(template.Rooms,received.Rooms)&&JToken.DeepEquals(template.Entities,received.Entities),
                "Authoritative maintenance template preserves exact geometry, fixture placement and visual style on clients");
        }
        check(left&&right&&damaged&&functions.Contains("core")&&functions.Count>=4&&variants.Count>20,
            "Test seeds exercise mirrored layouts, optional rooms, distinct functions and damaged variants");
        check(counts.SetEquals(new[]{2,3})&&topologyShapes.Keys.ToHashSet().SetEquals(new[]{"side","lower","full"}),
            "Seeds exercise real module omission: side-wing only, lower-pod only, and complete three-room layouts");
        check(topologyShapes.Values.SelectMany(s=>s).Count()==topologyShapes.Values.SelectMany(s=>s).Distinct().Count(),
            "Different topology families have different occupied silhouettes after ignoring mirror, room names, windows and damage");
    }
    internal static string Topology(RelicPlan plan)
    {
        var core=plan.Rooms.Single(r=>r.Name=="core");
        bool side=plan.Rooms.Any(r=>r!=core&&r.Y==core.Y);
        bool lower=plan.Rooms.Any(r=>r.Y<core.Y);
        return side&&lower?"full":side?"side":lower?"lower":"core";
    }
    private static string Silhouette(RelicPlan plan)
    {
        string Mask(bool mirror)=>string.Concat(Enumerable.Range(0,plan.Tiles.Length)
            .Select(i=>plan.At(mirror?plan.Width-1-i%plan.Width:i%plan.Width,i/plan.Width)==RelicPlan.Keep?'0':'1'));
        string normal=Mask(false),mirrored=Mask(true);
        return plan.Width+"x"+plan.Height+":"+(string.CompareOrdinal(normal,mirrored)<=0?normal:mirrored);
    }
    internal static void Inspect(AssemblyDefinition assembly,Action<bool,string> check)
    {
        var facility=assembly.MainModule.Types.Single(t=>t.Name=="RelicFacility");
        var register=facility.Methods.Single(m=>m.Name=="Register");
        check(register.Body.Instructions.Any(i=>i.Operand as string=="dden-maintenance")
            && register.Body.Instructions.Any(i=>i.Operand as string=="dden-relic")
            && register.Body.Instructions.Count(i=>i.Operand is MethodReference m&&m.Name=="Maintenance"&&m.DeclaringType.Name=="RelicPlan")==1,
            "The experimental layout is attached once to a separate manual command while the old command remains registered");
        var automatic=facility.NestedTypes.Single(t=>t.Name.StartsWith("<GenerateLayer>"));
        check(!automatic.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions)
            .Any(i=>i.Operand is MethodReference m&&m.Name=="Maintenance"&&m.DeclaringType.Name=="RelicPlan"),
            "Automatic per-layer generation cannot invoke the experimental maintenance factory");
    }
    private static string EntityKey(RelicPlan.Entity e)=>e.Id+":"+e.X+":"+e.Y+":"+e.Floor+":"+e.LadderHeight;
    private static string RoomKey(RelicPlan.Room r)=>r.Name+":"+r.X+":"+r.Y+":"+r.Width+":"+r.Height+":"+r.Damaged;
}
