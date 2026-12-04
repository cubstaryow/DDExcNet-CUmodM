using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using DDEN.Shared;
using HarmonyLib;

namespace DDEN.LoongNova
{
    // Passive armour contact protection; deliberately independent of powered assistance and its energy lease.
    internal static class ExoClawWear
    {
        private const string PatchId = LoongNovaPlugin.Guid + ".exoskeleton.claws";
        private static Harmony _patches;
        private static readonly FieldInfo LabelField = typeof(CodeInstruction).GetField("labels");
        [ThreadStatic] private static AttackScope _scope;
        private sealed class AttackScope
        {
            internal Body Body;
            internal bool Absorbed;
        }
        internal static bool Ready { get; private set; }

        internal static void Install()
        {
            if (Ready) return;
            try
            {
                _patches = new Harmony(PatchId);
                var transpiler = new HarmonyMethod(typeof(ExoClawWear).GetMethod(nameof(Transpile),
                    BindingFlags.NonPublic | BindingFlags.Static)) { priority = Priority.Last };
                _patches.Patch(AccessTools.Method(typeof(Body), nameof(Body.Attack), new[] { typeof(AttackInfo), typeof(int) }),
                    prefix: new HarmonyMethod(typeof(ExoClawWear), nameof(BeforeSwing)) { priority = Priority.First },
                    transpiler: transpiler, finalizer: new HarmonyMethod(typeof(ExoClawWear), nameof(AfterSwing)));
                var multiplayer = Reflect.Type("Together.Body_Attack_MultiplayerPatch");
                if (multiplayer == null && Reflect.Type("Together.Net") != null)
                    throw new MissingMemberException("Together claw wear helper unavailable");
                if (multiplayer != null)
                {
                    var fallback = AccessTools.Method(multiplayer, "BodyAttack_StolenHitEffectsOrWhatever",
                        new[] { typeof(Body), typeof(AttackInfo), typeof(float), typeof(UnityEngine.Vector2) });
                    if (fallback == null) throw new MissingMethodException(multiplayer.FullName, "BodyAttack_StolenHitEffectsOrWhatever");
                    _patches.Patch(fallback, transpiler: transpiler);
                }
                Ready = true;
            }
            catch (Exception error)
            {
                Stop();
                LoongNovaPlugin.Log.Warn("Exoskeleton claw protection unavailable; native claw wear retained: "
                    + error.GetBaseException().Message);
            }
        }

        internal static void Stop()
        {
            Ready = false;
            try { _patches?.UnpatchSelf(); }
            catch (Exception error) { LoongNovaPlugin.Log.Warn("Exoskeleton claw protection unpatch: " + error.GetBaseException().Message); }
            _patches = null;
            _scope = null;
        }

        private static void BeforeSwing(Body __instance, out object __state)
        {
            __state = _scope;
            // Host-local MP messages are handled synchronously inside Body.Attack's postfix. Its nested attack-info
            // lookup and compensation helper share this swing; a separate later swing always gets a fresh scope.
            if (_scope == null || _scope.Body != __instance) _scope = new AttackScope { Body = __instance };
        }
        private static Exception AfterSwing(Exception __exception, object __state)
        {
            _scope = __state as AttackScope;
            return __exception;
        }

