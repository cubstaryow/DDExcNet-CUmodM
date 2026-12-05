using DDEN.LoongNova;
using Newtonsoft.Json.Linq;
using Mono.Cecil;
using System.Security.Cryptography;

internal static class MaintenancePlanChecks
{
    private const int ActorWidth=3,StandingHeight=8,CrouchingHeight=6;
    internal static void Run(Action<bool,string> check,bool continueAfterErrors=false)
    {
        var variants=new HashSet<string>();var functions=new HashSet<string>();
        var topologies=new HashSet<string>();var silhouettes=new HashSet<string>();var dimensions=new HashSet<(int,int)>();
        var counts=new HashSet<int>();bool left=false,right=false,damaged=false;
        var chamberBoxCounts=new Dictionary<string,HashSet<int>>();
        for(int seed=0;seed<512;seed++)
        {
            try
            {
            var plan=RelicPlan.Maintenance(seed);var same=RelicPlan.Maintenance(seed);
            check(plan.IsMaintenance && plan.Width>=3&&plan.Width<=RelicInteriorTemplate.MaximumWidth
                &&plan.Height>=10&&plan.Height<=RelicInteriorTemplate.MaximumHeight,
                "Maintenance station stays inside the bounded manifest footprint; seed="+seed);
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
                && plan.Rooms.Count(r=>r.Name=="rest")==1
                && plan.Rooms.All(r=>r.Height>=8) && !plan.Rooms.Single(r=>r.Name=="core").Damaged,
                "A protected standing-height core and exactly one rubber rest chamber anchor six to fifteen real functional chambers");
            CheckSpines(plan,check);
            check(plan.Entities.Count(e=>e.Id==RelicPlan.BeaconId)==1 && plan.Entities.Last().Id==RelicPlan.BeaconId,
                "Core is placed only once and after the rest of the test station");
            check(plan.Entities.All(e=>e.Id is "ladder" or "LifePodLight" or "medcrate" or "foodbox"
                or "containercrate" or "rechargingstation" or "dropcapsule" or "lifepodchest"
                or "trader1" or "trader2" or "trader3" || e.Id==RelicPlan.BeaconId),
                "Environment uses existing utility fixtures and native rewards without a second core-reward payout");
            var rewards=plan.Entities.Where(e=>IsBox(e.Id)).ToArray();
            check(plan.Entities.Count(e=>e.Id=="rechargingstation")<=1,
                "A whole facility contains at most one charging station; seed="+seed);
            check(plan.Entities.Count(e=>e.Id=="LifePodLight")<=plan.Rooms.Count+2 && plan.Entities.Count<=RelicInteriorTemplate.MaximumEntities,
                "Lights and entities stay inside a fixed per-facility budget");
            foreach(var room in plan.Rooms)
            {
                var roomEntities=plan.Entities.Where(e=>InsideRoom(room,e.X,e.Y)).ToArray();
                int supplies=roomEntities.Count(e=>IsBox(e.Id));
                foreach(string id in new[]{"medcrate","containercrate","foodbox","lifepodchest"})
                {
                    int amount=roomEntities.Count(e=>e.Id==id);
                    if(amount==0)continue;
                    if(!chamberBoxCounts.TryGetValue(id,out var observed))chamberBoxCounts[id]=observed=new HashSet<int>();
                    observed.Add(amount);
                }
                bool contents=room.Name switch
                {
                    "core"=>supplies==0,
                    "ore"=>supplies==0&&OreCount(plan,room,34)==9&&OreCount(plan,room,3)>=49&&OreCount(plan,room,35)>0
                        &&Enumerable.Range(room.Y,room.Height-6).Any(y=>Enumerable.Range(room.X,room.Width-6)
                            .Any(x=>Enumerable.Range(y,7).All(yy=>Enumerable.Range(x,7).All(xx=>plan.At(xx,yy)==3)))),
                    "capsule"=>roomEntities.Count(e=>e.Id=="dropcapsule")==2&&room.Height==9,
                    "trader"=>roomEntities.Count(e=>IsTrader(e.Id)) is >=1 and <=2,
                    "airdrop"=>roomEntities.Count(e=>e.Id=="lifepodchest") is >=3 and <=4,
                    "rest"=>supplies==0&&RestDeck(plan,room),
                    _=>supplies is >=3 and <=6
                };
                check(contents,"Each functional chamber contains the appropriate native rewards rather than a fixed box count: seed="+seed+", room="+RoomKey(room));
            }
            check(plan.Rooms.Count(r=>r.Name=="trader")<=2,"A facility has at most two native merchant chambers; seed="+seed);
            check(plan.Footprint.Count<plan.Tiles.Length,
                "Missing modules and staggered corridors retain native terrain inside the outer bounding rectangle; seed="+seed);
            var reachable=TerrainReachable(plan);
            check(reachable.Count>0,"Test station entrance admits a three-wide actor crouching to six tiles");
            var walking=MovementReachable(plan,reachable);
            foreach(var room in plan.Rooms)
            {
                check(Enumerable.Range(room.X+1,room.Width-2).Any(x=>reachable.Contains(room.Y*plan.Width+x)
                    &&TerrainClear(plan,x,room.Y,StandingHeight)),
                    "Every chamber has a three-wide crouching entry and eight-high standing space inside: seed="+seed+", room="+RoomKey(room));
                check(Enumerable.Range(room.X+1,room.Width-2).Any(x=>walking.Contains(room.Y*plan.Width+x)),
                    "Every chamber is reachable by supported walking, installed ladders or a one-tile step, without flying up empty shafts: seed="+seed+", room="+RoomKey(room));
            }
            CheckRewardObstacles(plan,reachable,check);
            CheckExteriorDoors(plan,check);
            foreach(var e in plan.Entities)
            {
                check(e.X>=0&&e.X<plan.Width&&e.Y>=0&&e.Y<plan.Height&&plan.At(e.X,e.Y)==0,
                    "Fixture sockets occupy clear cells: seed="+seed+", socket="+EntityKey(e));
                if(e.Id=="LifePodLight")
                {
                    check(e.Floor==e.Y+1 && e.Floor<plan.Height && plan.At(e.X,e.Floor) is 6 or RelicPlan.Rubber,
                        "Each fixed light has real ceiling support");
                    continue;
                }
                if(e.Id=="ladder")
                {
                    check(e.LadderHeight>0 && e.LadderHeight<=23,
                        "Each individual ladder remains bounded rather than spanning the whole facility");
                    continue;
                }
                check(e.Y==e.Floor+1 && e.Floor>=0 && e.X>=2 && e.X+2<plan.Width
                    && Enumerable.Range(-2,5).All(dx=>plan.At(e.X+dx,e.Floor)==6),
                    "Core and resource fixtures have five continuous floor tiles: seed="+seed+", socket="+EntityKey(e));
                check(reachable.Contains(e.Y*plan.Width+e.X),
                    "Core and resources are accessible through crouching doorways and standing-height rooms: seed="+seed+", socket="+EntityKey(e));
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
            var template=new RelicInteriorTemplate{Id=Guid.NewGuid().ToString("N"),IsMaintenance=true,Layer=3,X=100,Y=200,
                Width=plan.Width,Height=plan.Height,Seed=seed,Foreground=(ushort[])plan.Tiles.Clone(),Background=new ushort[plan.Tiles.Length]};
            foreach(var room in plan.Rooms)template.Rooms.Add(new JObject{["name"]=room.Name,["x"]=room.X,["y"]=room.Y,
                ["width"]=room.Width,["height"]=room.Height,["damaged"]=room.Damaged,["style"]="maintenance",["mirrored"]=plan.Mirrored});
            foreach(var e in plan.Entities)template.Entities.Add(new JObject{["id"]=e.Id,["x"]=e.X,["y"]=e.Y,["support"]=e.Floor,["ladderHeight"]=e.LadderHeight,["elevation"]=e.Elevation,["rotation"]=e.Rotation});
            var packet=template.Pack().ToString(Newtonsoft.Json.Formatting.None);
            check(System.Text.Encoding.UTF8.GetByteCount(packet)<=96*1024,
                "The complete facility manifest remains below a 96KiB serialization budget");
            check(RelicInteriorTemplate.TryRead(JObject.Parse(packet),out var received)
                && received.IsMaintenance && received.Foreground.SequenceEqual(plan.Tiles)
                && JToken.DeepEquals(template.Rooms,received.Rooms)
                &&JToken.DeepEquals(JArray.Parse(template.Entities.ToString()),received.Entities)
                &&plan.Entities.Select(e=>e.Elevation).SequenceEqual(received.Entities.Select(e=>e.Value<float>("elevation")))
                &&plan.Entities.Select(e=>e.Rotation).SequenceEqual(received.Entities.Select(e=>e.Value<float>("rotation"))),
                "Authoritative maintenance template preserves exact geometry, fixture placement and visual style on clients; seed="+seed);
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
        check(new[]{"medcrate","containercrate","foodbox"}.All(id=>chamberBoxCounts.TryGetValue(id,out var observed)
                &&observed.SetEquals(new[]{3,4,5,6}))
            &&chamberBoxCounts.TryGetValue("lifepodchest",out var podAmounts)&&podAmounts.SetEquals(new[]{3,4}),
            "Seeded loot amounts exercise both endpoints and every intermediate count in each requested chamber range");
    }
    private static void CheckSpines(RelicPlan plan,Action<bool,string> check)
    {
        int shaft=plan.MaintenanceShaftX,bottom=plan.MaintenanceShaftBottom,top=plan.MaintenanceShaftTop;
        int hallY=plan.MaintenanceHallY,hallHeight=plan.MaintenanceHallHeight;
        bool bounds=shaft>=2&&shaft<plan.Width-2&&bottom>=1&&top<plan.Height-1&&bottom<top
            &&plan.MaintenanceHallLeft>=0&&plan.MaintenanceHallRight<plan.Width
            &&plan.MaintenanceHallLeft<shaft&&plan.MaintenanceHallRight>shaft
            &&hallY>=bottom&&hallY+hallHeight-1<=top&&hallHeight>=8;
        check(bounds,"The plan declares one bounded horizontal hall intersecting one vertical shaft; seed="+plan.Seed);
        if(!bounds)return;
        check(Enumerable.Range(bottom,top-bottom+1).All(y=>Enumerable.Range(shaft-1,3).All(x=>plan.At(x,y)==0)),
            "The only shaft retains three uninterrupted clear columns through every stacked floor; seed="+plan.Seed);
        check(Enumerable.Range(hallY,hallHeight).All(y=>Enumerable.Range(plan.MaintenanceHallLeft,
                plan.MaintenanceHallRight-plan.MaintenanceHallLeft+1).All(x=>plan.At(x,y)==0)),
            "The horizontal main hall remains one clear continuous passage; seed="+plan.Seed);
        var ladders=plan.Entities.Where(e=>e.Id=="ladder").ToArray();
        check(ladders.Length>0&&ladders.All(e=>e.X==shaft
                &&e.Y-e.LadderHeight/2>=bottom-0.5f&&e.Y+e.LadderHeight/2<=top+0.5f)
            &&Enumerable.Range(bottom,plan.Rooms.Max(r=>r.Y)-bottom+1).All(y=>ladders.Any(e=>y>=e.Y-e.LadderHeight/2&&y<=e.Y+e.LadderHeight/2)),
            "All ladder segments form a single continuous column strictly inside the useful shaft; seed="+plan.Seed);
        check(ladders.All(e=>plan.Rooms.All(r=>e.X<r.X||e.X>=r.X+r.Width))
            &&plan.Rooms.All(r=>r.X+r.Width<=shaft-1||r.X>=shaft+2),
            "There are no room, doorway or crate-crossing ladders outside the single shaft; seed="+plan.Seed);
        var doors=plan.MaintenanceDoors;
        check(doors.Count==plan.Rooms.Count&&doors.Select(d=>d.RoomIndex).OrderBy(i=>i)
                .SequenceEqual(Enumerable.Range(0,plan.Rooms.Count)),
            "Every functional room owns exactly one shaft-side entrance; seed="+plan.Seed);
        check(doors.All(d=>d.RoomIndex>=0&&d.RoomIndex<plan.Rooms.Count&&d.Y==plan.Rooms[d.RoomIndex].Y
                &&d.X>=plan.Rooms[d.RoomIndex].X&&d.X<plan.Rooms[d.RoomIndex].X+plan.Rooms[d.RoomIndex].Width)
            &&bottom==doors.Min(d=>d.Y)&&top==plan.Rooms.Max(r=>r.Y+r.Height)-1,
            "The shaft starts and ends at occupied room levels instead of leaving unused blind extensions; seed="+plan.Seed);
        check(plan.MaintenanceDoorHeight==CrouchingHeight&&doors.All(d=>
            Enumerable.Range(d.Y,CrouchingHeight).All(y=>plan.At(shaft+(d.X<shaft?-2:2),y)==0)
            &&Enumerable.Range(d.Y+CrouchingHeight,3).All(y=>plan.At(shaft+(d.X<shaft?-2:2),y)==6)),
            "Every chamber doorway has exactly six clear tiles below a solid three-tile lintel; seed="+plan.Seed);
        var leftRooms=plan.Rooms.Where(r=>r.X<shaft).ToArray();
        var rightRooms=plan.Rooms.Where(r=>r.X>shaft).ToArray();
        check(leftRooms.Select(r=>(r.X,r.Width)).Distinct().Count()==1
            &&rightRooms.Select(r=>(r.X,r.Width)).Distinct().Count()==1,
            "Each wing has one uniform room width and one uninterrupted outer facade; seed="+plan.Seed);
        var rows=plan.Rooms.GroupBy(r=>r.Y).OrderBy(g=>g.Key).ToArray();
        check(rows.Take(rows.Length-1).All(g=>g.Count()==2)&&rows.Last().Count()==(plan.Rooms.Count%2==0?2:1),
            "Only the top floor may omit one chamber; lower floors never leave gaps in the tower; seed="+plan.Seed);
    }
    private static void CheckExteriorDoors(RelicPlan plan,Action<bool,string> check)
    {
        int y=plan.MaintenanceHallY,left=plan.MaintenanceEntranceLeft,right=plan.MaintenanceEntranceRight;
        check(left==0&&right==plan.Width-1&&left+3==plan.MaintenanceHallLeft
            &&right-3==plan.MaintenanceHallRight&&plan.EntryY==y
            &&(plan.EntryX==left+1||plan.EntryX==right-1),
            "Both exterior portals reach the true footprint edges and the start lies inside a supported apron; seed="+plan.Seed);
        foreach(int x in Enumerable.Range(left,3).Concat(Enumerable.Range(right-2,3)))
            check(plan.At(x,y-1)==6
                &&Enumerable.Range(y,CrouchingHeight).All(yy=>plan.At(x,yy)==0&&plan.Entrance(x,yy))
                &&Enumerable.Range(y+CrouchingHeight,2).All(yy=>plan.At(x,yy)==6&&!plan.Entrance(x,yy)),
                "Each projecting exterior portal has a six-tile opening, a real floor and a two-tile solid lintel; seed="+plan.Seed+", x="+x);
        check(Enumerable.Range(0,plan.Tiles.Length).Count(i=>plan.Entrance(i%plan.Width,i/plan.Width))==2*3*CrouchingHeight,
            "The last construction phase opens only the two six-high three-deep portals; seed="+plan.Seed);
    }
    private static bool TerrainClear(RelicPlan plan,int x,int y,int height)
    {
        if(x<1||x>=plan.Width-1||y<0||y+height>plan.Height)return false;
        for(int dx=-1;dx<=1;dx++)for(int dy=0;dy<height;dy++)if(plan.At(x+dx,y+dy)!=0)return false;
        return true;
    }
    private static HashSet<int> TerrainReachable(RelicPlan plan)
    {
        // Standing actors may lower their posture at a six-high doorway. Testing the
        // crouched envelope is conservative for passage; standing clearance is checked
        // separately inside the rooms, never substituted for the three-tile body width.
        var found=new HashSet<int>();var queue=new Queue<(int X,int Y)>();
        void Visit(int x,int y)
        {
            if(TerrainClear(plan,x,y,CrouchingHeight)&&found.Add(y*plan.Width+x))queue.Enqueue((x,y));
        }
        Visit(plan.EntryX,plan.EntryY);
        while(queue.TryDequeue(out var p))foreach(var (dx,dy) in new[]{(-1,0),(1,0),(0,-1),(0,1)})Visit(p.X+dx,p.Y+dy);
        return found;
    }
    private static bool IsBox(string id)=>id is "medcrate" or "containercrate" or "foodbox" or "lifepodchest";
    private static bool IsTrader(string id)=>id is "trader1" or "trader2" or "trader3";
    private static bool InsideRoom(RelicPlan.Room room,float x,float y)=>x>=room.X&&x<room.X+room.Width&&y>=room.Y&&y<room.Y+room.Height;
    // The rest bay keeps the native two-rubber-layer pad but leaves a flat three-wide
    // landing at its shaft-side doorway; the lower layer is the bay's own floor slab.
    private static bool RestDeck(RelicPlan plan,RelicPlan.Room room)
    {
        bool left=room.X+room.Width<=plan.MaintenanceShaftX;
        int padFrom=left?room.X:room.X+3,padTo=left?room.X+room.Width-4:room.X+room.Width-1;
        int landFrom=left?room.X+room.Width-3:room.X,landTo=left?room.X+room.Width-1:room.X+2;
        return Enumerable.Range(room.X,room.Width).All(x=>plan.At(x,room.Y-1)==RelicPlan.Rubber)
            &&Enumerable.Range(padFrom,padTo-padFrom+1).All(x=>plan.At(x,room.Y)==RelicPlan.Rubber)
            &&Enumerable.Range(landFrom,landTo-landFrom+1).All(x=>plan.At(x,room.Y)==0)
            &&Enumerable.Range(room.Y+1,room.Height-1).All(y=>Enumerable.Range(room.X,room.Width)
                .All(x=>plan.At(x,y)==0));
    }
    private static int OreCount(RelicPlan plan,RelicPlan.Room room,ushort tile)
        =>Enumerable.Range(room.Y,room.Height).Sum(y=>Enumerable.Range(room.X,room.Width).Count(x=>plan.At(x,y)==tile));
    internal static (float Width,float Height) FixtureSize(RelicPlan.Entity e)=>e.Id switch
    {
        "medcrate"=>(4,4),"containercrate"=>(3,3),"foodbox"=>(1.875f,1.625f),"lifepodchest"=>(3,2),
        "dropcapsule"=>Math.Abs(e.Rotation)%180==90?(10,5):(5,10),
        "trader1" or "trader2" or "trader3"=>(3.375f,5.199f),_=>(3,3)
    };
    private sealed class RewardObstacle
    {
        internal readonly RelicPlan.Entity Entity;
        internal readonly float Width,Height;
        internal float Bottom;
        internal float Top=>Bottom+Height;
        internal RewardObstacle(RelicPlan.Entity e)
        {
            Entity=e;(Width,Height)=FixtureSize(e);Bottom=e.Floor+1+e.Elevation;
        }
    }
    private static void CheckRewardObstacles(RelicPlan plan,HashSet<int> clear,Action<bool,string> check)
    {
        // Physical sizes are from native colliders, including the rotated capsule.
        // The movement envelope remains three tiles wide and six high when crouching.
        var fixtures=plan.Entities.Where(e=>IsBox(e.Id)||e.Id=="dropcapsule"||IsTrader(e.Id))
            .Select(e=>new RewardObstacle(e)).ToList();
        bool FitsRoom(RewardObstacle box)=>plan.Rooms.Any(r=>box.Entity.X-box.Width/2>=r.X-0.5f
            &&box.Entity.X+box.Width/2<=r.X+r.Width-0.5f
            // Only static capsules recess into their own floor/roof wall tiles.
            // The coordinate model offsets native floor-centre alignment by .45;
            // the native collider spans floor-centre..roof-centre, not the next bay.
            &&box.Bottom>=r.Y-(box.Entity.Id=="dropcapsule"?0.55f:0)
            &&box.Top<=r.Y+r.Height+(box.Entity.Id=="dropcapsule"?0.451f:0));
        bool FitsHall(RewardObstacle box)=>box.Entity.Id=="foodbox"&&box.Bottom==plan.MaintenanceHallY
            &&box.Entity.X-box.Width/2>=plan.MaintenanceHallLeft-0.5f
            &&box.Entity.X+box.Width/2<=plan.MaintenanceHallRight+0.5f;
        check(fixtures.All(box=>FitsRoom(box)||FitsHall(box)),
            "Native fixture collider bounds fit their room, or a permitted low food-cache socket in the hall; seed="+plan.Seed);
        check(fixtures.SelectMany((box,i)=>fixtures.Skip(i+1).Select(other=>(box,other)))
            .All(pair=>Math.Abs(pair.box.Entity.X-pair.other.Entity.X)>=(pair.box.Width+pair.other.Width)/2
                ||pair.box.Top<=pair.other.Bottom||pair.other.Top<=pair.box.Bottom),
            "Native fixture colliders never overlap, including stacked boxes and merchant pairs; seed="+plan.Seed);
        foreach(var box in fixtures)
        {
            if(box.Entity.Elevation>0)
                check(box.Entity.Id is "medcrate" or "containercrate" or "foodbox"
                    &&fixtures.Any(lower=>lower!=box&&lower.Entity.X==box.Entity.X&&lower.Entity.Floor==box.Entity.Floor
                        &&lower.Entity.Elevation==0&&Math.Abs(box.Bottom-lower.Top-0.25f)<0.001f&&lower.Width>=box.Width),
                    "Every raised box has a matching native rigidbody box directly below with exactly a quarter-tile settling gap; seed="+plan.Seed+", fixture="+EntityKey(box.Entity));
            else
                check(Enumerable.Range((int)Math.Floor(box.Entity.X-box.Width/2+0.5f),
                    (int)Math.Ceiling(box.Entity.X+box.Width/2-0.5f)-(int)Math.Floor(box.Entity.X-box.Width/2+0.5f)+1)
                    .All(x=>plan.At(x,box.Entity.Floor)==6),
                    "Every ground fixture has a continuous real floor across its full native width; seed="+plan.Seed+", fixture="+EntityKey(box.Entity));
            check(Math.Abs(box.Entity.X-plan.MaintenanceShaftX)>=(ActorWidth+box.Width)/2,
                "All native fixture colliders stay clear of the only ladder shaft; seed="+plan.Seed);
        }
        foreach(var room in plan.Rooms.Where(r=>r.Name=="trader"))
        {
            var traders=fixtures.Where(f=>IsTrader(f.Entity.Id)&&InsideRoom(room,f.Entity.X,f.Entity.Y)).ToArray();
            check(traders.Length is >=1 and <=2&&(traders.Length==1||Math.Abs(traders[0].Entity.X-traders[1].Entity.X)>=8),
                "Merchant chambers preserve an eight-tile separation for native two-tile wandering ranges; seed="+plan.Seed);
        }
        foreach(var e in plan.Entities.Where(e=>e.Id=="dropcapsule"))
        {
            check(e.Rotation==0&&Math.Abs(e.Elevation+0.55f)<0.001f,
                "Upright native capsules recess equally into their own floor and roof walls without enlarging a standard chamber; seed="+plan.Seed);
            check(Enumerable.Range(e.X-2,5).All(x=>plan.At(x,e.Floor)==6&&plan.At(x,e.Floor+10) is 6 or RelicPlan.Rubber)
                &&Enumerable.Range(e.Floor+1,9).All(y=>Enumerable.Range(e.X-2,5).All(x=>plan.At(x,y)==0)),
                "Capsule recesses overlap only their own solid floor/roof tiles; all nine intervening rows remain clear; seed="+plan.Seed);
        }
        foreach(int entrance in new[]{plan.MaintenanceEntranceLeft+1,plan.MaintenanceEntranceRight-1})
            CheckRewardRoute(plan,clear,fixtures.Select(f=>new RewardObstacle(f.Entity)).ToList(),entrance,check);
    }
    private static void SettleBoxes(List<RewardObstacle> fixtures)
    {
        // Opening a lower box removes its collider. Remaining dynamic boxes fall to
        // the next real support; the test must not keep floating obstacles in midair.
        foreach(var box in fixtures.OrderBy(f=>f.Bottom))
        {
            if(box.Entity.Id is not ("medcrate" or "containercrate" or "foodbox"))continue;
            float floor=box.Entity.Floor+1;
            foreach(var lower in fixtures.Where(f=>f!=box&&IsBox(f.Entity.Id)&&f.Bottom<box.Bottom
                &&Math.Abs(f.Entity.X-box.Entity.X)<(f.Width+box.Width)/2))floor=Math.Max(floor,lower.Top);
            box.Bottom=Math.Min(box.Bottom,floor);
        }
    }
    private static void CheckRewardRoute(RelicPlan plan,HashSet<int> clear,List<RewardObstacle> fixtures,int entrance,Action<bool,string> check)
    {
        // KeypadMinigame.Update sets its target health to zero after a correct code,
        // just like native box opening. The nearer capsule can therefore be opened
        // before approaching the second upright capsule behind it.
        var pending=fixtures.Where(f=>IsBox(f.Entity.Id)||f.Entity.Id=="dropcapsule").ToList();SettleBoxes(fixtures);
        HashSet<int> walking=null,returning=null;
        bool Near(RewardObstacle box,int foot)
        {
            int x=foot%plan.Width,y=foot/plan.Width;
            return y>=box.Bottom-2&&y<=box.Top+1&&Math.Abs(x-box.Entity.X)<=(ActorWidth+box.Width)/2+1;
        }
        while(true)
        {
            // Native merchants are Descriptor layer 10, like chargers: neither body
            // layer 9 nor limb layer 8 collides with them. Keep their occupancy and
            // interaction checks, but do not invent a wall in front of the rear NPC.
            walking=MovementReachable(plan,clear,fixtures.Where(f=>!IsTrader(f.Entity.Id)).ToArray(),out returning,entrance);
            var opened=pending.Where(box=>walking.Any(foot=>Near(box,foot))).OrderBy(box=>box.Bottom).FirstOrDefault();
            if(opened==null)break;
            pending.Remove(opened);fixtures.Remove(opened);SettleBoxes(fixtures);
        }
        check(pending.Count==0,"Every real supply box and password capsule can be opened in a supported approach sequence, including stacked boxes falling after lower boxes open: seed="+plan.Seed
            +", entrance="+entrance+", inaccessible="+string.Join(";",pending.Select(b=>EntityKey(b.Entity))));
        foreach(var door in plan.MaintenanceDoors)
            check(walking.Contains(door.Y*plan.Width+door.X)&&returning.Contains(door.Y*plan.Width+door.X),
                "Each chamber entrance has a round trip after reachable blocking caches are opened: seed="+plan.Seed+", room="+door.RoomIndex+", entrance="+entrance);
        int hallY=plan.MaintenanceHallY;
        for(int x=plan.MaintenanceEntranceLeft+1;x<plan.MaintenanceEntranceRight;x++)
            check(walking.Contains(hallY*plan.Width+x)&&returning.Contains(hallY*plan.Width+x),
                "Both gates and the entire horizontal hall connect in both directions after reachable caches open: seed="+plan.Seed+", x="+x+", entrance="+entrance);
        for(int y=plan.MaintenanceShaftBottom;y<=plan.MaintenanceDoors.Max(d=>d.Y);y++)
            check(walking.Contains(y*plan.Width+plan.MaintenanceShaftX)&&returning.Contains(y*plan.Width+plan.MaintenanceShaftX),
                "All occupied shaft levels are reachable in both directions without extra room ladders: seed="+plan.Seed+", y="+y);
        foreach(var room in plan.Rooms)
            check(Enumerable.Range(room.X+1,room.Width-2).Any(x=>walking.Contains(room.Y*plan.Width+x)&&returning.Contains(room.Y*plan.Width+x)),
                "Every room has a reachable floor position with a supported return route; seed="+plan.Seed+", room="+RoomKey(room));
        foreach(var e in plan.Entities.Where(e=>e.Id==RelicPlan.BeaconId||e.Id is "rechargingstation" or "dropcapsule"||IsTrader(e.Id)))
        {
            var obstacle=new RewardObstacle(e);
            check(walking.Any(foot=>Near(obstacle,foot))&&returning.Any(foot=>Near(obstacle,foot)),
                "Core, charger, capsule and native merchants are approachable without entering their colliders; seed="+plan.Seed+", fixture="+EntityKey(e));
        }
        foreach(var room in plan.Rooms.Where(r=>r.Name=="ore"))
            check(walking.Any(foot=>InsideRoom(room,foot%plan.Width,foot/plan.Width)
                &&Enumerable.Range(-3,7).Any(dx=>plan.At(foot%plan.Width+dx,foot/plan.Width) is 3 or 34 or 35)),
                "Native mineral piles can be approached from a supported mining position; seed="+plan.Seed);
    }
    private static HashSet<int> MovementReachable(RelicPlan plan,HashSet<int> clear,IReadOnlyList<RewardObstacle> obstacles=null)
        =>MovementReachable(plan,clear,obstacles,out _);
    private static HashSet<int> MovementReachable(RelicPlan plan,HashSet<int> clear,IReadOnlyList<RewardObstacle> obstacles,out HashSet<int> returning,int? entranceX=null)
    {
        obstacles??=Array.Empty<RewardObstacle>();
        var ladders=plan.Entities.Where(e=>e.Id=="ladder").ToArray();
        bool OnLadder(int x,int y)=>ladders.Any(e=>Math.Abs(e.X-x)<=1&&y>=e.Y-e.LadderHeight/2-1&&y<=e.Y+e.LadderHeight/2+1);
        bool Supported(int x,int y)=>OnLadder(x,y)||y>0&&Enumerable.Range(-1,3)
            .Any(dx=>x+dx>=0&&x+dx<plan.Width&&plan.At(x+dx,y-1) is 6 or 7 or RelicPlan.Rubber)
            ||obstacles.Any(box=>Math.Abs(y-box.Top)<0.6f&&Math.Abs(x-box.Entity.X)<(3+box.Width)/2f);
        bool Clear(int x,int y)=>x>=0&&x<plan.Width&&y>=0&&y<plan.Height&&clear.Contains(y*plan.Width+x)
            &&obstacles.All(box=>Math.Abs(x-box.Entity.X)>=(ActorWidth+box.Width)/2f||y>=box.Top||y+CrouchingHeight<=box.Bottom);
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
        Visit(entranceX??plan.EntryX,plan.EntryY,-1);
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
        returning=new HashSet<int>();var back=new Queue<int>();int entry=plan.EntryY*plan.Width+(entranceX??plan.EntryX);
        if(found.Contains(entry)){returning.Add(entry);back.Enqueue(entry);}
        while(back.TryDequeue(out int current))if(predecessors.TryGetValue(current,out var parents))
            foreach(int previous in parents)if(returning.Add(previous))back.Enqueue(previous);
        return found;
    }
    internal static void Diagnose(int seed)
    {
        var plan=RelicPlan.Maintenance(seed);var air=TerrainReachable(plan);var walking=MovementReachable(plan,air);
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
            string nodes=string.Join("|",order.Select(i=>{var r=rooms[i];return $"{r.X-minX},{r.Y-minY},{r.Width},{r.Height}";}));
            int shaft=mirror?plan.Width-1-plan.MaintenanceShaftX:plan.MaintenanceShaftX;
            return nodes+"/"+(shaft-minX)+","+(plan.MaintenanceHallY-minY);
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
        var calls=automatic.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions)
            .Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Count(m=>m.Name=="MaintenanceCount"&&m.DeclaringType.Name=="RelicLayerSites")==1
            &&calls.Count(m=>m.Name=="Maintenance"&&m.DeclaringType.Name=="RelicPlan")==1,
            "Natural generation uses one separate maintenance budget roll and one authoritative layout factory");
    }
    private static string EntityKey(RelicPlan.Entity e)=>e.Id+":"+e.X+":"+e.Y+":"+e.Floor+":"+e.LadderHeight+":"+e.Elevation+":"+e.Rotation;
    private static string RoomKey(RelicPlan.Room r)=>r.Name+":"+r.X+":"+r.Y+":"+r.Width+":"+r.Height+":"+r.Damaged;
}
