using System.IO;
using UnityEngine;
using CUCoreLib.Data;
using CUCoreLib.Registries;
namespace DDEN.LoongNova
{
    internal static partial class Registration
    {
        internal const string NutritionId="dden.loongnova.life-support-converter";
        private static void RegisterNutrition()
        {
            // The artist's placeholder is intentionally fully transparent. Unlike LoadSprite,
            // accept an empty alpha frame without treating it as a module initialization failure.
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
            using(var stream=Resource("Resources/images/life-support-converter.png"))
            using(var bytes=new MemoryStream())
            {
                stream.CopyTo(bytes);
                if(!texture.LoadImage(bytes.ToArray()))throw new InvalidDataException("life-support-converter.png");
            }
            texture.filterMode=FilterMode.Point;texture.wrapMode=TextureWrapMode.Clamp;
            var sprite=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(0.5f,0.5f),texture.width/(48f/18));
            var info=new CustomItemInfo
            {
                fullName=Text("nutritionName"),description=Text("nutritionDescription"),category="utility",tags="",
                weight=1.5f,usable=true,ignoreDepression=true,destroyAtZeroCondition=false,rotSpeed=0,
                untradeable=false,value=25,DropPool=DropPool.None,WorldSpawnPerChunk=0,useAction=NutritionConverter.Use
            };
            info.AddSpawnComponent<NutritionConverter>();
            ItemRegistry.Register(NutritionId,(ItemInfo)info,sprite,0);
            var dragon=LoadSprite("dragon_cloud.png","turbulentcrystalshard",preserveFrame:true);
            var moodleIcon=Sprite.Create(dragon.texture,dragon.rect,new Vector2(0.5f,0.5f),
                Mathf.Max(dragon.rect.width,dragon.rect.height)/0.32f);
            MoodleRegistry.RegisterBody<NutritionSatisfied>((body,status)=>status.Remaining<=0?null:new StatusMoodleDefinition
            {
                IconSprite=moodleIcon,Intensity=0,Name=Text("satisfiedName"),
                Description=Text("satisfiedDescription"),Important=false
            });
        }
    }
}