        // Called only inside the original successful unarmed-hit wear branch, never from generic damage hooks.
        internal static bool TryAbsorb(Body body, float clawWear)
        {
            if (!Ready || body == null || !Finite(clawWear) || clawWear <= 0) return false;
            try
            {
                if (_scope != null && _scope.Body == body && _scope.Absorbed) return true;
                var limb = body.GetAttackingLimb();
                if (limb == null || limb.prostheticInfo.hasProsthetic) return false;
                var exo = PoweredExoskeleton.Worn(body);
                var item = exo != null ? exo.Item : null;
                if (item == null || !Finite(item.condition) || item.condition <= 0) return false;
                // Together replays/recalculates successful attacks on the server. Predict protection on clients,
                // but let only the authoritative original wear path spend the shared item's durability.
                if (!Mp.IsRunning || Mp.IsServer) item.condition = Math.Max(0, item.condition - clawWear * 0.01f);
                if (_scope != null && _scope.Body == body) _scope.Absorbed = true;
                return true;
            }
            catch (Exception error)
            {
                // No body/limb health was changed or restored. An unexpected layout/state retains original wear.
                Ready = false;
                LoongNovaPlugin.Log.Warn("Exoskeleton claw protection stopped; native claw wear retained: " + error.GetBaseException().Message);
                return false;
            }
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Float(CodeInstruction instruction, float expected)
            => instruction.opcode == OpCodes.Ldc_R4 && instruction.operand is float value && value == expected;
        private static bool Field(CodeInstruction instruction, OpCode opcode, Type type, string name)
            => instruction.opcode == opcode && instruction.operand is FieldInfo field && field.DeclaringType == type && field.Name == name;
        private static bool BranchAbove(CodeInstruction instruction)
            => instruction.opcode == OpCodes.Bge_Un || instruction.opcode == OpCodes.Bge_Un_S;
        // Installed HarmonyX exposes mscorlib Label, which cannot bind to netstandard's Label facade at compile time.
        private static IList Labels(CodeInstruction instruction) => (IList)LabelField.GetValue(instruction);
        private static bool IsLabel(object value) => value?.GetType().FullName == "System.Reflection.Emit.Label";
        private static int Target(List<CodeInstruction> codes, object label, int from = 0)
        {
            for (int i = from; i < codes.Count; i++) if (Labels(codes[i]).Contains(label)) return i;
            return -1;
        }

        internal static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var codes = new List<CodeInstruction>();
            foreach (var instruction in instructions) codes.Add(new CodeInstruction(instruction));
            int start = -1, matches = 0;
            object skip = null;
            for (int i = 5; i + 7 < codes.Count; i++)
            {
                // Body.Attack uses two ldarg.0 instructions; MP's compensation helper uses ldarg.0 / dup.
                if (!Field(codes[i], OpCodes.Stfld, typeof(Body), "clawHealth") || codes[i - 1].opcode != OpCodes.Sub
                    || !Float(codes[i - 2], 0.3f) || !Field(codes[i - 3], OpCodes.Ldfld, typeof(Body), "clawHealth")
                    || codes[i - 5].opcode != OpCodes.Ldarg_0
                    || codes[i - 4].opcode != OpCodes.Ldarg_0 && codes[i - 4].opcode != OpCodes.Dup
                    || codes[i + 1].opcode != OpCodes.Ldarg_0 || !Field(codes[i + 2], OpCodes.Ldfld, typeof(Body), "clawHealth")
                    || !Float(codes[i + 3], 20f) || !BranchAbove(codes[i + 4]) || !IsLabel(codes[i + 4].operand)
                    || codes[i + 5].opcode != OpCodes.Call || !(codes[i + 5].operand is MethodInfo random)
                    || random.DeclaringType != typeof(UnityEngine.Random) || random.Name != "get_value"
                    || !Float(codes[i + 6], 0.1f) || !BranchAbove(codes[i + 7]) || !IsLabel(codes[i + 7].operand)) continue;
                object target = codes[i + 4].operand;
                int end = Target(codes, target, i + 8);
                int chanceEnd = Target(codes, codes[i + 7].operand, i + 8);
                // Harmony may attach different Label values to the very same target instruction.
                if (end <= i + 8 || end != chanceEnd || end - i > 100) continue;
                var fields = new HashSet<string>();
                bool unsafeLayout = false;
                for (int j = i - 5; j < end; j++)
                {
                    if (codes[j].blocks.Count != 0) unsafeLayout = true;
                    if (codes[j].opcode == OpCodes.Br || codes[j].opcode == OpCodes.Br_S)
                    {
                        // Some compiler layouts put the prosthetic else block before the shared exit. It is not
                        // part of the fallthrough claw injury path and must remain outside our validation/guard.
                        if (!IsLabel(codes[j].operand) || Target(codes, codes[j].operand) != end) unsafeLayout = true;
                        break;
                    }
                    if (j <= i || codes[j].opcode != OpCodes.Stfld) continue;
                    if (!(codes[j].operand is FieldInfo field) || field.DeclaringType != typeof(Limb)
                        || !fields.Add(field.Name)) { unsafeLayout = true; continue; }
                    if (field.Name != "skinHealth" && field.Name != "muscleHealth" && field.Name != "pain" && field.Name != "bleedAmount") unsafeLayout = true;
                }
                if (unsafeLayout || fields.Count != 4) continue;
                matches++; start = i - 5; skip = target;
            }
            if (matches != 1) throw new InvalidOperationException("Expected one native claw wear/injury branch in "
                + __originalMethod?.DeclaringType?.FullName + "." + __originalMethod?.Name + "; found " + matches);
            // Keep the original branch completely intact as the fallback, including prosthetic and unrelated pain paths.
            var guard = new List<CodeInstruction> {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldc_R4, 0.3f),
                new CodeInstruction(OpCodes.Call, typeof(ExoClawWear).GetMethod(nameof(TryAbsorb), BindingFlags.NonPublic | BindingFlags.Static)),
                new CodeInstruction(OpCodes.Brtrue, skip)
            };
            var originalLabels = Labels(codes[start]);
            var guardLabels = Labels(guard[0]);
            foreach (object label in originalLabels) guardLabels.Add(label);
            originalLabels.Clear();
            codes.InsertRange(start, guard);
            return codes;
        }
    }
}
