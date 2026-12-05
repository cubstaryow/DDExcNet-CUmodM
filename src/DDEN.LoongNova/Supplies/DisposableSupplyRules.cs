using System;
using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal static class DisposableSupplyRules
    {
        internal const string Id="dden.loongnova.disposable-supply-crate";
        internal const string AmmoPair="ammo-pair", AmpoulePair="ampoule-pair";
        // Independent, explicit station reward pool. Group weights are not multiplied by their item count.
        private static readonly ArsenalLootPool.Entry[] FixedRewards =
        {
            new ArsenalLootPool.Entry(Registration.BeltId,5),
            new ArsenalLootPool.Entry(Registration.DragonId,7),
            new ArsenalLootPool.Entry(Registration.WrenchId,4),
            new ArsenalLootPool.Entry(Registration.NutritionId,5),
            new ArsenalLootPool.Entry(Registration.SmelterId,5),
            new ArsenalLootPool.Entry(Registration.CellId,6),
            new ArsenalLootPool.Entry(MedicalCatalog.InjectorId,7),
            new ArsenalLootPool.Entry(Registration.GunId,1),
            new ArsenalLootPool.Entry(Registration.PickaxeId,10),
            new ArsenalLootPool.Entry(Registration.ShieldId,5),
            // 多槽储罐：与腰带/营养储备/熔构/护盾同档（同为可制作装备级），沿用同档权重 5。
            new ArsenalLootPool.Entry(FluidCatalog.Id,5)
        };
        private static readonly string[] Ampoules =
        {
            MedicalCatalog.MedicalId,MedicalCatalog.RegenerationId,MedicalCatalog.CirculationId,
            MedicalCatalog.AwakeningId,MedicalCatalog.ResilienceId
        };
        internal static IReadOnlyList<ArsenalLootPool.Entry> Candidates(Func<string,bool> registered)
        {
            var result=new List<ArsenalLootPool.Entry>();
            foreach(var entry in FixedRewards)
                if(registered(entry.Id) && (entry.Id!=MedicalCatalog.InjectorId || registered(MedicalCatalog.MedicalId)))result.Add(entry);
            bool ammo=false,ampoule=false;
            for(int i=0;i<LootRules.RoundCount;i++)ammo|=registered(LootRules.BonusRound(i));
            foreach(string id in Ampoules)ampoule|=registered(id);
            if(ammo)result.Add(new ArsenalLootPool.Entry(AmmoPair,4));
            if(ampoule)result.Add(new ArsenalLootPool.Entry(AmpoulePair,4));
            return result;
        }
        internal static IReadOnlyList<string> Contents(string selection,Func<string,bool> registered,Func<double> roll)
        {
            var result=new List<string>();
            if(selection==AmmoPair)
            {
                var weights=new double[LootRules.RoundCount];
                for(int i=0;i<weights.Length;i++)weights[i]=registered(LootRules.BonusRound(i))?1:0;
                for(int i=0;i<2;i++)
                {
                    string id=CannonSpawnWeights.Pick(roll(),weights);
                    if(id==null)return Array.Empty<string>();
                    result.Add(id);
                }
            }
            else if(selection==AmpoulePair)
            {
                var candidates=new List<ArsenalLootPool.Entry>();
                foreach(string id in Ampoules)if(registered(id))candidates.Add(new ArsenalLootPool.Entry(id,1));
                for(int i=0;i<2;i++)
                {
                    string id=Pick(candidates,roll());
                    if(id==null)return Array.Empty<string>();
                    result.Add(id);
                }
            }
            else foreach(var entry in FixedRewards)
                if(entry.Id==selection && registered(entry.Id)
                    && (entry.Id!=MedicalCatalog.InjectorId || registered(MedicalCatalog.MedicalId)))
                {result.Add(entry.Id);break;}
            return result;
        }
        internal static string Pick(IReadOnlyList<ArsenalLootPool.Entry> entries,double roll)
        {
            if(double.IsNaN(roll)||roll<0||roll>1||entries.Count==0)return null;
            double total=0;foreach(var entry in entries)total+=entry.Weight;
            double cursor=roll*total;
            foreach(var entry in entries){if(cursor<entry.Weight)return entry.Id;cursor-=entry.Weight;}
            return entries[entries.Count-1].Id;
        }
    }

    internal sealed class SingleSupplyOpening
    {
        private bool _busy, _opened;
        internal bool TryOpen<T>(Func<T> create, Action<T> prepare, Action<T> rollback, Action consume, out Exception error) where T : class
        {
            error = null;
            if (_busy || _opened) return false;
            _busy = true; T reward = null;
            try
            {
                reward = create();
                if (reward == null) throw new InvalidOperationException("No supply reward created");
                prepare(reward);
                consume(); _opened = true; return true;
            }
            catch (Exception failure)
            {
                error = failure;
                if (reward != null) try { rollback(reward); } catch { }
                return false;
            }
            finally { _busy = false; }
        }
    }
}
