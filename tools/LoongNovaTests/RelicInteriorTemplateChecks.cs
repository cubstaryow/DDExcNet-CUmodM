using DDEN.LoongNova;
using Newtonsoft.Json.Linq;

internal static class RelicInteriorTemplateChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var original=new RelicInteriorTemplate
        {
            Id=Guid.NewGuid().ToString("N"),Layer=4,X=200,Y=300,Width=4,Height=3,Seed=445,
            Foreground=new ushort[]{65535,6,7,0,6,0,0,6,6,6,6,6},
            Background=new ushort[]{0,6,0,0,6,6,6,6,6,6,6,6},
            Rooms=new JArray(new JObject{["name"]="core",["x"]=1,["y"]=1,["width"]=2,["height"]=1,["damaged"]=false}),
            Entities=new JArray(new JObject{["id"]="LifePodLight",["x"]=2,["y"]=1,["support"]=2})
        };
        var wire=JObject.Parse(original.Pack().ToString());
        check(RelicInteriorTemplate.TryRead(wire,out var received),"A completed host template can cross JSON/network serialization");
        check(received.Id==original.Id&&received.X==200&&received.Y==300&&received.Layer==4&&received.Seed==445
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
        Reject(t=>t["width"]=65,"Oversized layouts cannot allocate an unlimited tilemap");
        Reject(t=>t["height"]=int.MaxValue,"Height overflow is rejected before cell-array allocation");
        Reject(t=>t["x"]=-1,"Negative world placement is invalid");
        Reject(t=>t["schema"]=2,"Unknown template schema is not guessed");
        Reject(t=>t["foreground"]=t.Value<string>("foreground").Substring(4),"Truncated foreground is rejected");
        Reject(t=>t["background"]=new string('!',32),"Invalid base64 is rejected without escaping the packet handler");
        Reject(t=>t["rooms"]=new JArray(Enumerable.Range(0,9).Select(i=>(JToken)new JObject())),"Room count is bounded");
        Reject(t=>t["entities"]=new JArray(Enumerable.Range(0,33).Select(i=>(JToken)new JObject())),"Entity manifest count is bounded");
        var outside=new RelicInteriorTemplate { Id=original.Id,Layer=0,Width=3,Height=3,Foreground=new ushort[9],Background=new ushort[9] };
        outside.Foreground[0]=65535;outside.Background[0]=6;
        check(!RelicInteriorTemplate.TryRead(outside.Pack(),out _),"Background cannot spill into terrain outside the declared module footprint");
        outside.Foreground[0]=42;outside.Background[0]=0;
        check(!RelicInteriorTemplate.TryRead(outside.Pack(),out _),"Unexpected terrain identifiers are rejected");
    }
}
