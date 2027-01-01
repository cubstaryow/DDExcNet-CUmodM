using System.Collections.Generic;

namespace DDEN.LoongNova
{
    internal static class BalancedRecipes
    {
        internal static IEnumerable<Recipe> Create()
        {
            yield return new Recipe
            {
                INT=18,category=(Recipes.RecipeCategory)1,
                result=new RecipeResult{id=Registration.NutritionId,amount=1,resultCondition=0},
                items=new List<RecipeItem>
                {
                    Material(Registration.ComputeChipId),Material(Registration.QuantumRegisterId),
                    Material(Registration.MatterId),Material(Registration.MatterId),
                    Material("flexiglass"),Material("flexiglass"),Material("titaniumsheet"),Material("titaniumsheet"),Material("charcoal"),
                    Material("bundleofwires"),Material("bundleofwires"),
                    new RecipeItem(DragonizationRules.Cost(100))
                    {quality=new CraftingQuality(Registration.DragonQuality,100),destroyItem=false}
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.ShieldId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material("titaniumslab"), Material("titaniumslab"), Material("titaniumslab"),
                    Material(SpatialCatalog.ComponentId), Material(Registration.ElectromagneticDriveId),
                    Material(Registration.ComputeChipId),
                    new RecipeItem(DragonizationRules.Cost(200))
                    { quality = new CraftingQuality(Registration.DragonQuality, 200), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.ComputeChipId, amount = 2, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material("circuitboard"),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material(Registration.MatterId),
                    new RecipeItem(DragonizationRules.Cost(100))
                    { quality = new CraftingQuality(Registration.DragonQuality, 100), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.EnergyComponentId, amount = 2, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    new RecipeItem(ArsenalRecipes.BatteryMinimum) { specific = true, specificId = "largebattery", destroyItem = true },
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("plasticchunk"),
                    Material("plasticchunk"),
                    Material("titaniumsheet"),
                    Fluid(20),
                    Material(Registration.MatterId),
                    new RecipeItem(DragonizationRules.Cost(100))
                    { quality = new CraftingQuality(Registration.DragonQuality, 100), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.QuantumRegisterId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material(Registration.ComputeChipId),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("flexiglass"),
                    Material("flexiglass"),
                    Material(SpatialCatalog.MembraneId),
                    new RecipeItem(DragonizationRules.Cost(100))
                    { quality = new CraftingQuality(Registration.DragonQuality, 100), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.ElectromagneticDriveId, amount = 2, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("bundleofwires"),
                    Material("processedcopper"),
                    Material("processedcopper"),
                    Material("titaniumrod"),
                    Material("titaniumrod"),
                    Material(Registration.ComputeChipId),
                    Material(Registration.MatterId),
                    new RecipeItem(DragonizationRules.Cost(100))
                    { quality = new CraftingQuality(Registration.DragonQuality, 100), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.CellId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material(Registration.EnergyComponentId),
                    Material(Registration.ComputeChipId),
                    Material("flexiglass"),
                    Material(Registration.MatterId),
                    new RecipeItem(DragonizationRules.Cost(100))
                    { quality = new CraftingQuality(Registration.DragonQuality, 100), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.GunId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material("rifle"),
                    Material(Registration.EnergyComponentId),
                    Material(Registration.ComputeChipId),
                    Material(Registration.ElectromagneticDriveId),
                    Material(Registration.MatterId),
                    Material(Registration.MatterId),
                    new RecipeItem(DragonizationRules.Cost(200))
                    { quality = new CraftingQuality(Registration.DragonQuality, 200), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.ChargeGunId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material("rifle"),
                    Material(Registration.ElectromagneticDriveId),
                    Material(Registration.ElectromagneticDriveId),
                    Material(Registration.ComputeChipId),
                    Material(Registration.ComputeChipId),
                    Material(Registration.EnergyComponentId),
                    Material("titaniumslab"),
                    Material("flexiglass"),
                    Material("titaniumrod"),
                    new RecipeItem(DragonizationRules.Cost(200))
                    { quality = new CraftingQuality(Registration.DragonQuality, 200), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.BeltId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material("belt"),
                    Material(Registration.ElectromagneticDriveId),
                    Material(Registration.ElectromagneticDriveId),
                    Material(Registration.EnergyComponentId),
                    Material(Registration.ComputeChipId),
                    Material("flexiglass"),
                    Material("flexiglass"),
                    Material(Registration.QuantumRegisterId),
                    new RecipeItem(DragonizationRules.Cost(200))
                    { quality = new CraftingQuality(Registration.DragonQuality, 200), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)2,
                result = new RecipeResult { id = MedicalCatalog.InjectorId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material("pistol"),
                    Material("syringe"),
                    Material(Registration.ComputeChipId),
                    Material("flexiglass"),
                    new RecipeItem(DragonizationRules.Cost(100))
                    { quality = new CraftingQuality(Registration.DragonQuality, 100), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 24, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.TacticalGogglesId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material("autozoomgoggles"),
                    Material(Registration.ComputeChipId),
                    Material(Registration.ComputeChipId),
                    Material(Registration.QuantumRegisterId),
                    Material(Registration.QuantumRegisterId),
                    Material("flexiglass"),
                    Material(Registration.EnergyComponentId),
                    new RecipeItem(DragonizationRules.Cost(200))
                    { quality = new CraftingQuality(Registration.DragonQuality, 200), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = SpatialCatalog.CrateId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material(SupplyCrateRules.OpenId),
                    Material(SpatialCatalog.ComponentId),
                    Material(SpatialCatalog.ComponentId),
                    Material(SpatialCatalog.ComponentId),
                    Material(Registration.QuantumRegisterId),
                    Material(Registration.QuantumRegisterId),
                    Material(Registration.EnergyComponentId),
                    Material("titaniumsheet"),
                    new RecipeItem(DragonizationRules.Cost(200))
                    { quality = new CraftingQuality(Registration.DragonQuality, 200), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = SpatialCatalog.ChargerId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material("handcrank"),
                    Material(SpatialCatalog.ComponentId),
                    Material(SpatialCatalog.ComponentId),
                    Material(Registration.EnergyComponentId),
                    Material(Registration.EnergyComponentId),
                    Material(Registration.QuantumRegisterId),
                    Material(Registration.ElectromagneticDriveId),
                    new RecipeItem(DragonizationRules.Cost(200))
                    { quality = new CraftingQuality(Registration.DragonQuality, 200), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.SmelterId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material(Registration.EnergyComponentId),
                    Material(Registration.ElectromagneticDriveId),
                    Material("titaniumslab"),
                    Material("processedcopper"),
                    Material(Registration.ComputeChipId),
                    Material(Registration.MatterId),
                    Material(Registration.MatterId),
                    new RecipeItem(DragonizationRules.Cost(200))
                    { quality = new CraftingQuality(Registration.DragonQuality, 200), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = Registration.PickaxeId, amount = 1, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material(Registration.MatterId),
                    Material(Registration.MatterId),
                    Material("titaniumrod"),
                    Material("titaniumrod"),
                    Material(Registration.ElectromagneticDriveId),
                    Material(SpatialCatalog.MembraneId),
                    new RecipeItem(DragonizationRules.Cost(100))
                    { quality = new CraftingQuality(Registration.DragonQuality, 100), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = CannonAmmoState.BreachId, amount = 2, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material(CannonAmmoState.CarrierId),
                    Material(CannonAmmoState.CarrierId),
                    Material(Registration.ElectromagneticDriveId),
                    Material(Registration.ComputeChipId),
                    Material("flammablepowder"),
                    Material("flammablepowder"),
                    new RecipeItem(DragonizationRules.Cost(100))
                    { quality = new CraftingQuality(Registration.DragonQuality, 100), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = CannonAmmoState.DrainId, amount = 2, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material(CannonAmmoState.CarrierId),
                    Material(CannonAmmoState.CarrierId),
                    Material(SpatialCatalog.MembraneId),
                    Material(Registration.ComputeChipId),
                    Material("flammablepowder"),
                    Material("flammablepowder"),
                    new RecipeItem(DragonizationRules.Cost(100))
                    { quality = new CraftingQuality(Registration.DragonQuality, 100), destroyItem = false }
                }
            };
            yield return new Recipe
            {
                INT = 18, category = (Recipes.RecipeCategory)1,
                result = new RecipeResult { id = CannonAmmoState.DrillId, amount = 4, resultCondition = 1 },
                items = new List<RecipeItem>
                {
                    Material(Registration.PickaxeId),
                    Material(CannonAmmoState.CarrierId),
                    Material(CannonAmmoState.CarrierId),
                    Material(CannonAmmoState.CarrierId),
                    Material(CannonAmmoState.CarrierId),
                    Material(Registration.ComputeChipId),
                    new RecipeItem(DragonizationRules.Cost(400))
                    { quality = new CraftingQuality(Registration.DragonQuality, 400), destroyItem = false }
                }
            };
        }
        private static RecipeItem Material(string id) => new RecipeItem(0) { specific = true, specificId = id, destroyItem = true };
        private static RecipeItem Fluid(float amount) => new RecipeItem(amount) { specific = true, specificId = "biochem", isLiquid = true, destroyItem = true };
    }
}
