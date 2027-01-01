using HarmonyLib;
using UnityEngine;
namespace DDEN.LoongNova
{
    // Scope the frame override to this one moodle's creation; all other native backgrounds remain shared.
    [HarmonyPatch(typeof(MoodleManager),nameof(MoodleManager.AddMoodle))]
    internal static class NutritionMoodleFrame
    {
        private static Sprite _square;
        internal struct Frame { internal Sprite[] Icons; internal Sprite Original; internal int Index; }
        [HarmonyPrefix]
        private static void Before(MoodleManager __instance,int intensity,string name,out Frame __state)
        {
            __state=default;
            var icons=__instance.backgroundIcons;
            if(name!=Registration.Text("satisfiedName") || icons==null || intensity<0 || intensity>=icons.Length)return;
            var original=icons[intensity];
            if(!original)return;
            if(!_square)
            {
                int size=Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(original.rect.width,original.rect.height)),8,256);
                var texture=new Texture2D(size,size,TextureFormat.RGBA32,false);
                var pixels=new Color32[size*size];
                for(int y=0;y<size;y++)for(int x=0;x<size;x++)
                {
                    int edge=System.Math.Min(System.Math.Min(x,y),System.Math.Min(size-1-x,size-1-y));
                    pixels[y*size+x]=edge==0?new Color32(0,0,0,255):edge<=2?new Color32(255,255,255,255):new Color32(12,16,18,220);
                }
                texture.SetPixels32(pixels);texture.Apply();texture.filterMode=FilterMode.Point;
                _square=Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(0.5f,0.5f),original.pixelsPerUnit);
            }
            __state=new Frame{Icons=icons,Index=intensity,Original=original};icons[intensity]=_square;
        }
        [HarmonyFinalizer]
        private static void Restore(Frame __state)
        { if(__state.Icons!=null)__state.Icons[__state.Index]=__state.Original; }
        internal static void Dispose()
        {
            if(!_square)return;
            var texture=_square.texture;Object.Destroy(_square);Object.Destroy(texture);_square=null;
        }
    }
}
