using CUCoreLib.Data;
using CUCoreLib.Registries;

namespace DDEN.LoongNova
{
    internal static partial class Registration
    {
        internal const string ComputeChipId = "dden.loongnova.compute-chip";
        internal const string EnergyComponentId = "dden.loongnova.energy-component";
        internal const string QuantumRegisterId = "dden.loongnova.quantum-data-register";
        internal const string ElectromagneticDriveId = "dden.loongnova.electromagnetic-drive-component";

        private static void RegisterMaterials()
        {
            RegisterMaterial("dden.loongnova.heavy-engineering-component", "heavyEngineering", "heavy-engineering-component.png", "titaniumsheet", 1f, 0.8f);
            RegisterMaterial(ComputeChipId, "computeChip", "compute-chip.png", "circuitboard", 0.05f);
            RegisterMaterial(EnergyComponentId, "energyComponent", "energy-component.png", "riflemagazine", 0.2f);
            RegisterMaterial(QuantumRegisterId, "quantumRegister", "quantum-data-register.png", "circuitboard", 0.1f);
            RegisterMaterial(ElectromagneticDriveId, "electromagneticDrive", "electromagnetic-drive-component.png", "nondescriptcan", 0.5f);
        }

        private static void RegisterMaterial(string id, string key, string image, string reference, float weight, float widthScale = 0.8f)
        {
            var sprite = LoadSprite(image, reference, widthScale: widthScale, preserveFrame: true);
            ItemRegistry.Register(id, (ItemInfo)new CustomItemInfo
            {
                fullName = Text(key + "Name"), description = Text(key + "Description"),
                category = "custom", tags = "material", weight = weight, value = 0, untradeable = true,
                DropPool = DropPool.None, WorldSpawnPerChunk = 0
            }, sprite, 0);
        }
    }
}
