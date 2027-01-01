using DDEN.LoongNova;
using Newtonsoft.Json.Linq;
using System.Security.Cryptography;

internal static class RelicPlanChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var templates=JObject.Parse(File.ReadAllText("src/DDEN.LoongNova/Modules/World/Structures/relay-rooms.json"));
        var variants=new HashSet<string>();
        var functions=new HashSet<string>();
        var sizes=new HashSet<(int,int)>();
        var counts=new HashSet<int>();
        bool damaged=false,vent=false,left=false,right=false,upperEntrance=false;
        for(int seed=0;seed<512;seed++)
        {
            var plan=new RelicPlan(templates,seed);
            var same=new RelicPlan(templates,seed);
            check(plan.Width==same.Width && plan.Height==same.Height && plan.Tiles.SequenceEqual(same.Tiles)
                && plan.Entities.Select(E).SequenceEqual(same.Entities.Select(E)),
                "Seed reproduces compact terrain and entity sockets");
            variants.Add(plan.Width+":"+plan.Height+":"+Convert.ToHexString(SHA256.HashData(plan.Tiles.SelectMany(BitConverter.GetBytes).ToArray())));
            sizes.Add((plan.Width,plan.Height));counts.Add(plan.Rooms.Count);
            check(plan.Width is >=13 and <=45 && plan.Height is >=10 and <=21
                && plan.Footprint.Count<=945,"Chambers fit inside the compact footprint limit");
            check(plan.Rooms.Count is >=1 and <=6 && plan.Rooms.Count(r=>r.Name=="core")==1
                && plan.Rooms.Select(r=>r.Name).Distinct().Count()==plan.Rooms.Count,
                "Only core is mandatory; selected functional modules do not repeat");
            check(plan.Rooms.All(r=>r.Height==8 && r.Width is 11 or 13),
                "Modules use compact standing-height chambers instead of empty large halls");
            counts.Add(plan.Rooms.Count);vent|=plan.VentCount>0;left|=!plan.Mirrored;right|=plan.Mirrored;
            upperEntrance|=plan.EntryY>1;
            foreach(var r in plan.Rooms)functions.Add(r.Name);
            check(!plan.Rooms.Single(r=>r.Name=="core").Damaged,"Core is not deliberately damaged");
            check(plan.Entities.Count(e=>e.Id==RelicPlan.BeaconId)==1 && plan.Entities.Last().Id==RelicPlan.BeaconId,
                "Completion beacon is unique and last");
            check(!plan.Entities.Any(e=>e.Id==DisposableSupplyRules.Id),"Core cannot give loose disposable crates before a permission-card claim");
            var rewards=plan.Entities.Where(e=>e.Id is "medcrate" or "containercrate" or "foodbox" or "rechargingstation").ToArray();
            check(rewards.Length>=plan.Rooms.Count-1 && (plan.Rooms.Count!=1 || rewards.Length==0),
                "Optional chambers contain native resources while core-only stations await their claimed reward");
            foreach(var room in plan.Rooms.Where(r=>r.Name!="core"))
                check(rewards.Any(e=>e.Y==room.Y && e.X>=room.X && e.X<room.X+room.Width),
                    "Every optional functional chamber has at least one native resource socket");
            var reachable=Reachable(plan);
            check(reachable.Count>0,"The entrance admits a three-wide eight-high actor");
            foreach(var e in plan.Entities)
            {
                check(e.X>=0 && e.X<plan.Width && e.Y>=0 && e.Y<plan.Height && plan.At(e.X,e.Y)==0,
                    "Every entity socket lies inside clear terrain");
                if(e.Id=="ladder")continue;
                if(e.Id=="LifePodLight")
                {
                    check(e.Floor==e.Y+1 && plan.At(e.X,e.Floor)==6,"Each ceiling light has an intact support tile directly above it");
                    continue;
                }
                check(plan.At(e.X,e.Floor) is 6 or 7,"Ground-based entities have solid support");
                if(e.Id==RelicPlan.BeaconId)
                    check(e.Y==e.Floor+1 && Enumerable.Range(-2,5).All(dx=>plan.At(e.X+dx,e.Floor)==6),
                        "Relay core sits on a full supported floor slot instead of floating at wall height");
                int approachY=e.Id==RelicPlan.BeaconId?e.Floor+1:e.Y;
                check(reachable.Contains(approachY*plan.Width+e.X),
                    "All rewards and the terminal are reachable without entering a crawling-only vent; seed="+seed+", socket="+E(e));
            }
            foreach(var room in plan.Rooms.Where(r=>r.Damaged))
            {
                int roof=room.Y+room.Height;
                bool breach=Enumerable.Range(room.X,room.Width).Any(x=>plan.At(x,roof)==0
                    && (roof+1==plan.Height || plan.At(x,roof+1)==RelicPlan.Keep));
                check(breach,"Every damaged chamber exposes a real roof breach, not just a connection to another room");
                damaged|=breach;
            }
            check(plan.Fits(16,16,plan.Width+32,plan.Height+32)
                && !plan.Fits(15,16,plan.Width+32,plan.Height+32)
                && !plan.Fits(16,15,plan.Width+32,plan.Height+32)
                && !plan.Fits(17,16,plan.Width+32,plan.Height+32)
                && !plan.Fits(16,17,plan.Width+32,plan.Height+32)
                && !plan.Fits(16,16,plan.Width+31,plan.Height+31),
                "All four layer edges retain a sixteen-tile setback");
            // Together's block messages are reliable-unordered: any order must produce the template.
            var changes=new List<(int Index,ushort Tile)>();
            for(int phase=0;phase<3;phase++)
            for(int start=0;start<plan.Tiles.Length;start+=RelicPlan.CellsPerFrame)
                plan.WriteFrame(phase,start,(x,y,tile)=>changes.Add((y*plan.Width+x,tile)));
            var client=Enumerable.Repeat((ushort)37,plan.Tiles.Length).ToArray();
            foreach(var change in changes.AsEnumerable().Reverse())client[change.Index]=change.Tile;
            check(changes.Count==plan.Footprint.Count && changes.Select(c=>c.Index).Distinct().Count()==changes.Count
                && plan.Footprint.All(i=>client[i]==plan.Tiles[i])
                && Enumerable.Range(0,client.Length).Where(i=>plan.Tiles[i]==RelicPlan.Keep).All(i=>client[i]==37),
                "One final write per footprint cell produces identical client terrain and preserves omitted modules");
            var entryWrites=new List<(int X,int Y,ushort Tile)>();
            for(int start=0;start<plan.Tiles.Length;start+=RelicPlan.CellsPerFrame)
                plan.WriteFrame(2,start,(x,y,tile)=>entryWrites.Add((x,y,tile)));
            check(entryWrites.Count==8 && entryWrites.All(p=>p.Tile==0 && plan.Entrance(p.X,p.Y))
                && entryWrites.Any(p=>p.Y==plan.EntryY),"Final entrance pass follows the chosen edge chamber, including upper-row entrances");
        }
        check(counts.SetEquals(new[]{1,2,3,4,5,6}) && damaged && vent && left && right && upperEntrance
            && functions.Count==6 && variants.Count>400 && sizes.Count>5,
            "Seeds vary physical layouts, room count, bounds, entrances, breaches and optional maintenance links");
        var sample=new RelicPlan(templates,17);
        foreach(var (x,y) in new[]{(1,1),(999,1),(1,599),(999,599),(500,300)})
        {
            var sites=RelicSites.Candidates(sample,x,y,1000,600);
            check(sites.All(s=>sample.Fits(s.X,s.Y,1000,600))
                && sites.Select(s=>(s.X,s.Y)).Distinct().Count()==sites.Count
                && sites.Select(s=>s.Distance).SequenceEqual(sites.Select(s=>s.Distance).OrderBy(d=>d)),
                "Site candidates stay in layer bounds and search nearest-first without repetition");
        }
        var candidates=RelicSites.Candidates(sample,500,300,1000,600);
        check(candidates.Count>500 && candidates.Any(s=>s.Distance>128*128),
            "Search can escape old overlapping near-player candidates");
        check(!RelicSites.IsWorldInstance(false,false) && !RelicSites.IsWorldInstance(true,true)
            && RelicSites.IsWorldInstance(true,false),"Prefab scenes/templates are excluded while real sleeping layer entities remain eligible");
    }
    internal static HashSet<int> Reachable(RelicPlan plan)
    {
        bool Clear(int x,int y)
        {
            if(x<1||x>=plan.Width-1||y<0||y+8>plan.Height)return false;
            for(int dx=-1;dx<=1;dx++)for(int dy=0;dy<8;dy++)if(plan.At(x+dx,y+dy)!=0)return false;
            return true;
        }
        var found=new HashSet<int>();var queue=new Queue<(int X,int Y)>();
        if(Clear(plan.EntryX,plan.EntryY))
        {found.Add(plan.EntryY*plan.Width+plan.EntryX);queue.Enqueue((plan.EntryX,plan.EntryY));}
        while(queue.Count>0)
        {
            var p=queue.Dequeue();
            foreach(var (dx,dy) in new[]{(-1,0),(1,0),(0,1),(0,-1)})
            {
                int x=p.X+dx,y=p.Y+dy;
                if(Clear(x,y)&&found.Add(y*plan.Width+x))queue.Enqueue((x,y));
            }
        }
        return found;
    }
    private static string E(RelicPlan.Entity e)=>e.Id+":"+e.X+":"+e.Y+":"+e.Floor+":"+e.LadderHeight;
}
