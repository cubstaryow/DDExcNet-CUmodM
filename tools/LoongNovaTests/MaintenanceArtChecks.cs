using DDEN.LoongNova;
using Mono.Cecil;
using Newtonsoft.Json.Linq;
using UnityEngine;

internal static class MaintenanceArtChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var relayRooms=JObject.Parse("{ 'modules': [ { 'name':'medical','chance':1 }, { 'name':'stores','chance':1 }, { 'name':'canteen','chance':1 }, { 'name':'engineering','chance':1 }, { 'name':'archive','chance':1 } ] }");
        var plans=Enumerable.Range(0,128).Select(RelicPlan.Maintenance)
            .Concat(Enumerable.Range(0,32).Select(seed=>new RelicPlan(relayRooms,seed)));
        foreach(var plan in plans)
        {
            int seed=plan.Seed;
            var template=Template(plan);
            var painter=new RelicMaintenanceArt(template);
            var background=painter.Paint();
            var repeated=new RelicMaintenanceArt(template).Paint();
            var shell=RelicMaintenanceShellArt.Paint(template);
            if(!plan.IsMaintenance)
            {
                check(template.Rooms.All(room=>room["style"]==null),
                    "Existing relay manifests retain their identity without maintenance tags; seed="+seed);
                foreach(var room in template.Rooms)room["style"]="maintenance";
                check(background.SequenceEqual(new RelicMaintenanceArt(template).Paint()),
                    "Legacy tag-free relays receive the same chamber artwork as the new facility; seed="+seed);
                foreach(JObject room in template.Rooms)room.Remove("style");
            }
            check(background.SequenceEqual(repeated)&&shell.SequenceEqual(RelicMaintenanceShellArt.Paint(template)),
                "The same authoritative template paints identical background and armor pixels; seed="+seed);
            bool wallMask=true,shellMask=true;
            for(int y=0;y<painter.Height;y++)for(int x=0;x<painter.Width;x++)
            {
                int tile=y/RelicMaintenanceArt.Scale*plan.Width+x/RelicMaintenanceArt.Scale;
                int pixel=y*painter.Width+x;
                wallMask&=(template.Background[tile]!=0)==(background[pixel].a!=0);
                shellMask&=(template.Foreground[tile]==6)==(shell[pixel].a!=0);
            }
            check(wallMask,"Decorated walls cannot cross windows, openings or untouched background; seed="+seed);
            check(shellMask,"Foreground armor covers only actual solid tiles, never air, glass or untouched terrain; seed="+seed);
            var current=(Color32[])shell.Clone();
            foreach(int tile in plan.Footprint.Where(i=>plan.Tiles[i]==6))
                RelicMaintenanceShellArt.SetCellVisibility(current,shell,painter.Width,tile%plan.Width,tile/plan.Width,false);
            check(current.All(pixel=>pixel.a==0),
                "Removing every original solid tile clears every armor pixel, preventing false walls after destruction; seed="+seed);
            foreach(int tile in plan.Footprint.Where(i=>plan.Tiles[i]==6))
                RelicMaintenanceShellArt.SetCellVisibility(current,shell,painter.Width,tile%plan.Width,tile/plan.Width,true);
            check(current.SequenceEqual(shell),
                "Later native terrain arrival or rebuilding restores the original armor exactly; seed="+seed);
            foreach(int offset in new[]{0,1,31,63,64,65,127})
            {
                template.X=offset;template.Y=129-offset;
                var chunks=RelicMaintenanceShellIndex.Build(template,64);
                var assigned=chunks.SelectMany(chunk=>chunk.Cells).ToArray();
                var solid=plan.Footprint.Where(i=>plan.Tiles[i]==6).ToHashSet();
                check(assigned.Length==solid.Count&&assigned.ToHashSet().SetEquals(solid),
                    "Every solid armor tile belongs to exactly one native chunk, regardless of world alignment; seed="+seed);
                check(chunks.All(chunk=>chunk.Width is >0 and <=64&&chunk.Height is >0 and <=64
                    &&chunk.Cells.All(i=>
                    {
                        int x=i%plan.Width,y=i/plan.Width;
                        return (template.X+x)/64==chunk.ChunkX&&(template.Y+y)/64==chunk.ChunkY
                            &&x>=chunk.X&&x<chunk.X+chunk.Width&&y>=chunk.Y&&y<chunk.Y+chunk.Height;
                    })
                    &&chunk.X==chunk.Cells.Min(i=>i%plan.Width)&&chunk.Y==chunk.Cells.Min(i=>i/plan.Width)
                    &&chunk.X+chunk.Width==chunk.Cells.Max(i=>i%plan.Width)+1
                    &&chunk.Y+chunk.Height==chunk.Cells.Max(i=>i/plan.Width)+1),
                    "Chunk indexes use the correct native coordinates and tightly bounded local armor patches; seed="+seed);
            }
        }
    }

    internal static void Inspect(AssemblyDefinition assembly,Action<bool,string> check)
    {
        var shell=assembly.MainModule.Types.Single(t=>t.Name=="RelicMaintenanceShell");
        check(!shell.Methods.Any(m=>m.Name is "Update" or "FixedUpdate" or "LateUpdate"),
            "Maintenance armor reacts to native terrain events instead of polling on every frame");
        check(shell.Methods.Single(m=>m.Name=="OnDestroy").Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="RemoveListener"),
            "Destroying a maintenance armor renderer removes its native terrain listeners");
    }

    private static RelicInteriorTemplate Template(RelicPlan plan)
    {
        var template=new RelicInteriorTemplate{Seed=plan.Seed,Width=plan.Width,Height=plan.Height,
            Foreground=(ushort[])plan.Tiles.Clone(),Background=new ushort[plan.Tiles.Length]};
        foreach(int i in plan.Footprint)
        {
            int x=i%plan.Width,y=i/plan.Width;
            bool opening=plan.Tiles[i]==0&&(x==0||y==0||x==plan.Width-1||y==plan.Height-1
                ||plan.At(x-1,y)==RelicPlan.Keep||plan.At(x+1,y)==RelicPlan.Keep
                ||plan.At(x,y-1)==RelicPlan.Keep||plan.At(x,y+1)==RelicPlan.Keep);
            if(!opening&&plan.Tiles[i]!=7)template.Background[i]=6;
        }
        foreach(var room in plan.Rooms)
        {
            var entry=new JObject{["name"]=room.Name,["x"]=room.X,["y"]=room.Y,
                ["width"]=room.Width,["height"]=room.Height,["damaged"]=room.Damaged};
            if(plan.IsMaintenance){entry["style"]="maintenance";entry["mirrored"]=plan.Mirrored;}
            template.Rooms.Add(entry);
        }
        foreach(var entity in plan.Entities)template.Entities.Add(new JObject{["id"]=entity.Id,["x"]=entity.X,["y"]=entity.Y});
        return template;
    }
}

// Pixel-only boundary: the linked painters perform no Unity calls or scene access.
namespace UnityEngine
{
    public readonly struct Color32 : IEquatable<Color32>
    {
        public readonly byte r,g,b,a;
        public Color32(byte red,byte green,byte blue,byte alpha){r=red;g=green;b=blue;a=alpha;}
        public bool Equals(Color32 other)=>r==other.r&&g==other.g&&b==other.b&&a==other.a;
        public override bool Equals(object obj)=>obj is Color32 other&&Equals(other);
        public override int GetHashCode()=>HashCode.Combine(r,g,b,a);
    }
}
