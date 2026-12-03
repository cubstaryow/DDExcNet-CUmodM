using DDEN.LoongNova;
using Newtonsoft.Json.Linq;
using Mono.Cecil;
using System.Security.Cryptography;

internal static class MaintenancePlanChecks
{
    internal static void Run(Action<bool,string> check,bool continueAfterErrors=false)
    {
        var variants=new HashSet<string>();var functions=new HashSet<string>();
        var topologies=new HashSet<string>();var silhouettes=new HashSet<string>();var dimensions=new HashSet<(int,int)>();
        var counts=new HashSet<int>();bool left=false,right=false,damaged=false;
        for(int seed=0;seed<512;seed++)
        {
            try
            {
            var plan=RelicPlan.Maintenance(seed);var same=RelicPlan.Maintenance(seed);
            check(plan.IsMaintenance && plan.Width>=3&&plan.Width<=RelicInteriorTemplate.MaximumWidth
                &&plan.Height>=10&&plan.Height<=RelicInteriorTemplate.MaximumHeight,
                "Manual maintenance station stays inside the bounded manifest footprint; seed="+seed);
            var rowSpans=Enumerable.Range(0,plan.Height).Select(y=>Enumerable.Range(0,plan.Width).Count(x=>plan.At(x,y)!=RelicPlan.Keep));
            var columnSpans=Enumerable.Range(0,plan.Width).Select(x=>Enumerable.Range(0,plan.Height).Count(y=>plan.At(x,y)!=RelicPlan.Keep));
            check(rowSpans.Distinct().Count()>=4&&columnSpans.Distinct().Count()>=4,
                "The full facility silhouette varies horizontally and vertically instead of filling one rectangular outline; seed="+seed);
            check(plan.Width==same.Width && plan.Height==same.Height && plan.Mirrored==same.Mirrored
                && plan.EntryX==same.EntryX && plan.EntryY==same.EntryY && plan.Tiles.SequenceEqual(same.Tiles)
                && plan.Entities.Select(EntityKey).SequenceEqual(same.Entities.Select(EntityKey))
                && plan.Rooms.Select(RoomKey).SequenceEqual(same.Rooms.Select(RoomKey)),
                "Identical maintenance seeds reproduce geometry, room functions, entrance and all entity sockets");
            variants.Add(Convert.ToHexString(SHA256.HashData(plan.Tiles.SelectMany(BitConverter.GetBytes).ToArray()))
                +string.Join("|",plan.Rooms.Select(RoomKey)));
            counts.Add(plan.Rooms.Count);left|=!plan.Mirrored;right|=plan.Mirrored;
            topologies.Add(Topology(plan));silhouettes.Add(Silhouette(plan));dimensions.Add((plan.Width,plan.Height));
            check(Enumerable.Range(0,plan.Width).Any(x=>plan.At(x,0)!=RelicPlan.Keep)
                &&Enumerable.Range(0,plan.Width).Any(x=>plan.At(x,plan.Height-1)!=RelicPlan.Keep)
                &&Enumerable.Range(0,plan.Height).Any(y=>plan.At(0,y)!=RelicPlan.Keep)
                &&Enumerable.Range(0,plan.Height).Any(y=>plan.At(plan.Width-1,y)!=RelicPlan.Keep),
                "Omitted modules leave no all-Keep border in the final cropped footprint");
            foreach(var room in plan.Rooms){functions.Add(room.Name);damaged|=room.Damaged;}
            check(plan.Rooms.Count is >=6 and <=15 && plan.Rooms.Count(r=>r.Name=="core")==1
                && plan.Rooms.All(r=>r.Height>=8) && !plan.Rooms.Single(r=>r.Name=="core").Damaged,
                "A protected standing-height core anchors six to fifteen real functional chambers");
            var links=plan.MaintenanceConnections;
            var degrees=new int[plan.Rooms.Count];var connected=new HashSet<int>{0};
            bool validLinks=links.All(e=>e.A>=0&&e.B>=0&&e.A<plan.Rooms.Count&&e.B<plan.Rooms.Count&&e.A!=e.B);
            if(validLinks)
            {
                foreach(var connection in links){degrees[connection.A]++;degrees[connection.B]++;}
                bool more=true;
                while(more){more=false;foreach(var connection in links)
                    if(connected.Contains(connection.A)||connected.Contains(connection.B)){more|=connected.Add(connection.A);more|=connected.Add(connection.B);}}
            }
            check(validLinks&&connected.Count==plan.Rooms.Count&&degrees.All(d=>d<=4)&&degrees.Any(d=>d>=3)
                &&links.Select(e=>Math.Min(e.A,e.B)*32+Math.Max(e.A,e.B)).Distinct().Count()==links.Count
                &&plan.MaintenanceModuleCount==plan.Rooms.Count&&plan.MaintenanceLoopCount==links.Count-plan.Rooms.Count+1&&plan.MaintenanceLoopCount>=1,
                "The random module graph has real branches and a connected loop without duplicate or invalid connections; seed="+seed);
            check(plan.Entities.Count(e=>e.Id==RelicPlan.BeaconId)==1 && plan.Entities.Last().Id==RelicPlan.BeaconId,
                "Core is placed only once and after the rest of the test station");
            check(plan.Entities.All(e=>e.Id is "ladder" or "LifePodLight" or "medcrate" or "foodbox"
                or "containercrate" or "rechargingstation" || e.Id==RelicPlan.BeaconId),
                "Environment uses existing utility fixtures and native rewards without a second core-reward payout");
            var rewards=plan.Entities.Where(e=>e.Id is "medcrate" or "foodbox" or "containercrate" or "rechargingstation").ToArray();
            check(rewards.Length is >=8 and <=22,"Native environmental resources stay within the eight-to-twenty-two point budget");
            check(plan.Entities.Count(e=>e.Id=="LifePodLight")<=15 && plan.Entities.Count<=RelicInteriorTemplate.MaximumEntities,
                "Lights and entities stay inside a fixed per-facility budget");
            foreach(var room in plan.Rooms)
            {
                int supplies=rewards.Count(e=>e.X>=room.X&&e.X<room.X+room.Width&&e.Y>=room.Y&&e.Y<room.Y+room.Height);
                check(room.Name=="core"?supplies==0:supplies is >=1 and <=2,
                    "Supplies are distributed among functional rooms while the core remains reserved for redemption: seed="+seed+", room="+RoomKey(room));
            }
            check(plan.Footprint.Count<plan.Tiles.Length,
                "Missing modules and staggered corridors retain native terrain inside the outer bounding rectangle; seed="+seed);
            var reachable=RelicPlanChecks.Reachable(plan);
            check(reachable.Count>0,"Test station entrance admits a three-wide eight-high actor");
            var walking=MovementReachable(plan,reachable);
            foreach(var room in plan.Rooms)
            {
                check(reachable.Contains(room.Y*plan.Width+room.X+room.Width/2),
                    "Every chamber has a three-wide eight-high route: seed="+seed+", room="+RoomKey(room));
                check(walking.Contains(room.Y*plan.Width+room.X+room.Width/2),
                    "Every chamber is reachable by supported walking, installed ladders or a one-tile step, without flying up empty shafts: seed="+seed+", room="+RoomKey(room));
            }
            CheckRewardObstacles(plan,reachable,check);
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
                    check(e.LadderHeight>0 && e.LadderHeight<=40,
                        "Each individual ladder remains bounded rather than spanning the whole facility");
                    continue;
                }
                check(e.Y==e.Floor+1 && e.Floor>=0 && e.X>=2 && e.X+2<plan.Width
                    && Enumerable.Range(-2,5).All(dx=>plan.At(e.X+dx,e.Floor)==6),
                    "Core and resource fixtures have five continuous floor tiles: seed="+seed+", socket="+EntityKey(e));
                check(reachable.Contains(e.Y*plan.Width+e.X),
                    "Core and resources are accessible through standing-height paths: seed="+seed+", socket="+EntityKey(e));
                check(walking.Contains(e.Y*plan.Width+e.X),
                    "Core and resources have walking/climbing access using the installed ladder spans: seed="+seed+", socket="+EntityKey(e));
            }
            var changes=new List<(int Index,ushort Tile)>();bool framesBounded=true;int nonemptyFrames=0;
            for(int phase=0;phase<3;phase++)for(int start=0;start<plan.Tiles.Length;start+=RelicPlan.CellsPerFrame)
            {
                int before=changes.Count;
                plan.WriteFrame(phase,start,(x,y,tile)=>changes.Add((y*plan.Width+x,tile)));
                int count=changes.Count-before;framesBounded&=count<=RelicPlan.CellsPerFrame;
                if(count>0)nonemptyFrames++;
            }
            check(framesBounded&&RelicPlan.CellsPerFrame<=96
                &&nonemptyFrames<=3*((RelicInteriorTemplate.MaximumWidth*RelicInteriorTemplate.MaximumHeight+95)/96),
                "Even the largest manual layout retains bounded terrain batches rather than a one-frame placement burst");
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
            var packet=template.Pack().ToString(Newtonsoft.Json.Formatting.None);
            check(System.Text.Encoding.UTF8.GetByteCount(packet)<=96*1024,
                "The complete facility manifest remains below a 96KiB serialization budget");
            check(RelicInteriorTemplate.TryRead(JObject.Parse(packet),out var received)
                && received.Foreground.SequenceEqual(plan.Tiles)
                && JToken.DeepEquals(template.Rooms,received.Rooms)&&JToken.DeepEquals(template.Entities,received.Entities),
                "Authoritative maintenance template preserves exact geometry, fixture placement and visual style on clients");
            }
            catch(Exception error) when(continueAfterErrors&&error is not OutOfMemoryException)
            {
                check(false,"Layout check exception: seed="+seed+", "+error.GetType().Name+": "+error.Message);
            }
        }
        check(left&&right&&damaged&&functions.Contains("core")&&functions.Count>=4&&variants.Count>20,
            "Test seeds exercise mirrored layouts, optional rooms, distinct functions and damaged variants");
        check(counts.SetEquals(Enumerable.Range(6,10))&&topologies.Count>=64&&silhouettes.Count>=64&&dimensions.Count>=8,
            "Seeds change real module count and horizontal/vertical geometry, not merely room names or a few fixed mirrored skeletons");
    }
    private sealed record RewardObstacle(RelicPlan.Entity Entity,int Width,int Height);
    private static void CheckRewardObstacles(RelicPlan plan,HashSet<int> clear,Action<bool,string> check)
    {
        // Food crates round upward to 2x2. This is a conservative offline clearance model,
        // not a substitute for the game's character controller or exact sprite colliders.
        var boxes=plan.Entities.Where(e=>e.Id is "medcrate" or "containercrate" or "foodbox")
            .Select(e=>new RewardObstacle(e,e.Id=="medcrate"?4:e.Id=="containercrate"?3:2,e.Id=="medcrate"?4:e.Id=="containercrate"?3:2)).ToList();
        var walking=MovementReachable(plan,clear,boxes,out var returning);
        foreach(var room in plan.Rooms)
            check(Enumerable.Range(room.Y,room.Height-7).Any(y=>Enumerable.Range(room.X+1,room.Width-2)
                .Any(x=>walking.Contains(y*plan.Width+x))),
                "Native reward colliders do not prevent entry to any functional room before opening boxes: seed="+plan.Seed+", room="+RoomKey(room));
        foreach(var room in plan.Rooms)
            check(Enumerable.Range(room.Y,room.Height-7).Any(y=>Enumerable.Range(room.X+1,room.Width-2)
                .Any(x=>returning.Contains(y*plan.Width+x))),
                "Every room has a usable route back to the entrance, without a one-way fall behind reward boxes: seed="+plan.Seed+", room="+RoomKey(room));
        bool CanApproach(RelicPlan.Entity fixture)=>Enumerable.Range(-3,7)
            .Any(dx=>walking.Contains(fixture.Y*plan.Width+fixture.X+dx));
        foreach(var fixture in plan.Entities.Where(e=>e.Id==RelicPlan.BeaconId))
        {
            check(CanApproach(fixture),
                "Reward boxes leave an open approach to the core before any boxes are opened: seed="+plan.Seed+", fixture="+EntityKey(fixture));
            check(Enumerable.Range(-3,7).Any(dx=>returning.Contains(fixture.Y*plan.Width+fixture.X+dx)),
                "The core can be approached and left again with boxes intact: seed="+plan.Seed);
        }
        bool Near(RewardObstacle box,int foot)
        {
            int x=foot%plan.Width,y=foot/plan.Width;
            return y>=box.Entity.Y-1&&y<=box.Entity.Y+box.Height+1
                &&Math.Abs(x-box.Entity.X)<=(3+box.Width)/2f+1;
        }
        while(boxes.Count>0)
        {
            var opened=boxes.Where(box=>walking.Any(foot=>Near(box,foot))).ToArray();
            if(opened.Length==0)break;
            foreach(var box in opened)boxes.Remove(box);
            walking=MovementReachable(plan,clear,boxes);
        }
        check(boxes.Count==0,
            "Every reward box can be approached from free space, allowing front boxes to be opened before rear boxes: seed="+plan.Seed
            +", inaccessible="+string.Join(";",boxes.Select(b=>EntityKey(b.Entity))));
        foreach(var fixture in plan.Entities.Where(e=>e.Id=="rechargingstation"))
            check(CanApproach(fixture),
                "A terminal charging station can be approached after any reachable supply boxes in front of it are opened: seed="+plan.Seed+", fixture="+EntityKey(fixture));
    }
    private static HashSet<int> MovementReachable(RelicPlan plan,HashSet<int> clear,IReadOnlyList<RewardObstacle> obstacles=null)
        =>MovementReachable(plan,clear,obstacles,out _);
    private static HashSet<int> MovementReachable(RelicPlan plan,HashSet<int> clear,IReadOnlyList<RewardObstacle> obstacles,out HashSet<int> returning)
    {
        obstacles??=Array.Empty<RewardObstacle>();
        var ladders=plan.Entities.Where(e=>e.Id=="ladder").ToArray();
        bool OnLadder(int x,int y)=>ladders.Any(e=>Math.Abs(e.X-x)<=1&&y>=e.Y-e.LadderHeight/2-1&&y<=e.Y+e.LadderHeight/2+1);
        bool Supported(int x,int y)=>OnLadder(x,y)||y>0&&Enumerable.Range(-1,3)
            .Any(dx=>x+dx>=0&&x+dx<plan.Width&&plan.At(x+dx,y-1) is 6 or 7)
            ||obstacles.Any(box=>y==box.Entity.Y+box.Height&&Math.Abs(x-box.Entity.X)<(3+box.Width)/2f);
        bool Clear(int x,int y)=>x>=0&&x<plan.Width&&y>=0&&y<plan.Height&&clear.Contains(y*plan.Width+x)
            &&obstacles.All(box=>Math.Abs(x-box.Entity.X)>=(3+box.Width)/2f||y>=box.Entity.Y+box.Height||y+8<=box.Entity.Y);
        var found=new HashSet<int>();var queue=new Queue<(int X,int Y)>();var predecessors=new Dictionary<int,List<int>>();
        void Visit(int x,int y,int from)
        {
            if(!Clear(x,y))return;
            int target=y*plan.Width+x;
            if(from>=0)
            {
                if(!predecessors.TryGetValue(target,out var parents))predecessors[target]=parents=new List<int>();
                parents.Add(from);
            }
            if(found.Add(target))queue.Enqueue((x,y));
        }
        Visit(plan.EntryX,plan.EntryY,-1);
        while(queue.TryDequeue(out var p))
        {
            int from=p.Y*plan.Width+p.X;
            Visit(p.X,p.Y-1,from); // Falling cannot supply upward progress.
            if(OnLadder(p.X,p.Y)&&OnLadder(p.X,p.Y+1))Visit(p.X,p.Y+1,from);
            foreach(int dx in new[]{-1,1})
            {
                if(Supported(p.X,p.Y)||Supported(p.X+dx,p.Y))Visit(p.X+dx,p.Y,from);
                if(Supported(p.X,p.Y)&&Clear(p.X,p.Y+1)&&Supported(p.X+dx,p.Y+1))Visit(p.X+dx,p.Y+1,from);
            }
        }
        returning=new HashSet<int>();var back=new Queue<int>();int entry=plan.EntryY*plan.Width+plan.EntryX;
        if(found.Contains(entry)){returning.Add(entry);back.Enqueue(entry);}
        while(back.TryDequeue(out int current))if(predecessors.TryGetValue(current,out var parents))
            foreach(int previous in parents)if(returning.Add(previous))back.Enqueue(previous);
        return found;
    }
    internal static void Diagnose(int seed)
    {
        var plan=RelicPlan.Maintenance(seed);var air=RelicPlanChecks.Reachable(plan);var walking=MovementReachable(plan,air);
        Console.WriteLine($"seed={seed} size={plan.Width}x{plan.Height} entry={plan.EntryX},{plan.EntryY} mirrored={plan.Mirrored}");
        CheckRewardObstacles(plan,air,(valid,message)=>{if(!valid)Console.WriteLine("FAILED BOX MODEL: "+message);});
        foreach(var room in plan.Rooms)Console.WriteLine("Room "+RoomKey(room)+" walk="+walking.Contains(room.Y*plan.Width+room.X+room.Width/2));
        foreach(var fixture in plan.Entities.Where(e=>e.Id!="ladder"&&e.Id!="LifePodLight"))Console.WriteLine("Fixture "+EntityKey(fixture));
        foreach(var ladder in plan.Entities.Where(e=>e.Id=="ladder"))Console.WriteLine("Ladder "+EntityKey(ladder)+" span="+(ladder.Y-ladder.LadderHeight/2)+".."+(ladder.Y+ladder.LadderHeight/2));
        foreach(var room in plan.Rooms.Where(r=>!walking.Contains(r.Y*plan.Width+r.X+r.Width/2)))
        {
            int target=room.Y*plan.Width+room.X+room.Width/2,start=plan.EntryY*plan.Width+plan.EntryX;
            var parent=new Dictionary<int,int>{{start,-1}};var queue=new Queue<int>();queue.Enqueue(start);
            while(queue.TryDequeue(out int current)&&!parent.ContainsKey(target))
                foreach(int next in new[]{current-1,current+1,current-plan.Width,current+plan.Width})
                    if(air.Contains(next)&&parent.TryAdd(next,current))queue.Enqueue(next);
            if(!parent.ContainsKey(target))continue;
            var path=new List<int>();for(int i=target;i>=0;i=parent[i])path.Add(i);path.Reverse();
            int gap=path.FindIndex(i=>!walking.Contains(i));
            Console.WriteLine("First unsupported transition on an air-only path to "+RoomKey(room)+": "+string.Join(" -> ",path.Skip(Math.Max(0,gap-4)).Take(10).Select(i=>$"({i%plan.Width},{i/plan.Width},{(walking.Contains(i)?"walk":"air")})")));
        }
        Console.WriteLine("#=solid .=air w=reachable standing feet L=ladder center E=entry; column digits repeat every ten");
        Console.WriteLine("    "+string.Concat(Enumerable.Range(0,plan.Width).Select(i=>(char)('0'+i%10))));
        for(int y=plan.Height-1;y>=0;y--)
        {
            var row=new char[plan.Width];
            for(int x=0;x<plan.Width;x++)row[x]=plan.At(x,y) switch{6=>'#',7=>'=',RelicPlan.Keep=>' ',_=>walking.Contains(y*plan.Width+x)?'w':'.'};
            foreach(var ladder in plan.Entities.Where(e=>e.Id=="ladder"&&e.Y==y))row[ladder.X]='L';
            if(y==plan.EntryY)row[plan.EntryX]='E';
            Console.WriteLine(y.ToString("D3")+" "+new string(row));
        }
    }
    internal static string Topology(RelicPlan plan)
    {
        string Positions(bool mirror)
        {
            var rooms=plan.Rooms.Select(r=>(X:mirror?plan.Width-r.X-r.Width:r.X,r.Y,r.Width,r.Height)).ToArray();
            int minX=rooms.Min(r=>r.X),minY=rooms.Min(r=>r.Y);
            var order=Enumerable.Range(0,rooms.Length).OrderBy(i=>rooms[i].Y).ThenBy(i=>rooms[i].X).ToArray();
            var rank=new int[rooms.Length];for(int i=0;i<order.Length;i++)rank[order[i]]=i;
            string nodes=string.Join("|",order.Select(i=>{var r=rooms[i];return $"{r.X-minX},{r.Y-minY},{r.Width},{r.Height}";}));
            string edges=string.Join("|",plan.MaintenanceConnections.Select(e=>(A:Math.Min(rank[e.A],rank[e.B]),B:Math.Max(rank[e.A],rank[e.B])))
                .OrderBy(e=>e.A).ThenBy(e=>e.B).Select(e=>e.A+","+e.B));
            return nodes+"/"+edges;
        }
        string normal=Positions(false),mirrored=Positions(true);
        return string.CompareOrdinal(normal,mirrored)<=0?normal:mirrored;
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
