using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace CUCharacterLib
{
    public enum CharacterDamageKind { Impact, Bite, Melee, Projectile, Explosion }
    public enum CharacterInjury { Dismemberment, EyeLoss, Disfigurement }

    public static class CharacterDamage
    {
        public static float ArmorFactor(Body body, CharacterDamageKind kind)
        {
            var p = CharacterModifiers.Get(body);
            switch (kind)
            {
                case CharacterDamageKind.Impact: return CharacterModifiers.SafeMultiplier(p.ImpactArmorMultiplier);
                case CharacterDamageKind.Bite: return CharacterModifiers.SafeMultiplier(p.BiteArmorMultiplier);
                case CharacterDamageKind.Melee: return CharacterModifiers.SafeMultiplier(p.MeleeArmorMultiplier);
                case CharacterDamageKind.Projectile: return CharacterModifiers.SafeMultiplier(p.ProjectileArmorMultiplier);
                case CharacterDamageKind.Explosion: return CharacterModifiers.SafeMultiplier(p.ExplosionArmorMultiplier);
                default: return 1f;
            }
        }

        // Only replace the armor read at the attack site. Displayed armor and nested hits stay independent.
        private static float Impact(Limb limb) => limb.GetArmorReduction() * ArmorFactor(limb.body, CharacterDamageKind.Impact);
        private static float Bite(Limb limb) => limb.GetArmorReduction() * ArmorFactor(limb.body, CharacterDamageKind.Bite);
        private static float Melee(Limb limb) => limb.GetArmorReduction() * ArmorFactor(limb.body, CharacterDamageKind.Melee);
        private static float Projectile(Limb limb) => limb.GetArmorReduction() * ArmorFactor(limb.body, CharacterDamageKind.Projectile);

        private static float Explosion(Limb limb) => limb.GetArmorReduction() * ArmorFactor(limb.body, CharacterDamageKind.Explosion);

        internal static void Install(Harmony harmony)
        {
            Patch(harmony, typeof(TurretScript), nameof(TurretScript.Shoot));
            Patch(harmony, typeof(WorldGeneration), nameof(WorldGeneration.CreateExplosion));
            Patch(harmony, typeof(Limb), nameof(Limb.ImpactDamage));
            Patch(harmony, typeof(SpiderHandler), nameof(SpiderHandler.DamageLimb));
            Patch(harmony, AccessTools.TypeByName("Together.Body_Attack_MultiplayerPatch"), "DoPVPMeleeDamage");
            Patch(harmony, AccessTools.TypeByName("Together.TurretScript_Shoot_MultiplayerPatch"), "Stolen_ShootApplyDamageLimb");
        }

        private static void Patch(Harmony harmony, Type type, string name)
        {
            if (type == null) return;
            try
            {
                var method = AccessTools.DeclaredMethod(type, name);
                if (method != null) harmony.Patch(method, transpiler: new HarmonyMethod(typeof(CharacterDamage), nameof(ReplaceArmor)));
            }
            catch (Exception ex) { CharacterLibPlugin.Log?.LogWarning("Armor hook " + name + ": " + ex.Message); }
        }

        private static IEnumerable<CodeInstruction> ReplaceArmor(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            string name;
            switch (__originalMethod.Name)
            {
                case nameof(Limb.ImpactDamage): name = nameof(Impact); break;
                case nameof(SpiderHandler.DamageLimb): name = nameof(Bite); break;
                case "DoPVPMeleeDamage": name = nameof(Melee); break;
                case nameof(WorldGeneration.CreateExplosion): name = nameof(Explosion); break;
                case nameof(TurretScript.Shoot):
                case "Stolen_ShootApplyDamageLimb": name = nameof(Projectile); break;
                default: return instructions;
            }
            var armor = AccessTools.Method(typeof(Limb), nameof(Limb.GetArmorReduction));
            var target = AccessTools.Method(typeof(CharacterDamage), name);
            var code = new List<CodeInstruction>(instructions);
            foreach (var ins in code)
                if (ins.Calls(armor)) { ins.opcode = OpCodes.Call; ins.operand = target; }
            return code;
        }

        internal static bool Allow(Body body, CharacterInjury kind, Limb limb = null)
        {
            if (!CharacterRuntime.TryGetDefinition(body, out var definition) || definition.PreventInjury == null) return true;
            try { return !definition.PreventInjury(body, kind, limb); }
            catch (Exception ex)
            {
                CharacterLibPlugin.Log?.LogWarning("Injury rule " + definition.Id + ": " + ex.Message);
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(Limb), nameof(Limb.Dismember))]
    internal static class CharacterDismemberment
    {
        private static bool Prefix(Limb __instance) => CharacterDamage.Allow(__instance.body, CharacterInjury.Dismemberment, __instance);
    }

    [HarmonyPatch(typeof(Body), nameof(Body.RemoveEye))]
    internal static class CharacterEyeLoss
    {
        private static bool Prefix(Body __instance) => CharacterDamage.Allow(__instance, CharacterInjury.EyeLoss);
    }

    [HarmonyPatch(typeof(Body), nameof(Body.Disfigure))]
    internal static class CharacterDisfigurement
    {
        private static bool Prefix(Body __instance) => CharacterDamage.Allow(__instance, CharacterInjury.Disfigurement);
    }
}
