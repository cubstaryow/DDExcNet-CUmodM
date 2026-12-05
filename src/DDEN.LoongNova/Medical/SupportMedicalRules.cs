using System;
namespace DDEN.LoongNova
{
    internal static class SupportMedicalRules
    {
        internal const float CirculationComaSeconds=60,AwakeningSleepSeconds=90;
        internal const float CirculationSeconds=60,AwakeningSeconds=180,AwakeFloor=80;
        internal static float FaceBlood(float field) => Math.Max(-100,(field+100)*0.95f-100);
        internal static float Brain(float health) => health>=100?health:Math.Min(100,health+10);
    }
}
