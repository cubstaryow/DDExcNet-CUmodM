using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal static class RelicSites
    {
        internal struct Site { internal int X,Y; internal long Distance; }
        internal static List<Site> Candidates(RelicPlan plan,int playerX,int playerY,int mapWidth,int mapHeight)
        {
            var result=new List<Site>();
            for(int dy=-256;dy<=256;dy+=16) for(int dx=-256;dx<=256;dx+=16)
            {
                if(dx*dx+dy*dy>256*256) continue;
                int x=playerX-plan.Width/2+dx,y=playerY-plan.Height/2+dy;
                if(plan.Fits(x,y,mapWidth,mapHeight)) result.Add(new Site{X=x,Y=y,Distance=(long)dx*dx+(long)dy*dy});
            }
            result.Sort((a,b)=>{int n=a.Distance.CompareTo(b.Distance);if(n!=0)return n;n=a.Y.CompareTo(b.Y);return n!=0?n:a.X.CompareTo(b.X);});
            return result;
        }
        internal static bool IsWorldInstance(bool sameScene,bool template) => sameScene && !template;
    }
}
