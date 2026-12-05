using System.Reflection;
using DDEN.LoongNova;
using Newtonsoft.Json.Linq;
using UnityEngine;

internal static class VisualFitChecks
{
    internal static void Run(string path)
    {
        var data=JObject.Parse(File.ReadAllText(path));
        int checks=0,frames=0;
        void Check(bool ok,string message) { checks++;if(!ok)throw new Exception(message); }
        void Near(float actual,float expected,string message)=>Check(Math.Abs(actual-expected)<0.0001f,message);
        var fit=typeof(ExoVisualFit).GetMethod("Fit",BindingFlags.Static|BindingFlags.NonPublic);
        var names=new[]{"Head","UpTorso","DownTorso","UpArmF","DownArmF","HandF","UpArmB","DownArmB","HandB",
            "ThighF","CrusF","FootF","ThighB","CrusB","FootB"};
        Check(data.Properties().Select(p=>p.Name).OrderBy(n=>n).SequenceEqual(new[]{"dune","experiment","milky"}),"all three audited species supplied");
        foreach(var species in data.Properties())
        {
            var covered=new HashSet<string>();
            foreach(var frame in (JArray)species.Value)
            {
                var name=frame.Value<string>("limb"); if(!names.Contains(name))continue;
                Check(covered.Add(name),"one native frame for each limb: "+species.Name+"/"+name);
                float w=frame["rect"][0].Value<float>(),h=frame["rect"][1].Value<float>(),ppu=frame.Value<float>("ppu");
                var native=new Sprite { name=frame.Value<string>("sprite"),rect=new Rect(w,h),pixelsPerUnit=ppu,
                    pivot=new Vector2(frame["pivot"][0].Value<float>()*w,frame["pivot"][1].Value<float>()*h) };
                var limb=new GameObject().AddComponent<Limb>(); limb.name=name;
                limb.gameObject.AddComponent<SpriteRenderer>().sprite=native;
                // Deliberately asymmetric source pivot and an already non-unit scale expose accumulated fit bugs.
                var source=new Sprite { name="temporary-art",rect=new Rect(13,31),pixelsPerUnit=16,pivot=new Vector2(2,17) };
                var renderer=new GameObject().AddComponent<SpriteRenderer>(); renderer.sprite=source;
                renderer.transform.localScale=new Vector3(5,7,1); renderer.transform.localPosition=new Vector3(8,9,0.25f);
                if(name=="Head")ExoRegistration.Helmets[native.name]=source;
                fit.Invoke(null,new object[]{renderer,limb});
                var scale=renderer.transform.localScale; var offset=renderer.transform.localPosition;
                Near(scale.x*source.rect.size.x/source.pixelsPerUnit,w/ppu,"fit matches actual native width: "+species.Name+"/"+name);
                Near(scale.y*source.rect.size.y/source.pixelsPerUnit,h/ppu,"fit matches actual native height: "+species.Name+"/"+name);
                Near(offset.x+(source.rect.size.x*0.5f-source.pivot.x)/source.pixelsPerUnit*scale.x,
                    (w*0.5f-native.pivot.x)/ppu,"horizontal pivot aligned");
                Near(offset.y+(source.rect.size.y*0.5f-source.pivot.y)/source.pixelsPerUnit*scale.y,
                    (h*0.5f-native.pivot.y)/ppu,"vertical pivot aligned");
                Near(offset.z,0.25f,"sprite depth preserved");
                fit.Invoke(null,new object[]{renderer,limb});
                Near(renderer.transform.localScale.x,scale.x,"repeated fit does not multiply X scale");
                Near(renderer.transform.localScale.y,scale.y,"repeated fit does not multiply Y scale");
                Near(renderer.transform.localPosition.x,offset.x,"repeated fit does not accumulate X offset");
                Near(renderer.transform.localPosition.y,offset.y,"repeated fit does not accumulate Y offset");
                Check(renderer.transform.localScale.x>0 && renderer.transform.localScale.y>0,"fit introduces no extra mirror");
                frames++;
            }
            Check(covered.SetEquals(names),"all fifteen limb frames covered for "+species.Name);
        }
        Check(frames==45,"forty-five real body frames evaluated");
        Console.WriteLine($"PASS {checks} visual fit checks against {frames} audited native frames. Real fitting code with simulated transforms; no game rendering performed.");
    }
}
