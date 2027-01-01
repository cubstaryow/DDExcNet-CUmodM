using System.IO;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class RelicCoreSprite
    {
        private static Sprite _sprite;
        internal static Sprite Load(Sprite reference)
        {
            if(_sprite!=null)return _sprite;
            const string path="Resources/images/relic-relay-core.png";
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false)
            { name="LoongNova relay core",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp };
            using(var stream=ContentResources.Open(typeof(RelicCoreSprite).Assembly,path))
            using(var bytes=new MemoryStream())
            {
                stream.CopyTo(bytes);
                if(!texture.LoadImage(bytes.ToArray()))
                { Object.Destroy(texture);throw new InvalidDataException(path); }
            }
            // Fit the repaint inside the native 5x4 frame. A narrower repaint must not grow taller
            // and intersect the ceiling; retain alpha padding and never resample user pixels.
            float width=reference!=null?reference.rect.width/reference.pixelsPerUnit:5f;
            float height=reference!=null?reference.rect.height/reference.pixelsPerUnit:4f;
            Vector2 pivot=reference!=null?new Vector2(reference.pivot.x/reference.rect.width,reference.pivot.y/reference.rect.height):new Vector2(0.5f,0.5f);
            _sprite=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),pivot,Mathf.Max(texture.width/width,texture.height/height));
            _sprite.name="LoongNova relay core";
            return _sprite;
        }
    }
}
