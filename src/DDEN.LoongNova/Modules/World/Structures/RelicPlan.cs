using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace DDEN.LoongNova
{
    // Host builds a small connected graph of chamber sockets, then freezes it into a final template.
    internal sealed partial class RelicPlan
    {
        internal const string BeaconId = "dden.loongnova.relay-beacon";
        internal const ushort Keep = ushort.MaxValue;
        // Native block id 8 is rubber, the only material whose BlockInfo.sleep is Good.
        internal const ushort Rubber = 8;
        internal const int Margin = 16, CellsPerFrame = 96;
        private const int CanvasWidth = 45, CanvasHeight = 21;
        internal sealed class Entity
        {
            internal string Id;
            internal int X, Y, Floor;
            internal float LadderHeight, Elevation, Rotation;
        }
        internal sealed class Room { internal string Name; internal int X, Y, Width, Height; internal bool Damaged; }
        private sealed class Node { internal int Col, Row, X, Width; internal Room Room; }
        internal readonly int Width, Height, Seed;
        internal readonly ushort[] Tiles;
        internal readonly List<Entity> Entities = new List<Entity>();
        internal readonly List<Room> Rooms = new List<Room>();
        internal readonly List<int> Footprint = new List<int>();
        private readonly bool[] _inside = new bool[CanvasWidth*CanvasHeight], _air = new bool[CanvasWidth*CanvasHeight];
        private bool[] _entrance;
        internal bool Mirrored { get; }
        internal int EntryX { get; private set; }
        internal int EntryY { get; private set; }
        internal int VentCount { get; private set; }
        internal ushort At(int x,int y) => Tiles[y*Width+x];
        internal bool Entrance(int x,int y) => _entrance[y*Width+x];
        internal bool Fits(int x,int y,int mapWidth,int mapHeight) => x>=Margin && y>=Margin
            && (long)x+Width+Margin<=mapWidth && (long)y+Height+Margin<=mapHeight;

        internal void WriteFrame(int phase,int start,Action<int,int,ushort> write)
        {
            if(phase<0||phase>2||start<0) throw new ArgumentOutOfRangeException();
            for(int i=start;i<Math.Min(Tiles.Length,start+CellsPerFrame);i++)
            {
                if(Tiles[i]==Keep)continue;
                int pass=_entrance[i]?2:Tiles[i]==0?1:0;
                if(phase==pass)write(i%Width,i/Width,Tiles[i]);
            }
        }

        internal RelicPlan(JObject templates,int seed)
        {
            Seed=seed;var random=new Random(seed);
            var modules=new List<string>();
            foreach(var module in (JArray)templates["modules"])
                if(random.NextDouble()<(double)module["chance"]) modules.Add((string)module["name"]);
            for(int i=modules.Count-1;i>0;i--) {int j=random.Next(i+1);string t=modules[i];modules[i]=modules[j];modules[j]=t;}
            modules.Insert(0,"core");
            var nodes=new List<Node>();var edges=new HashSet<int>();
            foreach(string name in modules)
            {
                int col=random.Next(3),row=random.Next(2),parent=-1;
                if(nodes.Count>0)
                {
                    var candidates=new List<int[]>();
                    for(int n=0;n<nodes.Count;n++)
                        foreach(var d in new[]{new[]{-1,0},new[]{1,0},new[]{0,-1},new[]{0,1}})
                        {
                            int c=nodes[n].Col+d[0],r=nodes[n].Row+d[1];
                            if(c<0||c>2||r<0||r>1||nodes.Exists(v=>v.Col==c&&v.Row==r))continue;
                            candidates.Add(new[]{c,r,n});
                        }
                    var pick=candidates[random.Next(candidates.Count)];col=pick[0];row=pick[1];parent=pick[2];
                }
                int w=name=="core"?15:random.Next(2)==0?13:15;
                int x=col*15+(w==13?random.Next(2)*2:0),y=row*11;
                Rect(x,y,w,10);
                var room=new Room{Name=name,X=x+1,Y=y+1,Width=w-2,Height=8,Damaged=name!="core"&&random.NextDouble()<0.3};
                Rooms.Add(room);
                var node=new Node{Col=col,Row=row,X=x,Width=w,Room=room};
                nodes.Add(node);
                if(parent>=0) {Connect(nodes[parent],node,false);edges.Add(Key(parent,nodes.Count-1));}
            }
            // Adjacent branches can have a full-height loop or a crawling maintenance shortcut.
            for(int a=0;a<nodes.Count;a++)for(int b=a+1;b<nodes.Count;b++)
            {
                var first=nodes[a];var second=nodes[b];
                if(Math.Abs(first.Col-second.Col)+Math.Abs(first.Row-second.Row)!=1||edges.Contains(Key(a,b)))continue;
                double choice=random.NextDouble();
                if(choice<0.25)Connect(first,second,false);
                else if(choice<0.65 && first.Row==second.Row){Connect(first,second,true);VentCount++;}
            }
            var canvas=new ushort[CanvasWidth*CanvasHeight];
            for(int i=0;i<canvas.Length;i++)canvas[i]=!_inside[i]?Keep:_air[i]?(ushort)0:(ushort)6;
            foreach(var node in nodes)
            {
                var r=node.Room;int roof=r.Y+r.Height;
                // Small window bands and a real breach; never remove the floor under rewards.
                for(int x=r.X+6;x<r.X+r.Width-2;x++)if(canvas[roof*CanvasWidth+x]==6)canvas[roof*CanvasWidth+x]=7;
                if(r.Damaged)
                    for(int x=r.X+r.Width-4;x<r.X+r.Width-2;x++)
                        if(roof+1>=CanvasHeight||canvas[(roof+1)*CanvasWidth+x]==Keep)canvas[roof*CanvasWidth+x]=0;
                // Reserve the left side for climbing, use the remaining floor for dense native rewards.
                var slots=new List<int>();
                for(int x=r.X+r.Width-3;x>=r.X+2;x-=5)
                {
                    bool support=true;
                    for(int dx=-2;dx<=2;dx++)support &= canvas[(r.Y-1)*CanvasWidth+x+dx]==6;
                    if(support)slots.Add(x);
                    if(slots.Count==2)break;
                }
                if(slots.Count==0 && r.Name!="core")throw new InvalidOperationException("Relay chamber has no reward support");
                string reward=r.Name=="medical"?"medcrate":r.Name=="canteen"?"foodbox":"containercrate";
                // Core supplies are claimed through a permission card, never placed loose during generation.
                if(r.Name!="core")Entities.Add(new Entity{Id=reward,X=slots[0],Y=r.Y,Floor=r.Y-1});
                if(r.Name!="core" && slots.Count>1)
                    Entities.Add(new Entity{Id=r.Name=="engineering"?"rechargingstation":reward,X=slots[1],Y=r.Y,Floor=r.Y-1});
                for(int x=r.X+r.Width-2;x>=r.X+1;x--)
                    if(canvas[roof*CanvasWidth+x]==6)
                    {
                        Entities.Add(new Entity{Id="LifePodLight",X=x,Y=roof-1,Floor=roof});break;
                    }
            }
            // Entrance opens straight into an edge chamber, not a long empty access hall.
            Node entry=nodes[0];
            foreach(var n in nodes)if(n.X<entry.X || n.X==entry.X&&n.Row<entry.Row)entry=n;
            int ex=entry.X,ey=entry.Room.Y;
            for(int y=ey;y<ey+8;y++)canvas[y*CanvasWidth+ex]=0;
            var core=nodes[0].Room;
            int coreX=-1;
            for(int x=core.X+core.Width-3;x>=core.X+2;x--)
            {
                bool supported=true;
                for(int dx=-2;dx<=2;dx++)supported &= canvas[(core.Y-1)*CanvasWidth+x+dx]==6;
                if(supported){coreX=x;break;}
            }
            if(coreX<0)throw new InvalidOperationException("Relay core has no supported floor slot");
            Entities.Add(new Entity{Id=BeaconId,X=coreX,Y=core.Y,Floor=core.Y-1});
            int minX=CanvasWidth,minY=CanvasHeight,maxX=0,maxY=0;
            for(int i=0;i<canvas.Length;i++)if(canvas[i]!=Keep)
            {int x=i%CanvasWidth,y=i/CanvasWidth;minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);}
            Width=maxX-minX+1;Height=maxY-minY+1;Tiles=new ushort[Width*Height];_entrance=new bool[Tiles.Length];
            Mirrored=random.Next(2)==1;
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
            {
                int dest=Mirrored?Width-1-x:x;
                Tiles[y*Width+dest]=canvas[(y+minY)*CanvasWidth+x+minX];
                _entrance[y*Width+dest]=x+minX==ex&&y+minY>=ey&&y+minY<ey+8;
            }
            EntryX=Mirrored?Width-2:1;EntryY=ey-minY;
            foreach(var r in Rooms){r.X-=minX;r.Y-=minY;if(Mirrored)r.X=Width-r.X-r.Width;}
            foreach(var e in Entities){e.X-=minX;e.Y-=minY;e.Floor-=minY;if(Mirrored)e.X=Width-1-e.X;}
            for(int i=0;i<Tiles.Length;i++)if(Tiles[i]!=Keep)Footprint.Add(i);
        }

        private static int Key(int a,int b)=>Math.Min(a,b)*8+Math.Max(a,b);
        private void Connect(Node a,Node b,bool vent)
        {
            if(a.Row==b.Row)
            {
                if(a.X>b.X){var swap=a;a=b;b=swap;}
                int x=a.X+a.Width-2,end=b.X+2,y=a.Row*11;
                Rect(x,y+(vent?4:0),end-x+1,vent?6:10);
            }
            else
            {
                if(a.Row>b.Row){var swap=a;a=b;b=swap;}
                int x=a.Col*15+2;
                Rect(x,a.Row*11+8,5,6);
                Entities.Add(new Entity{Id="ladder",X=x+2,Y=a.Row*11+9,Floor=a.Row*11,LadderHeight=16});
            }
        }
        private void Rect(int x,int y,int width,int height)
        {
            if(x<0||y<0||x+width>CanvasWidth||y+height>CanvasHeight||width<3||height<3)throw new FormatException("Invalid relay socket");
            for(int yy=0;yy<height;yy++)for(int xx=0;xx<width;xx++)
            {
                int i=(y+yy)*CanvasWidth+x+xx;_inside[i]=true;
                if(xx>0&&xx<width-1&&yy>0&&yy<height-1)_air[i]=true;
            }
        }
    }
}
