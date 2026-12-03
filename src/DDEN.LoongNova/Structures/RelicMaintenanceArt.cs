using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal sealed class RelicMaintenanceArt
    {
        internal const int Scale=8;
        internal int Width=>_plan.Width*Scale;
        internal int Height=>_plan.Height*Scale;
        private readonly RelicInteriorTemplate _plan;
        private readonly Color32[] _pixels;
        private int _clipX,_clipY,_clipRight,_clipTop;
        private static readonly Color32 Panel=C(70,77,83),Dark=C(39,46,52),Seam=C(49,56,62),Edge=C(102,112,119),
            Metal=C(122,132,136),Orange=C(169,113,59),Green=C(101,143,116),Warm=C(157,136,99);
        internal RelicMaintenanceArt(RelicInteriorTemplate plan)
        { _plan=plan;_pixels=new Color32[Width*Height];_clipRight=Width;_clipTop=Height; }
        internal Color32[] Paint()
        {
            // Sparse 4x3-tile panel joints keep the walls quieter than the foreground block outlines.
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
            {
                var color=Panel;
                if(x%32==0||y%24==0)color=Seam;
                else if(x%32==1||y%24==1)color=C(80,88,94);
                if((x%32==3||x%32==29)&&(y%24==3||y%24==21))color=Edge;
                Pixel(x,y,color);
            }
            foreach(var entry in _plan.Rooms)
            {
                if(!(entry is JObject room)||room.Value<string>("style")!="maintenance")continue;
                int x=room.Value<int>("x"),y=room.Value<int>("y"),w=room.Value<int>("width"),h=room.Value<int>("height");
                if(x<0||y<0||w<1||h<1||(long)x+w>_plan.Width||(long)y+h>_plan.Height)continue;
                _clipX=x*Scale;_clipY=y*Scale;_clipRight=(x+w)*Scale;_clipTop=(y+h)*Scale;
                PaintRoom(x*Scale,y*Scale,w*Scale,h*Scale,room);
                _clipX=_clipY=0;_clipRight=Width;_clipTop=Height;
            }
            return _pixels;
        }
        private void PaintRoom(int x,int y,int w,int h,JObject room)
        {
            string name=room.Value<string>("name");bool mirror=room.Value<bool>("mirrored");
            Color32 accent=name=="medical"?Green:name=="canteen"?Warm:Orange;
            // Low kick plates, a continuous service rail, and a small identifying strip above it.
            Rect(x,y,w,12,Dark);Rect(x,y+11,w,1,Edge);Rect(x,y+3,w,1,Seam);
            for(int xx=x+5;xx<x+w-2;xx+=16){Rect(xx,y+3,1,5,Edge);Pixel(xx+1,y+8,Metal);}
            Pipe(x+2,y+h-9,w-4,false);
            for(int xx=x+5;xx<x+w-4;xx+=24)Rect(xx,y+h-12,3,8,Dark);
            Rect(x+5,y+h-4,Math.Min(24,w-10),2,accent);
            int feed=mirror?x+7:x+w-8;
            Pipe(feed,y+14,h-21,true);
            Rect(feed-1,y+13,5,4,Seam);
            switch(name)
            {
                case "core": Core(x,y,w,h);break;
                case "engineering": Engineering(x,y,w,h,mirror);break;
                case "medical": Medical(x,y,w,h,mirror);break;
                case "canteen": Canteen(x,y,w,h,mirror);break;
                case "stores": Stores(x,y,w,h,mirror);break;
            }
            if(room.Value<bool>("damaged"))Damage(x,y,w,h,mirror);
        }
        private void Core(int x,int y,int w,int h)
        {
            // Put the service feed behind the actual terminal socket, including mirrored layouts.
            int terminal=x+w/2;
            foreach(var entry in _plan.Entities)
                if(entry.Value<string>("id")==RelicPlan.BeaconId)
                {terminal=entry.Value<int>("x")*Scale+Scale/2;break;}
            terminal=Math.Max(x+12,Math.Min(x+w-13,terminal));
            Rect(terminal-1,y+10,3,h-18,Dark);Rect(terminal,y+11,1,h-19,Orange);
            int board=Math.Max(x+4,Math.Min(x+w-30,terminal-13));
            Frame(board,y+h-29,26,16,Dark);
            for(int row=0;row<3;row++)
            {Rect(board+4,y+h-17-row*4,14-row*3,1,C(100,137,118));Pixel(board+21,y+h-17-row*4,Orange);}
            int rack=terminal>x+w/2?x+6:x+w-22;
            Frame(rack,y+15,16,23,Seam);
            for(int line=0;line<4;line++) {Rect(rack+3,y+18+line*5,9,2,Dark);Pixel(rack+12,y+18+line*5,Green);}
        }
        private void Engineering(int x,int y,int w,int h,bool mirror)
        {
            int cabinet=mirror?x+w-33:x+6;
            Frame(cabinet,y+15,27,30,Seam);
            for(int line=0;line<6;line++)Rect(cabinet+4,y+19+line*4,19,1,Dark);
            Rect(cabinet+3,y+41,21,2,Orange);
            int socket=mirror?x+20:x+w-21;
            foreach(var entry in _plan.Entities)
                if(entry.Value<string>("id")=="rechargingstation")
                {
                    int tx=entry.Value<int>("x")*Scale,ty=entry.Value<int>("y")*Scale;
                    if(tx>=x&&tx<x+w&&ty>=y&&ty<y+h)socket=tx+Scale/2;
                }
            Pipe(socket,y+15,h-24,true);
            Frame(socket-6,y+h-29,13,14,Dark);
            Rect(socket-3,y+h-25,7,2,Orange);Rect(socket-2,y+h-21,5,1,Edge);
            for(int i=0;i<4;i++)Rect(cabinet+5+i*5,y+12,2,2,i%2==0?Orange:Dark);
        }
        private void Medical(int x,int y,int w,int h,bool mirror)
        {
            int cabinet=mirror?x+w-36:x+8;
            Frame(cabinet,y+19,28,26,C(111,126,123));
            Rect(cabinet+3,y+22,22,17,C(85,101,100));
            Rect(cabinet+13,y+22,1,17,Dark);
            Rect(cabinet+11,y+30,1,4,Metal);Rect(cabinet+16,y+30,1,4,Metal);
            Rect(cabinet+4,y+41,20,2,Green);
            int sign=mirror?x+10:x+w-18;
            Frame(sign,y+h-30,12,13,Dark);
            Rect(sign+5,y+h-27,2,7,Green);Rect(sign+3,y+h-25,6,2,Green);
            Rect(x+5,y+15,w-10,1,C(88,116,103));
        }
        private void Canteen(int x,int y,int w,int h,bool mirror)
        {
            int cabinet=mirror?x+w-40:x+8;
            Frame(cabinet,y+24,32,20,C(107,106,96));
            Rect(cabinet+15,y+26,1,15,Dark);
            Rect(cabinet+12,y+30,1,5,Edge);Rect(cabinet+18,y+30,1,5,Edge);
            Rect(cabinet+3,y+41,26,1,Warm);
            Rect(cabinet-2,y+17,36,2,Metal);Rect(cabinet,y+19,32,1,Dark);
            int label=mirror?x+8:x+w-20;
            Frame(label,y+28,12,15,Dark);Rect(label+3,y+31,6,7,Warm);Rect(label+9,y+33,2,4,Warm);
            for(int i=0;i<3;i++){Rect(cabinet+5+i*8,y+20,2,3,Seam);Pixel(cabinet+5+i*8,y+23,Edge);}
        }
        private void Stores(int x,int y,int w,int h,bool mirror)
        {
            int shelf=mirror?x+5:x+w-40;
            // Recessed shallow wall racks; their muted boxes are decoration behind native reward entities.
            Rect(shelf,y+14,35,35,Dark);Rect(shelf,y+14,2,35,Edge);Rect(shelf+33,y+14,2,35,Edge);
            for(int row=0;row<3;row++)
            {
                int sy=y+15+row*11;Rect(shelf,sy,35,2,Metal);
                for(int col=0;col<3;col++)
                {
                    int sx=shelf+4+col*10;
                    Frame(sx,sy+2,8,7,C(86+col*5,92+row*4,96));
                    Rect(sx+3,sy+4,2,3,Seam);
                }
            }
            int tag=mirror?x+w-17:x+6;
            Frame(tag,y+h-28,11,12,Dark);
            Rect(tag+3,y+h-25,5,1,Orange);Rect(tag+3,y+h-22,5,1,Edge);
        }
        private void Damage(int x,int y,int w,int h,bool mirror)
        {
            int patch=mirror?x+8:x+w-29;
            Frame(patch,y+14,21,17,C(80,79,74));
            for(int i=0;i<4;i++)Rect(patch+3+i*4,y+17,2,10,i%2==0?Seam:C(100,95,83));
            // Local fixed scars, never a flashing or time-dependent material effect.
            int crack=mirror?x+w-15:x+12;
            for(int yy=y+h-23;yy<y+h-10;yy++)
            {
                int shift=((yy+_plan.Seed)&3)==0?1:0;
                Pixel(crack+shift,yy,Dark);Pixel(crack+shift+1,yy,Seam);
            }
            Rect(patch+2,y+28,17,1,Orange);
        }
        private void Pipe(int x,int y,int length,bool vertical)
        {
            if(length<=0)return;
            if(vertical){Rect(x,y,3,length,Dark);Rect(x+1,y,1,length,Edge);}
            else {Rect(x,y,length,3,Dark);Rect(x,y+1,length,1,Edge);}
        }
        private void Frame(int x,int y,int w,int h,Color32 fill)
        {
            Rect(x,y,w,h,Dark);Rect(x+1,y+1,w-2,h-2,fill);
            Rect(x+1,y+h-2,w-2,1,Edge);Pixel(x+2,y+2,Metal);Pixel(x+w-3,y+h-3,Metal);
        }
        private void Rect(int x,int y,int w,int h,Color32 color)
        {
            for(int yy=Math.Max(0,y);yy<Math.Min(Height,y+h);yy++)
            for(int xx=Math.Max(0,x);xx<Math.Min(Width,x+w);xx++)Pixel(xx,yy,color);
        }
        private void Pixel(int x,int y,Color32 color)
        {
            if(x<0||y<0||x>=Width||y>=Height)return;
            if(x<_clipX||y<_clipY||x>=_clipRight||y>=_clipTop)return;
            int tile=(y/Scale)*_plan.Width+x/Scale;
            if(_plan.Background[tile]==0)return; // Keep windows, breaches and untouched rock genuinely open.
            _pixels[y*Width+x]=color;
        }
        private static Color32 C(int r,int g,int b)=>new Color32((byte)r,(byte)g,(byte)b,255);
    }
}
