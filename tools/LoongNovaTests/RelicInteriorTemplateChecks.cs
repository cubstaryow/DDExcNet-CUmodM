using DDEN.LoongNova;
using Newtonsoft.Json.Linq;

internal static class RelicInteriorTemplateChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var original=new RelicInteriorTemplate
        {
            Id=Guid.NewGuid().ToString("N"),IsMaintenance=true,Layer=4,X=200,Y=300,Width=4,Height=3,Seed=445,
            Foreground=new ushort[]{65535,6,7,0,6,3,34,35,6,6,6,6},
            Background=new ushort[]{0,6,0,0,6,6,6,6,6,6,6,6},
            Rooms=new JArray(new JObject{["name"]="core",["x"]=1,["y"]=1,["width"]=2,["height"]=1,["damaged"]=false}),
            Entities=new JArray(new JObject{["id"]="containercrate",["x"]=2,["y"]=1,["support"]=0,["elevation"]=3.25f,["rotation"]=0},
                new JObject{["id"]="dropcapsule",["x"]=2,["y"]=1,["support"]=0,["elevation"]=0,["rotation"]=0})
        };
        var wire=JObject.Parse(original.Pack().ToString());
        check(RelicInteriorTemplate.TryRead(wire,out var received),"A completed host template can cross JSON/network serialization");
        check(received.Id==original.Id&&received.IsMaintenance&&received.X==200&&received.Y==300&&received.Layer==4&&received.Seed==445
            &&received.Foreground.SequenceEqual(original.Foreground)&&received.Background.SequenceEqual(original.Background)
            &&JToken.DeepEquals(received.Rooms,original.Rooms)&&JToken.DeepEquals(received.Entities,original.Entities),
            "Guests receive exact foreground/background and entity sockets without rerolling a seed or requiring local module definitions");
        original.Foreground[1]=7;original.Rooms[0]["name"]="changed";
        check(received.Foreground[1]==6&&received.Rooms[0].Value<string>("name")=="core","Received template owns immutable snapshot copies of host state");
        void Reject(Action<JObject> mutate,string label)
        {
            var bad=(JObject)wire.DeepClone();mutate(bad);
            check(!RelicInteriorTemplate.TryRead(bad,out _),label);
        }
        Reject(t=>t["width"]=RelicInteriorTemplate.MaximumWidth+1,"Oversized layouts cannot allocate an unlimited tilemap");
        Reject(t=>t["height"]=int.MaxValue,"Height overflow is rejected before cell-array allocation");
        Reject(t=>t["x"]=-1,"Negative world placement is invalid");
        Reject(t=>t["schema"]=2,"Unknown template schema is not guessed");
        Reject(t=>t["kind"]="unknown","Unknown facility kind is rejected instead of being silently relabeled");
        var legacy=(JObject)wire.DeepClone();legacy.Remove("kind");
        check(RelicInteriorTemplate.TryRead(legacy,out var legacyRelay)&&!legacyRelay.IsMaintenance,
            "An old normal-relay manifest remains a relay when no explicit facility kind was saved");
        legacy["rooms"][0]["style"]="maintenance";
        check(RelicInteriorTemplate.TryRead(legacy,out var legacyFacility)&&legacyFacility.IsMaintenance,
            "An old command-generated maintenance manifest recovers its identity from the saved art style");
        legacy["kind"]="relay";
        check(RelicInteriorTemplate.TryRead(legacy,out var reskinnedRelay)&&!reskinnedRelay.IsMaintenance,
            "A normal relay can reuse maintenance wall art without becoming a large facility marker");
        Reject(t=>t["foreground"]=t.Value<string>("foreground").Substring(4),"Truncated foreground is rejected");
        Reject(t=>t["background"]=new string('!',32),"Invalid base64 is rejected without escaping the packet handler");
        Reject(t=>t["rooms"]=new JArray(Enumerable.Range(0,RelicInteriorTemplate.MaximumRooms+1).Select(i=>(JToken)new JObject())),"Room count is bounded");
        Reject(t=>t["entities"]=new JArray(Enumerable.Range(0,RelicInteriorTemplate.MaximumEntities+1).Select(i=>(JToken)new JObject())),"Entity manifest count is bounded");
        var maximum=new RelicInteriorTemplate{Id=Guid.NewGuid().ToString("N"),Layer=4,X=100,Y=200,Seed=512,
            Width=RelicInteriorTemplate.MaximumWidth,Height=RelicInteriorTemplate.MaximumHeight};
        maximum.Foreground=Enumerable.Repeat((ushort)6,maximum.Width*maximum.Height).ToArray();
        maximum.Background=Enumerable.Repeat((ushort)6,maximum.Foreground.Length).ToArray();
        for(int i=0;i<RelicInteriorTemplate.MaximumRooms;i++)maximum.Rooms.Add(new JObject{["name"]="stores",["x"]=i,["y"]=1,
            ["width"]=8,["height"]=8,["style"]="maintenance",["mirrored"]=true,["damaged"]=false});
        for(int i=0;i<RelicInteriorTemplate.MaximumEntities;i++)maximum.Entities.Add(new JObject{["id"]="containercrate",["x"]=i,["y"]=1,["support"]=0});
        var maximumWire=maximum.Pack().ToString(Newtonsoft.Json.Formatting.None);
        check(RelicInteriorTemplate.TryRead(JObject.Parse(maximumWire),out var largest)
            &&largest.Foreground.SequenceEqual(maximum.Foreground)&&largest.Background.SequenceEqual(maximum.Background)
            &&JToken.DeepEquals(largest.Rooms,maximum.Rooms)&&JToken.DeepEquals(largest.Entities,maximum.Entities),
            "The full maximum width, height, room count and entity count fit together and retain every cell and metadata entry");
        check(System.Text.Encoding.UTF8.GetByteCount(maximumWire)<=96*1024,
            "Even a maximally populated facility manifest stays within the 96KiB JSON serialization budget");
        RelicInteriorTemplate Oversized(int width,int height)=>new RelicInteriorTemplate{Id=maximum.Id,Width=width,Height=height,
            Foreground=new ushort[width*height],Background=new ushort[width*height]};
        check(!RelicInteriorTemplate.TryRead(Oversized(maximum.Width+1,maximum.Height).Pack(),out _)
            &&!RelicInteriorTemplate.TryRead(Oversized(maximum.Width,maximum.Height+1).Pack(),out _),
            "Width and height limits reject otherwise correctly sized cell arrays just beyond the boundary");
        var outside=new RelicInteriorTemplate { Id=original.Id,Layer=0,Width=3,Height=3,Foreground=new ushort[9],Background=new ushort[9] };
        outside.Foreground[0]=65535;outside.Background[0]=6;
        check(!RelicInteriorTemplate.TryRead(outside.Pack(),out _),"Background cannot spill into terrain outside the declared module footprint");
        outside.Foreground[0]=42;outside.Background[0]=0;
        check(!RelicInteriorTemplate.TryRead(outside.Pack(),out _),"Unexpected terrain identifiers are rejected");
    }
}
