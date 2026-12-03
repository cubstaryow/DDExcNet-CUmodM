using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    // One static background sprite per test facility. No colliders, lights, Update or network identity.
    // Its source is the host's completed manifest; joiners draw the same pixels without rerolling rooms.
    public sealed class RelicMaintenanceDecor : MonoBehaviour
    {
        private Texture2D _texture;
        private Sprite _sprite;
        private SpriteRenderer _renderer;
        internal static void Attach(GameObject root,WorldGeneration world,RelicInteriorTemplate template)
        {
            bool active=false;
            foreach(var entry in template.Rooms)
                if(entry is JObject room && room.Value<string>("style")=="maintenance") {active=true;break;}
            if(!active)return;
            var child=new GameObject("Maintenance wall panels");
            child.transform.SetParent(root.transform,false);
            var decor=child.AddComponent<RelicMaintenanceDecor>();
            try
            {
                var art=new RelicMaintenanceArt(template);
                decor._texture=new Texture2D(art.Width,art.Height,TextureFormat.RGBA32,false)
                    {name="Relay maintenance panels",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                decor._texture.SetPixels32(art.Paint());
                decor._texture.Apply(false,true);
                decor._sprite=Sprite.Create(decor._texture,new Rect(0,0,art.Width,art.Height),Vector2.zero,RelicMaintenanceArt.Scale);
                decor._renderer=child.AddComponent<SpriteRenderer>();
                decor._renderer.sharedMaterial=world.defaultMat;
                decor._renderer.sprite=decor._sprite;
                decor._renderer.sortingOrder=-997;
                decor.RefreshColor(world.GetBackgroundColor());
                RelicMaintenanceShell.Attach(root,world,template);
            }
            catch { Destroy(child);throw; }
        }
        internal void RefreshColor(Color color) {if(_renderer!=null)_renderer.color=color;}
        private void OnDestroy()
        {
            if(_sprite!=null)Destroy(_sprite);
            if(_texture!=null)Destroy(_texture);
        }
    }

}
