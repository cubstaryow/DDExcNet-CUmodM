using DDEN.LoongNova;
using Mono.Cecil;
using Newtonsoft.Json.Linq;
using UnityEngine;

internal static class MaintenanceArtChecks
{
    internal static void Run(Action<bool,string> check)
    {
        for(int seed=0;seed<512;seed++)
        {
            var plan=RelicPlan.Maintenance(seed);
            var template=Template(plan);
            var painter=new RelicMaintenanceArt(template);
            var background=painter.Paint();
            var repeated=new RelicMaintenanceArt(template).Paint();
            var shell=RelicMaintenanceShellArt.Paint(template);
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
        foreach(var room in plan.Rooms)template.Rooms.Add(new JObject{["name"]=room.Name,["x"]=room.X,["y"]=room.Y,
            ["width"]=room.Width,["height"]=room.Height,["damaged"]=room.Damaged,["style"]="maintenance",["mirrored"]=plan.Mirrored});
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
