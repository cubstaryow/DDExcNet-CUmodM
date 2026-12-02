using System;
namespace DDEN.LoongNova
{
    internal static class SmelterRepairRules
    {
        internal static bool CanRepair(float condition) => !float.IsNaN(condition) && !float.IsInfinity(condition) && condition>0 && condition<0.5f;
        internal static bool TryRepair(float condition,out float result)
        { result=condition;if(!CanRepair(condition))return false;result=Math.Min(1,condition+0.5f);return true; }
    }
}
