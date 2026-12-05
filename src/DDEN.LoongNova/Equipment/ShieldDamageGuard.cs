using System;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using DDEN.Shared;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    // Only external attack scripts are instrumented. Medical procedures, metabolism and player actions
    // retain their native effects. No snapshots, global invulnerability, world scans or extra packets.
    internal static class ShieldDamageGuard
    {
        // Discover damage operations once at startup, independently of trap/creature class names.
        private static readonly Dictionary<MethodBase, FieldInfo> Owners = new Dictionary<MethodBase, FieldInfo>();
        private static readonly Dictionary<MethodBase, int> Sources = new Dictionary<MethodBase, int>();
        private static readonly Dictionary<MethodBase, bool> PhysicalMethods = new Dictionary<MethodBase, bool>();
        private static readonly Dictionary<Type, FieldInfo> CoroutineOwners = new Dictionary<Type, FieldInfo>();
        internal static int PatchedMethods { get; private set; }
        private static bool WorldSourceType(Type type) => typeof(Component).IsAssignableFrom(type)
            && !typeof(Body).IsAssignableFrom(type) && !typeof(Limb).IsAssignableFrom(type)
            && !typeof(Item).IsAssignableFrom(type) && !typeof(PlayerCamera).IsAssignableFrom(type)
            && type.FullName != "Together.NetBody";
        internal static bool ScanType(Type type) => !type.IsValueType && !type.ContainsGenericParameters
            && (!typeof(Component).IsAssignableFrom(type) || WorldSourceType(type));
        private static readonly HashSet<string> Effects = new HashSet<string>
        {
            "Dismember", "BreakBone", "Dislocate", "DamageWearables", "Disfigure", "RemoveEye",
            "Ragdoll", "SetVelocity", "Scream", "DoGoreSound", "DoFurTuft", "Shake", "ImpactDamage", "DamageLimb", "SetCondition", "Invoke",
            "AddForce", "AddForceAtPosition", "AddTorque", "MovePosition", "MoveRotation",
            "set_velocity", "set_angularVelocity", "set_bodyType", "set_constraints", "set_gravityScale",
            "set_position", "set_localPosition"
        };
        internal static void Install(Harmony harmony)
        {
            foreach (var type in new[] { typeof(Limb) })
            {
                var collision = AccessTools.Method(type, "OnCollisionEnter2D");
                if (collision != null) harmony.Patch(collision, prefix: new HarmonyMethod(typeof(ShieldDamageGuard), nameof(Collision)));
            }
            var assemblies = new HashSet<Assembly> { typeof(Body).Assembly };
            var mp = Reflect.Type("Together.TrapClaim");
            if (mp != null) assemblies.Add(mp.Assembly);
            var reader = typeof(PatchProcessor).GetMethods().Single(m => m.Name == "GetOriginalInstructions" && !m.GetParameters()[1].ParameterType.IsByRef);
            var callers = new Dictionary<MethodBase, MethodInfo[]>();
            var scoped = new HashSet<MethodBase>();
            foreach (var assembly in assemblies)
            foreach (var type in assembly.GetTypes())
            {
                // Network DTO structs are state replication, never an external attack source.
                // HarmonyX on Unity/Mono cannot pass their by-ref instance to our object prefix.
                if (!ScanType(type)) continue;
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (method.ContainsGenericParameters || method.GetMethodBody() == null || method.IsSpecialName) continue;
                    int source = -1;
                    FieldInfo owner = null;
                    if (!method.IsStatic && WorldSourceType(type)) source = 0;
                    else if (!method.IsStatic && type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false))
                    {
                        // Compiler-generated coroutine: recover its owning world component.
                        owner = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                            .FirstOrDefault(f => WorldSourceType(f.FieldType));
                        if (owner != null) source = 0;
                    }
                    if (source < 0)
                    {
                        var args = method.GetParameters();
                        for (int i = 0; i < args.Length; i++)
                            if (WorldSourceType(args[i].ParameterType))
                            { source = i + (method.IsStatic ? 0 : 1); break; }
                    }
                    // MP replay helpers may inherit an authenticated attack's source from their caller.
                    if (source < 0 && type != mp && type != Reflect.Type("Together.TurretScript_Shoot_MultiplayerPatch")
                        && !(type == typeof(TurretScript) && method.Name == "Shoot")) continue;
                    var original = ((IEnumerable<CodeInstruction>)reader.Invoke(null, new object[] { method, null })).ToArray();
                    if (source >= 0) callers[method] = original.Select(c => c.operand).OfType<MethodInfo>().ToArray();
                    if (!original.Any(ProtectedInstruction)) continue;
                    // Ignore self-movement/animation loops which have no victim reference at all.
                    if (!original.Any(c => c.operand is FieldInfo f && (f.DeclaringType == typeof(Body) || f.DeclaringType == typeof(Limb) || f.FieldType == typeof(Body) || f.FieldType == typeof(Limb))
                        || c.operand is MethodInfo m && (m.DeclaringType == typeof(Body) || m.DeclaringType == typeof(Limb)
                            || m.ReturnType == typeof(Body) || m.ReturnType == typeof(Limb)
                            || m.IsGenericMethod && m.GetGenericArguments().Any(t => t == typeof(Body) || t == typeof(Limb))))
                        && !method.GetParameters().Any(p => p.ParameterType == typeof(Body) || p.ParameterType == typeof(Limb)
                            || p.ParameterType == typeof(Rigidbody2D) || p.ParameterType == typeof(Collider2D) || p.ParameterType == typeof(Collision2D))) continue;
                    Sources[method] = source;
                    if (owner != null) Owners[method] = owner;
                    PhysicalMethods[method] = !original.Any(c => c.opcode == OpCodes.Stfld && c.operand is FieldInfo f
                        && (f.Name == "hearingLoss" || f.Name == "temperature" || f.Name == "radiationSickness"
                            || f.Name == "septicShock" || f.Name == "fibrillationProgress"));
                    harmony.Patch(method, transpiler: new HarmonyMethod(typeof(ShieldDamageGuard), nameof(GuardWrites)));
                    PatchedMethods++;
                    scoped.Add(method);
                    // These entry points already own a projectile/replay transaction scope.
                    if (!(type == typeof(TurretScript) && method.Name == "Shoot")
                        && !(type == mp && method.Name == "ApplyBoomLimb")
                        && method.Name != "ApplyShootDamages")
                        ShieldFeedback.Attach(harmony, method, !method.IsStatic ? "InstanceSource" : method.GetParameters().Length > 0 ? "StaticSource" : "NoSource");
                }
            }
            // Follow calls (including ldftn callbacks) back to their world-source entry point.
            // This also groups pellets/connected-limb hits and MP helper functions lacking a source parameter.
            bool changed;
            do
            {
                changed = false;
                foreach (var pair in callers)
                    if (!scoped.Contains(pair.Key) && pair.Value.Any(m => scoped.Contains(m)))
                    {
                        ShieldFeedback.Attach(harmony, pair.Key, !pair.Key.IsStatic ? "InstanceSource" : pair.Key.GetParameters().Length > 0 ? "StaticSource" : "NoSource");
                        scoped.Add(pair.Key); changed = true;
                    }
            } while (changed);
        }
        private static bool ProtectedInstruction(CodeInstruction code)
        {
            if (code.opcode == OpCodes.Stfld && code.operand is FieldInfo field)
                return (field.DeclaringType == typeof(Body) || field.DeclaringType == typeof(Limb))
                    && ShieldDamageRules.Rule(field.Name) != 0 && (field.FieldType == typeof(float) || field.FieldType == typeof(int) || field.FieldType == typeof(bool));
            return (code.opcode == OpCodes.Call || code.opcode == OpCodes.Callvirt)
                && code.operand is MethodInfo method && !method.IsStatic && method.ReturnType == typeof(void)
                && Effects.Contains(method.Name) && typeof(Component).IsAssignableFrom(method.DeclaringType);
        }
        internal static Component Source(object candidate)
        {
            var component = candidate as Component;
            if (!component && candidate != null && candidate.GetType().IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false))
            {
                var type = candidate.GetType();
                if (!CoroutineOwners.TryGetValue(type, out var field))
                    CoroutineOwners[type] = field = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                        .FirstOrDefault(f => WorldSourceType(f.FieldType));
                if (field != null) component = field.GetValue(candidate) as Component;
            }
            if (!component || !WorldSourceType(component.GetType())
                || component.GetComponent<Item>() || component.GetComponentInParent<Body>()) return null;
            // Only world entities are external attackers. UI, metabolism, carried medicine and
            // ordinary player state synchronisation cannot manufacture a directional hit.
            return component is BuildingEntity || component.GetComponentInParent<BuildingEntity>()
                || component.GetComponent<Collider2D>() || component.GetComponent<Rigidbody2D>() ? component : null;
        }
        internal static bool Block(Component target, Component source, bool physical = true, int rule = 0)
        {
            if (!target) return false;
            Body body = Owner(target);
            if (!body) return false;
            if (source is CoilScript && body == BlastShield.StrikingBody) return true;
            source = Source(source) ?? ShieldFeedback.SourceComponent;
            Vector2? origin = source ? (Vector2?)source.transform.position : ShieldFeedback.SourcePosition;
            if (!origin.HasValue) return false;
            ShieldFeedback.Attempt(body);
            return BlastShield.Protects(body, origin.Value, physical, true, rule == ShieldDamageRules.Radiation);
        }
        private static Body Owner(Component target)
        {
            if (target is PlayerCamera || PlayerCamera.main && ReferenceEquals(target, PlayerCamera.main.shaker)) return null;
            return target is Body body ? body : target is Limb limb ? limb.body : target.GetComponentInParent<Body>();
        }
        internal static bool FieldWrite(Component target, Component source, float before, float after, int rule, bool physical)
        {
            if (!ShieldDamageRules.Harmful(before, after, rule)) return false;
            if ((rule == ShieldDamageRules.StunDecrease || rule == ShieldDamageRules.StunIncrease) && FreeStunGuard(target, source)) return true;
            // Feedback fields are free and only suppressed after an actual interception.
            if (rule == ShieldDamageRules.Feedback) return ShieldFeedback.FeedbackProtected(Owner(target));
            return Block(target, source, physical, rule);
        }
        private static bool FreeStunGuard(Component target, Component source)
        {
            var body = target ? Owner(target) : null;
            if (!body) return false;
            source = Source(source) ?? ShieldFeedback.SourceComponent;
            Vector2? origin = source ? (Vector2?)source.transform.position : ShieldFeedback.SourcePosition;
            if (!origin.HasValue || !BlastShield.Protects(body, origin.Value, false, false)) return false;
            ShieldFeedback.FreeGuard(body);
            return true;
        }
        internal static bool Effect(Component target, Component source, string name, float amount, bool physical)
        {
            var body = target ? Owner(target) : null;
            if (name == "Ragdoll" && FreeStunGuard(target, source)) return true;
            if (name == "Scream" || name == "DoGoreSound" || name == "DoFurTuft" || name == "Shake")
                return ShieldFeedback.FeedbackProtected(body);
            if (name == "Invoke") return target is Talker && ShieldFeedback.FeedbackProtected(body);
            if (name == "SetCondition" && (!(target is Item item) || !(amount < item.condition))) return false;
            if (name == "DamageWearables" && !(amount > 0)) return false;
            if (name == "ImpactDamage" && (!body || !(amount > body.jumpSpeed))) return false;
            if (name == "Dismember" && target is Limb limb && limb.dismembered) return false;
            return Block(target, source, physical);
        }
        private static bool Collision(Component __instance, Collision2D __0)
        {
            if (!(__instance is Limb limb) || !limb.body || __0 == null || !__0.collider || __0.contactCount == 0) return true;
            var building = __0.collider.GetComponentInParent<BuildingEntity>();
            if (!building) return true;
            // Match the native ImpactDamage entry threshold before spending interception resources.
            float force = Mathf.Abs(Vector2.Dot(__0.relativeVelocity, __0.GetContact(0).normal));
            if (!(force > limb.body.jumpSpeed)) return true;
            return !Block(limb, building);
        }
        private static IEnumerable<CodeInstruction> GuardWrites(IEnumerable<CodeInstruction> instructions, ILGenerator generator, MethodBase __originalMethod)
        {
            foreach (var code in instructions)
            {
                if (!ProtectedInstruction(code)) { yield return code; continue; }
                Type receiver;
                Type[] arguments;
                if (code.operand is FieldInfo field) { receiver = field.DeclaringType; arguments = new[] { field.FieldType }; }
                else
                {
                    var method = (MethodInfo)code.operand;
                    receiver = method.DeclaringType;
                    arguments = method.GetParameters().Select(p => p.ParameterType).ToArray();
                }
                var locals = arguments.Select(generator.DeclareLocal).ToArray();
                var owner = generator.DeclareLocal(receiver);
                var skip = generator.DefineLabel();
                var emit = new List<CodeInstruction>();
                for (int i = locals.Length - 1; i >= 0; i--) emit.Add(new CodeInstruction(OpCodes.Stloc, locals[i]));
                emit.Add(new CodeInstruction(OpCodes.Stloc, owner));
                // HarmonyX's netfx Label reference is not forwarded by netstandard2.1's mscorlib facade.
                var labels = (IList)AccessTools.Field(typeof(CodeInstruction), "labels").GetValue(code);
                var incoming = (IList)AccessTools.Field(typeof(CodeInstruction), "labels").GetValue(emit[0]);
                foreach (var label in labels) incoming.Add(label);
                labels.Clear();
                emit[0].blocks.AddRange(code.blocks); code.blocks.Clear();
                emit.Add(new CodeInstruction(OpCodes.Ldloc, owner));
                int source = Sources[__originalMethod];
                if (source < 0) emit.Add(new CodeInstruction(OpCodes.Ldnull));
                else
                {
                    emit.Add(new CodeInstruction(OpCodes.Ldarg, source));
                    if (Owners.TryGetValue(__originalMethod, out var ownerField)) emit.Add(new CodeInstruction(OpCodes.Ldfld, ownerField));
                }
                if (code.operand is FieldInfo damageField)
                {
                    emit.Add(new CodeInstruction(OpCodes.Ldloc, owner));
                    emit.Add(new CodeInstruction(OpCodes.Ldfld, damageField));
                    emit.Add(new CodeInstruction(OpCodes.Conv_R4));
                    emit.Add(new CodeInstruction(OpCodes.Ldloc, locals[0]));
                    emit.Add(new CodeInstruction(OpCodes.Conv_R4));
                    emit.Add(new CodeInstruction(OpCodes.Ldc_I4, ShieldDamageRules.Rule(damageField.Name)));
                }
                else
                {
                    var effect = (MethodInfo)code.operand;
                    emit.Add(new CodeInstruction(OpCodes.Ldstr, effect.Name));
                    if (arguments.Length > 0 && arguments[0] == typeof(float)) emit.Add(new CodeInstruction(OpCodes.Ldloc, locals[0]));
                    else emit.Add(new CodeInstruction(OpCodes.Ldc_R4, 1f));
                }
                emit.Add(new CodeInstruction(PhysicalMethods[__originalMethod] ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0));
                emit.Add(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ShieldDamageGuard), code.operand is FieldInfo ? nameof(FieldWrite) : nameof(Effect))));
                emit.Add(new CodeInstruction(OpCodes.Brtrue, skip));
                emit.Add(new CodeInstruction(OpCodes.Ldloc, owner));
                foreach (var local in locals) emit.Add(new CodeInstruction(OpCodes.Ldloc, local));
                emit.Add(code);
                var end = new CodeInstruction(OpCodes.Nop); ((IList)AccessTools.Field(typeof(CodeInstruction), "labels").GetValue(end)).Add(skip); emit.Add(end);
                foreach (var instruction in emit) yield return instruction;
            }
        }
    }
}
