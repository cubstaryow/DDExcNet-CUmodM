using System;

namespace DDEN.LoongNova
{
    internal sealed partial class RelicPlan
    {
        internal bool IsMaintenance { get; }

        // This layout is opt-in through the test command. The ordinary layer generator
        // continues to use the existing modular constructor and its original seed stream.
        internal static RelicPlan Maintenance(int seed) => new RelicPlan(seed, true);

        private RelicPlan(int seed, bool maintenance)
        {
            Seed=seed;IsMaintenance=maintenance;
            var random=new Random(seed);
            int topology=random.Next(3);
            bool side=topology!=1,work=topology!=0;
            Width=31+random.Next(2);Height=24;
            const int upper=11;
            Tiles=new ushort[Width*Height];
            for(int i=0;i<Tiles.Length;i++)Tiles[i]=Keep;
            _entrance=new bool[Tiles.Length];

            // Three actual module graphs: core/side wing, core/work pod, or all three.
            // A work pod uses the lower entrance and service riser; without that pod,
            // the entrance docks directly to the outer end of the core capsule.
            // The core is a tall chamfered armour capsule, the supply annex is a lower
            // flat deck, and the work pod has a sloping equipment shoulder and feet.
            if(side)MaintenanceRoomFrame(0,upper,14,10);
            MaintenanceCoreShell();
            int recess=3+random.Next(2),lowerEnd=Width-4;
            if(work)MaintenanceWorkShell(recess,lowerEnd);
            if(side)
                for(int y=upper+1;y<=upper+8;y++)
                    for(int x=13;x<=14;x++)Tiles[y*Width+x]=0;
            // Preserve the eight-tile walking envelope at both landings. The shaft is
            // three tiles clear and its side walls do not narrow either existing room.
            if(work)for(int y=10;y<=upper;y++)
            {
                Tiles[y*Width+12]=6;Tiles[y*Width+16]=6;
                for(int x=13;x<=15;x++)Tiles[y*Width+x]=0;
            }
            if(work&&!side)
            {
                // Without the side wing, this landing becomes an exterior shaft.
                // Close its outer wall and cap instead of leaving a hole into rock.
                for(int y=upper+1;y<=upper+8;y++)
                {
                    Tiles[y*Width+12]=6;
                    for(int x=13;x<=15;x++)Tiles[y*Width+x]=0;
                }
                for(int x=12;x<=15;x++)Tiles[20*Width+x]=6;
            }

            var lowerKinds=new[]{"engineering","stores","canteen"};
            string lowerKind=lowerKinds[random.Next(lowerKinds.Length)];
            var upperKinds=lowerKind=="stores"?new[]{"medical","canteen"}:new[]{"medical","stores","canteen"};
            string upperKind;
            do {upperKind=upperKinds[random.Next(upperKinds.Length)];}while(upperKind==lowerKind);
            bool damaged=side&&random.NextDouble()<0.35;
            Rooms.Add(new Room{Name="core",X=15,Y=upper+1,Width=Width-18,Height=8});
            if(side)Rooms.Add(new Room{Name=upperKind,X=1,Y=upper+1,Width=12,Height=8,Damaged=damaged});
            if(work)Rooms.Add(new Room{Name=lowerKind,X=recess+1,Y=2,Width=lowerEnd-recess-2,Height=8});

            // Short glazed bands and clipped exterior corners affect the shell only;
            // they do not consume any standing clearance or reward support surface.
            if(side)for(int x=3;x<=6;x++)Tiles[20*Width+x]=7;
            for(int x=Width-10;x<=Width-7;x++)Tiles[23*Width+x]=7;
            if(side)Tiles[20*Width]=Keep;
            if(damaged)
            {
                // A genuine exterior opening, away from the ceiling-light bracket.
                Tiles[20*Width+3]=0;
                Tiles[20*Width+4]=0;
            }

            // Cut a real entrance apron through the recessed facade. Keeping these
            // cells untouched could leave native rock between the doorway and cave.
            // Its floor and canopy are installed first, while only the outer mouth
            // opens after entities and background are ready.
            if(work)for(int x=0;x<=recess;x++)
            {
                Tiles[Width+x]=6;Tiles[10*Width+x]=6;
                for(int y=2;y<=9;y++)Tiles[y*Width+x]=0;
            }
            if(!work)
                for(int x=Width-4;x<Width;x++)
                {
                    Tiles[upper*Width+x]=6;Tiles[20*Width+x]=6;
                    for(int y=upper+1;y<=upper+8;y++)Tiles[y*Width+x]=0;
                }
            int entranceX=work?0:Width-1;
            EntryX=work?1:Width-2;EntryY=work?2:upper+1;
            for(int y=EntryY;y<EntryY+8;y++)
            {
                Tiles[y*Width+entranceX]=0;
                _entrance[y*Width+entranceX]=true;
            }

            // Reward objects are terminal branches, not obstacles between the entrance,
            // ladder and core. The work alcove also leaves a clear standing interaction spot.
            if(work)Entities.Add(new Entity{Id="ladder",X=14,Y=11,Floor=1,LadderHeight=18});
            if(side)Entities.Add(new Entity{Id=MaintenanceReward(upperKind),X=4,Y=upper+1,Floor=upper});
            if(work)Entities.Add(new Entity{Id=lowerKind=="engineering"?"rechargingstation":MaintenanceReward(lowerKind),
                X=lowerEnd-4,Y=2,Floor=1});
            if(side)Entities.Add(new Entity{Id="LifePodLight",X=9,Y=19,Floor=20});
            Entities.Add(new Entity{Id="LifePodLight",X=19,Y=22,Floor=23});
            if(work)Entities.Add(new Entity{Id="LifePodLight",X=lowerEnd-6,Y=9,Floor=10});
            // The existing build pipeline advertises only the last entity, after checking
            // final terrain and publishing the complete background manifest to clients.
            Entities.Add(new Entity{Id=BeaconId,X=work?Width-6:18,Y=upper+1,Floor=upper});

            // Omitted modules stay absent in the final footprint, including its bounds.
            // Move every dependent coordinate together before applying the optional mirror.
            int minX=Width,minY=Height,maxX=0,maxY=0;
            for(int i=0;i<Tiles.Length;i++)if(Tiles[i]!=Keep)
            {int x=i%Width,y=i/Width;minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);}
            int oldWidth=Width;
            var oldTiles=Tiles;var oldEntrance=_entrance;
            Width=maxX-minX+1;Height=maxY-minY+1;
            Tiles=new ushort[Width*Height];_entrance=new bool[Tiles.Length];
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
            {
                int source=(y+minY)*oldWidth+x+minX,destination=y*Width+x;
                Tiles[destination]=oldTiles[source];_entrance[destination]=oldEntrance[source];
            }
            EntryX-=minX;EntryY-=minY;
            foreach(var room in Rooms){room.X-=minX;room.Y-=minY;}
            foreach(var entity in Entities){entity.X-=minX;entity.Y-=minY;entity.Floor-=minY;}

