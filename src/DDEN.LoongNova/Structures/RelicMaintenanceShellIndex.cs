using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    // Precomputed once; native chunk events never search unrelated rooms or empty plan cells.
    internal sealed class RelicMaintenanceShellIndex
    {
        internal int ChunkX,ChunkY,X,Y,Width,Height;
        internal readonly List<int> Cells=new List<int>();
        internal static List<RelicMaintenanceShellIndex> Build(RelicInteriorTemplate plan,int chunkSize)
        {
            if(chunkSize<=0)throw new ArgumentOutOfRangeException(nameof(chunkSize));
            var result=new List<RelicMaintenanceShellIndex>();
            var byChunk=new Dictionary<long,RelicMaintenanceShellIndex>();
            for(int i=0;i<plan.Foreground.Length;i++)
            {
                if(plan.Foreground[i]!=6)continue;
                int x=i%plan.Width,y=i/plan.Width,cx=(plan.X+x)/chunkSize,cy=(plan.Y+y)/chunkSize;
                long key=((long)cy<<32)|(uint)cx;
                if(!byChunk.TryGetValue(key,out var chunk))
                {
                    chunk=new RelicMaintenanceShellIndex {ChunkX=cx,ChunkY=cy,X=x,Y=y,Width=1,Height=1};
                    byChunk.Add(key,chunk);result.Add(chunk);
                }
                int right=Math.Max(chunk.X+chunk.Width,x+1),top=Math.Max(chunk.Y+chunk.Height,y+1);
                chunk.X=Math.Min(chunk.X,x);chunk.Y=Math.Min(chunk.Y,y);
                chunk.Width=right-chunk.X;chunk.Height=top-chunk.Y;chunk.Cells.Add(i);
            }
            return result;
        }
    }
}
