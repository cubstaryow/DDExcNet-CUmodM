using CUCoreLib.Data;
using CUCoreLib.Registries;

namespace DDEN.LoongNova
{
    internal static partial class Registration
    {
        internal const string SupplyAccessCardId="dden.loongnova.supply-access-card";
        private static void RegisterSupplyAccessCard()
        {
            // Native watch values, verified offline. Item.GlobalItems is not initialized during early CCL registration.
            ItemRegistry.Register(SupplyAccessCardId,(ItemInfo)new CustomItemInfo
            {
                fullName=Text("supplyAccessCardName"),description=Text("supplyAccessCardDescription"),
                category="utility",tags="",weight=0.5f,value=20,
                rec=new Recognition(7),usable=false,destroyAtZeroCondition=false,
                DropPool=DropPool.None,WorldSpawnPerChunk=0
            },LoadSprite("supply-access-card.png","watch",preserveFrame:true),0);
        }
    }
}
