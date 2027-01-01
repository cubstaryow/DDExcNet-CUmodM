using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal static class RelayMaterialRules
    {
        internal const int Amount=6;
        internal const int PermissionCrates=2;
        private static readonly string[] Ids={Registration.MatterId,Registration.ComputeChipId,Registration.EnergyComponentId,
            Registration.QuantumRegisterId,Registration.ElectromagneticDriveId};
        private static readonly int[] Weights={4,3,3,2,2};
        internal static string Pick(float roll)
        {
            double cursor=Math.Max(0,Math.Min(1,roll))*14;
            for(int i=0;i<Weights.Length;i++){cursor-=Weights[i];if(cursor<0)return Ids[i];}
            return Ids[Ids.Length-1];
        }
        internal static bool Prepare<T>(Func<float> random,Func<string,T> spawn,Action<T> rollback,out List<T> rewards,bool permissionRewards=false) where T:class
        {
            rewards=new List<T>(Amount);
            try
            {
                for(int i=0;i<Amount;i++)
                {
                    var reward=spawn(Pick(random()));
                    if(reward==null)throw new InvalidOperationException("Relay reward creation failed");
                    rewards.Add(reward);
                }
                if(permissionRewards)
                    for(int i=0;i<PermissionCrates;i++)
                    {
                        var crate=spawn(DisposableSupplyRules.Id);
                        if(crate==null)throw new InvalidOperationException("Relay supply crate creation failed");
                        rewards.Add(crate);
                    }
                if(permissionRewards&&random()<0.5f)
                {
                    var dragon=spawn(Registration.DragonId);
                    if(dragon==null)throw new InvalidOperationException("Relay bonus creation failed");
                    rewards.Add(dragon);
                }
                return true;
            }
            catch
            {
                foreach(var reward in rewards)rollback(reward);
                rewards.Clear();return false;
            }
        }
    }
}
