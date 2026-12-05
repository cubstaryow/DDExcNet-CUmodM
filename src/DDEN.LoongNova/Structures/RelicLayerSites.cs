using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace DDEN.LoongNova
{
    // A lease belongs to a terrain array, not to a biome number. Reconnection cannot reroll the same map.
    internal sealed class RelicLayerLease
    {
        private sealed class Stamp { internal readonly HashSet<int> Layers=new HashSet<int>(); }
        private readonly ConditionalWeakTable<object,Stamp> _maps=new ConditionalWeakTable<object,Stamp>();
        internal bool Claim(object terrain,int layer=0)
        {
            if(terrain==null)return false;
            var stamp=_maps.GetValue(terrain,_=>new Stamp());
            return stamp.Layers.Add(layer);
        }
    }

    internal static class RelicLayerSites
    {
        // Enumerate the whole usable map in a seeded permutation with O(1) memory.
        // Finer fallback searches cover pockets missed by the first grid without repeating an array scan per frame.
        internal static IEnumerable<RelicSites.Site> Candidates(RelicPlan plan,int mapWidth,int mapHeight,int seed,int step)
        {
            if(step<1)throw new ArgumentOutOfRangeException(nameof(step));
            int spanX=mapWidth-plan.Width-RelicPlan.Margin*2,spanY=mapHeight-plan.Height-RelicPlan.Margin*2;
            if(spanX<0||spanY<0)yield break;
            int columns=(spanX+step-1)/step+1,rows=(spanY+step-1)/step+1;
            long count=(long)columns*rows;
            var random=new Random(seed);
            long index=(long)(random.NextDouble()*count),stride=Math.Max(1,(long)(random.NextDouble()*count));
            while(Gcd(stride,count)!=1)stride++;
            for(long n=0;n<count;n++,index=(index+stride)%count)
            {
                int x=RelicPlan.Margin+Math.Min(spanX,(int)(index%columns)*step);
                int y=RelicPlan.Margin+Math.Min(spanY,(int)(index/columns)*step);
                yield return new RelicSites.Site{X=x,Y=y};
            }
        }
        internal static bool ProtectedTile(ushort tile) => tile==14 || tile==42 || tile>=5&&tile<=11 || tile==20 || tile==21;
        internal static int Count(int seed) => new Random(seed).Next(1,4);
        // A separate, once-per-layer roll. Placement retries must not reroll this budget.
        internal static int MaintenanceCount(int seed)
        {
            // Mix all seed bits rather than taking another Random's first sample,
            // which correlates with the ordinary relay-count draw for nearby seeds.
            uint roll=unchecked((uint)seed ^ 0x4d719ac3u);
            roll^=roll>>16;roll=unchecked(roll*0x85ebca6bu);
            roll^=roll>>13;roll=unchecked(roll*0xc2b2ae35u);roll^=roll>>16;
            return roll/4294967296d<0.20 ? 1 : 0;
        }
        private static long Gcd(long a,long b) {while(b!=0){long t=a%b;a=b;b=t;}return a;}
    }
}
