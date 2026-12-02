using System;
namespace DDEN.LoongNova
{
    internal static class NutritionQualityRules
    {
        internal static float Recover(float value,float seconds) => value>=100?value:Math.Min(100,value+0.1f*Math.Max(0,seconds));
        internal static float Weight(float offset,float seconds) => offset>=0?offset:Math.Min(0,offset+0.02f*Math.Max(0,seconds));
    }
}
