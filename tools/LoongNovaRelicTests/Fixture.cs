using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.IO;
using Newtonsoft.Json.Linq;
using DDEN.LoongNova;
using HarmonyLib;
using UnityEngine;

internal static class Fixture
{
    private static int _checks;
    private static void Check(bool ok,string label) { _checks++; if(!ok)throw new Exception(label); }
    private static int Main()
    {
        try
        {
            var harmony=new Harmony("offline.relic.batch");
            harmony.PatchAll(typeof(MockMp)); harmony.PatchAll(typeof(RelicPlacementBatch));
            var world=new WorldGeneration();var other=new WorldGeneration();
            world.SetBlock(new Vector2Int(1,1),5);
            Check(world.Refreshes==1 && UtilityNativeSync.Pending.Count==1,"Outside placement native refresh and MP queue remain unchanged");
            RelicPlacementBatch.Begin(world);
            Check(UtilityNativeSync.Delivered==1 && UtilityNativeSync.Pending.Count==0,"Begin flushes pre-existing MP changes before starting a bounded batch");
            for(int x=0;x<18;x++)for(int y=0;y<12;y++)world.SetBlock(new Vector2Int(x,y),5);
            Check(world.Refreshes==1,"No per-cell tilemap rebuild during placement");
            other.SetBlock(new Vector2Int(2,2),5);
            Check(other.Refreshes==1,"Unrelated worlds keep normal updates even inside a placement scope");
            RelicPlacementBatch.End();
            Check(UtilityNativeSync.Dropped==0 && UtilityNativeSync.Delivered==218,"All 216 structure cells and two ordinary edits are delivered without the 96-entry MP cap dropping any");
            Check(world.Refreshes==2,"A chunk touched by many cells rebuilds only once at end");
            int flushes=UtilityNativeSync.Flushes;
            RelicPlacementBatch.End();
            Check(UtilityNativeSync.Flushes==flushes,"Ending an inactive scope has no network side effects");
            RelicPlacementBatch.Begin(world);
            try { world.SetBlock(new Vector2Int(40,40),5);throw new InvalidOperationException(); }
            catch(InvalidOperationException) { }
            finally { RelicPlacementBatch.End(); }
            world.SetBlock(new Vector2Int(45,45),5);
            Check(world.Refreshes==4,"Failure cleanup releases batching; later normal edits rebuild immediately");
            Check(UtilityNativeSync.MaxPending<=32,"Structure packets stay bounded well below native capacity");
            UtilityNativeSync.FlushBlocks();
            var plans = new List<RelicPlan> { new RelicPlan(JObject.Parse(File.ReadAllText("src/DDEN.LoongNova/Structures/relay-rooms.json")), 17) };
            var scales = new Dictionary<int, RelicPlan>();
            for (int seed = 0; seed < 256; seed++)
            {
                var candidate = RelicPlan.Maintenance(seed);
                if (!scales.ContainsKey(candidate.Rooms.Count)) scales.Add(candidate.Rooms.Count, candidate);
            }
            Check(scales.ContainsKey(6) && scales.ContainsKey(10) && scales.ContainsKey(15),
                "Minimum, medium and maximum chamber counts are available to the real batching checks");
            foreach (int count in new[] { 6, 10, 15 }) plans.Add(scales[count]);
            foreach (var plan in plans)
            {
            int before = UtilityNativeSync.Delivered;
            var writes = new HashSet<Vector2Int>();
            for (int phase = 0; phase < 3; phase++)
            for (int start = 0; start < plan.Tiles.Length; start += RelicPlan.CellsPerFrame)
            {
                RelicPlacementBatch.Begin(world);
                int count = 0;
                plan.WriteFrame(phase, start, (x,y,tile) =>
                {
                    var cell = new Vector2Int(x,y);
                    if (!writes.Add(cell)) throw new Exception("A cell must not have ordering-dependent updates");
                    count++;
                    world.SetBlock(cell, tile);
                });
                RelicPlacementBatch.End();
                Check(count <= RelicPlan.CellsPerFrame, "Per-frame terrain work is bounded");
                Check(UtilityNativeSync.Pending.Count == 0, "Every generation frame drains native terrain updates before yielding");
                int refreshes = other.Refreshes;
                other.SetBlock(new Vector2Int(-1,-1), 0);
                Check(other.Refreshes == refreshes + 1, "No generation scope leaks into interleaved ordinary frames");
            }
            UtilityNativeSync.FlushBlocks();
            bool identical = true;
            foreach (int i in plan.Footprint)
            {
                var cell = new Vector2Int(i % plan.Width,i / plan.Width);
                identical &= UtilityNativeSync.Replica.TryGetValue(cell,out var tile) && tile == plan.Tiles[i];
            }
            Check(identical && UtilityNativeSync.Dropped == 0,"Client replica receives every solid/air cell of the complete large schematic, including interleaved frames");
            Check(writes.Count == plan.Footprint.Count, "Untouched terrain outside the modules is never sent");
            Check(UtilityNativeSync.MaxPending <= 32 && UtilityNativeSync.Delivered-before >= plan.Footprint.Count,"Station cannot overflow the native 96-entry queue");
            }
            harmony.UnpatchSelf();Console.WriteLine("PASS "+_checks+" real HarmonyX relic placement batching checks");return 0;
        }
        catch(Exception error){Console.Error.WriteLine(error);return 1;}
    }
}
public class WorldGeneration
{
    public int Refreshes;
    [MethodImpl(MethodImplOptions.NoInlining)] public void SetBlock(Vector2Int pos,ushort block) => UpdateChunk(new Vector2Int(pos.x/32,pos.y/32));
    [MethodImpl(MethodImplOptions.NoInlining)] public void UpdateChunk(Vector2Int chunk) => Refreshes++;
}
[HarmonyPatch(typeof(WorldGeneration),nameof(WorldGeneration.SetBlock))]
internal static class MockMp
{
    [HarmonyPrefix] private static void Prefix(Vector2Int pos, ushort block)
    {
        if(UtilityNativeSync.Pending.Count>=96){UtilityNativeSync.Dropped++;return;}
        UtilityNativeSync.Pending.Add(pos);
        UtilityNativeSync.Values.Add(block);
        UtilityNativeSync.MaxPending=Math.Max(UtilityNativeSync.MaxPending,UtilityNativeSync.Pending.Count);
    }
}
namespace UnityEngine
{
    public struct Vector2Int : IEquatable<Vector2Int>
    {
        public int x,y;
        public Vector2Int(int x,int y){this.x=x;this.y=y;}
        public bool Equals(Vector2Int p)=>x==p.x&&y==p.y;
        public override bool Equals(object obj)=>obj is Vector2Int p&&Equals(p);
        public override int GetHashCode()=>x*397^y;
    }
}
namespace DDEN.LoongNova
{
    internal static class UtilityNativeSync
    {
        internal static readonly List<Vector2Int> Pending=new List<Vector2Int>();
        internal static readonly List<ushort> Values = new List<ushort>();
        internal static readonly Dictionary<Vector2Int,ushort> Replica = new Dictionary<Vector2Int,ushort>();
        internal static int Delivered,Dropped,Flushes,MaxPending;
        internal static void FlushBlocks()
        {
            Flushes++; Delivered+=Pending.Count;
            for(int i=0;i<Pending.Count;i++) Replica[Pending[i]] = Values[i];
            Pending.Clear(); Values.Clear();
        }
    }
}