            Mirrored=random.Next(2)==1;
            if(Mirrored)
            {
                for(int y=0;y<Height;y++)for(int x=0;x<Width/2;x++)
                {
                    int a=y*Width+x,b=y*Width+Width-1-x;
                    ushort tile=Tiles[a];Tiles[a]=Tiles[b];Tiles[b]=tile;
                    bool entry=_entrance[a];_entrance[a]=_entrance[b];_entrance[b]=entry;
                }
                EntryX=Width-1-EntryX;
                foreach(var room in Rooms)room.X=Width-room.X-room.Width;
                foreach(var entity in Entities)entity.X=Width-1-entity.X;
            }
            for(int i=0;i<Tiles.Length;i++)if(Tiles[i]!=Keep)Footprint.Add(i);
        }

        private static string MaintenanceReward(string kind)
            =>kind=="medical"?"medcrate":kind=="canteen"?"foodbox":"containercrate";

        private void MaintenanceCoreShell()
        {
            // A real nonrectangular footprint: three-step shoulders above and a
            // three-step bevel below the equipment end, with an intact broad floor.
            bool Inside(int x,int y)
            {
                if(y<11||y>23)return false;
                int top=Math.Max(0,y-20),bottom=Math.Max(0,14-y);
                return x>=14+top&&x<=Width-1-Math.Max(top,bottom);
            }
            for(int y=11;y<=23;y++)for(int x=14;x<Width;x++)
                if(Inside(x,y))Tiles[y*Width+x]=(ushort)(Inside(x-1,y)&&Inside(x+1,y)&&Inside(x,y-1)&&Inside(x,y+1)?0:6);
        }

        private void MaintenanceWorkShell(int recess,int end)
        {
            bool Inside(int x,int y)=>y>=1&&y<=10&&x>=recess&&x<=end-Math.Max(0,y-8);
            for(int y=1;y<=10;y++)for(int x=recess;x<=end;x++)
                if(Inside(x,y))Tiles[y*Width+x]=(ushort)(Inside(x-1,y)&&Inside(x+1,y)&&Inside(x,y-1)&&Inside(x,y+1)?0:6);
            // Footings and a short side-mounted equipment wing change the silhouette
            // without adding ticking entities, blocking a route or increasing loot.
            for(int x=6;x<=9;x++)Tiles[x]=6;
            for(int x=end-6;x<=end-2;x++)Tiles[x]=6;
            for(int y=5;y<=6;y++)for(int x=end+1;x<Width;x++)Tiles[y*Width+x]=6;
        }

        private void MaintenanceRoomFrame(int x,int y,int width,int height)
        {
            for(int yy=0;yy<height;yy++)for(int xx=0;xx<width;xx++)
                Tiles[(y+yy)*Width+x+xx]=(ushort)(xx==0||yy==0||xx==width-1||yy==height-1?6:0);
        }
    }
}
