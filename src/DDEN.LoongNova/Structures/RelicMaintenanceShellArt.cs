using System;
using UnityEngine;

namespace DDEN.LoongNova
{
    // The armor silhouette is exactly the host's solid tile mask: never paint across a walkable cell.
    internal static class RelicMaintenanceShellArt
    {
        internal static Color32[] Paint(RelicInteriorTemplate plan)
        {
            const int scale=RelicMaintenanceArt.Scale;
            int width=plan.Width*scale,height=plan.Height*scale;
            var pixels=new Color32[width*height];
            for(int ty=0;ty<plan.Height;ty++)for(int tx=0;tx<plan.Width;tx++)
            {
                if(plan.Foreground[ty*plan.Width+tx]!=6)continue;
                bool left=Tile(plan,tx-1,ty)!=6,right=Tile(plan,tx+1,ty)!=6,
                    top=Tile(plan,tx,ty+1)!=6,bottom=Tile(plan,tx,ty-1)!=6;
                bool outerLeft=Tile(plan,tx-1,ty)==RelicPlan.Keep,outerRight=Tile(plan,tx+1,ty)==RelicPlan.Keep,
                    outerTop=Tile(plan,tx,ty+1)==RelicPlan.Keep,outerBottom=Tile(plan,tx,ty-1)==RelicPlan.Keep;
                for(int y=0;y<scale;y++)for(int x=0;x<scale;x++)
                {
                    int wx=tx*scale+x,wy=ty*scale+y;
                    var color=C(101,112,121);
                    // Long plates rather than the native repeating eight-pixel white block grid.
                    if((top||bottom)&&wx%24==0||(left||right)&&wy%24==0)color=C(51,63,74);
                    if((top||bottom)&&wx%24==1||(left||right)&&wy%24==1)color=C(135,148,157);
                    int edge=8;
                    if(left)edge=Math.Min(edge,x);if(right)edge=Math.Min(edge,7-x);
                    if(top)edge=Math.Min(edge,7-y);if(bottom)edge=Math.Min(edge,y);
                    if(edge==0)color=C(37,48,59);
                    else if(edge==1)color=C(174,188,196);
                    else if(edge==2)color=C(121,139,151);
                    // Outer gutters are deliberately darker; the orange is inset, not an emissive outline.
                    if((outerLeft&&x==3)||(outerRight&&x==4)||(outerTop&&y==4)||(outerBottom&&y==3))color=C(61,75,85);
                    if((outerTop||outerBottom)&&tx%7==3&&x>=2&&x<=5&&y>=3&&y<=4
                        ||(outerLeft||outerRight)&&ty%6==3&&y>=2&&y<=5&&x>=3&&x<=4)color=C(178,116,57);
                    if((top||bottom)&&wx%24==4&&y==4||(left||right)&&wy%24==4&&x==4)color=C(190,197,198);
                    // Recessed radiator louvres only on already-thick side armor.
                    if((outerRight&&!left||outerLeft&&!right)&&x>=2&&x<=5&&(wy%4==0||wy%4==1))color=C(48,61,72);
                    pixels[wy*width+wx]=color;
                }
            }
            return pixels;
        }
        internal static void SetCellVisibility(Color32[] destination,Color32[] original,int width,int tileX,int tileY,bool visible)
        {
            const int scale=RelicMaintenanceArt.Scale;
            for(int y=0;y<scale;y++)
            {
                int start=(tileY*scale+y)*width+tileX*scale;
                if(visible)Array.Copy(original,start,destination,start,scale);
                else Array.Clear(destination,start,scale);
            }
        }
        private static ushort Tile(RelicInteriorTemplate plan,int x,int y)
            =>x<0||y<0||x>=plan.Width||y>=plan.Height?RelicPlan.Keep:plan.Foreground[y*plan.Width+x];
        private static Color32 C(byte r,byte g,byte b)=>new Color32(r,g,b,255);
    }
}
