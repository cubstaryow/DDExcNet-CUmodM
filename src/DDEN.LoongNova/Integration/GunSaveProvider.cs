using CUCoreLib.Saving;
using Newtonsoft.Json.Linq;

namespace DDEN.LoongNova
{
    internal sealed class GunSaveProvider : IItemSaveProvider
    {
        public int GetVersion() => 1;
        public JToken Capture(Item item, string key)
        {
            if (item == null) return null;
            if (item.id == Registration.NutritionId) return NutritionConverter.For(item).State.Capture();
            if (Registration.IsGun(item.id)) return DragonGun.For(item).CaptureState();
            if (item.id == MedicalCatalog.InjectorId) return MedicalInjector.For(item).State.Capture();
            if (item.id == Registration.BeltId) return GravityBelt.For(item).State.Capture();
            if (item.id == DroneCatalog.Id) { var drone = CompanionDrone.For(item); drone.Settle(); return drone.State.Capture(); }
            if (SpatialCatalog.IsDevice(item.id)) { var box = MicroSpaceCrate.For(item); box.Settle(); return box.State.Capture(); }
            return null;
        }
        public void Restore(Item item, string key, JToken payload, int version, SaveRestoreContext context)
        {
            if (item == null || version != 1) return;
            if (item.id == Registration.NutritionId) { var device=NutritionConverter.For(item);device.Known=device.State.Restore(payload);device.Refresh();return; }
            if (SpatialCatalog.IsDevice(item.id))
            {
                var box = MicroSpaceCrate.For(item); box.Known = box.State.Restore(payload); box.Refresh(); return;
            }
            if (item.id == MedicalCatalog.InjectorId)
            {
                var injector = MedicalInjector.For(item);
                injector.Known = injector.State.Restore(payload); return;
            }
            if (item.id == Registration.BeltId)
            {
                var belt = GravityBelt.For(item);
                belt.Known = belt.State.Restore(payload);
                belt.RefreshEncumbrance();
                return;
            }
            if (item.id == DroneCatalog.Id)
            {
                var drone = CompanionDrone.For(item);
                drone.Known = drone.State.Restore(payload);
                drone.Refresh();
                return;
            }
            if (!Registration.IsGun(item.id)) return;
            var gun = DragonGun.For(item);
            gun.Charge.Cancel();
            gun.Known = gun.RestoreState(payload);
            gun.Normalize();
        }
    }
}
