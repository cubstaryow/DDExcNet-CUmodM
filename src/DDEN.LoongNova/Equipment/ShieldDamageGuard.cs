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
            var callers = new Dictionary<MethodBase, List<MethodBase>>();
            var scoped = new HashSet<MethodBase>();
            var moduleFieldProtected = new Dictionary<Module, Dictionary<int, bool>>();
            var moduleMethodEffect = new Dictionary<Module, Dictionary<int, bool>>();
            var moduleTokenBodyLimb = new Dictionary<Module, Dictionary<int, bool>>();
            var moduleResolvedMethod = new Dictionary<Module, Dictionary<int, MethodBase>>();
            var turretShoot = AccessTools.Method(typeof(TurretScript), nameof(TurretScript.Shoot));
            var mpShootType = Reflect.Type("Together.TurretScript_Shoot_MultiplayerPatch");
            foreach (var assembly in assemblies)
            foreach (var type in assembly.GetTypes())
            {
                // Network DTO structs are state replication, never an external attack source.
                // HarmonyX on Unity/Mono cannot pass their by-ref instance to our object prefix.
                if (!ScanType(type)) continue;
                bool worldSourceType = WorldSourceType(type);
                bool compilerGenerated = !worldSourceType && type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false);
                FieldInfo coroutineOwner = null;
                if (compilerGenerated)
                {
                    coroutineOwner = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                        .FirstOrDefault(f => WorldSourceType(f.FieldType));
                }
                bool isMpReplay = type == mp || type == mpShootType;
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (method.ContainsGenericParameters || method.IsSpecialName) continue;
                    var body = method.GetMethodBody();
                    if (body == null) continue;
                    int source = -1;
                    FieldInfo owner = null;
                    if (!method.IsStatic && worldSourceType) source = 0;
                    else if (!method.IsStatic && coroutineOwner != null)
                    {
                        owner = coroutineOwner;
                        source = 0;
                    }
                    if (source < 0)
                    {
                        var args = method.GetParameters();
                        for (int i = 0; i < args.Length; i++)
                            if (WorldSourceType(args[i].ParameterType))
                            { source = i + (method.IsStatic ? 0 : 1); break; }
                    }
                    // MP replay helpers may inherit an authenticated attack's source from their caller.
                    if (source < 0 && !isMpReplay && method != turretShoot) continue;

                    var il = body.GetILAsByteArray();
                    if (il == null || il.Length == 0) continue;

                    var module = method.Module;
                    if (!moduleFieldProtected.TryGetValue(module, out var fieldProtected))
                        moduleFieldProtected[module] = fieldProtected = new Dictionary<int, bool>();
                    if (!moduleMethodEffect.TryGetValue(module, out var methodEffect))
                        moduleMethodEffect[module] = methodEffect = new Dictionary<int, bool>();
                    if (!moduleTokenBodyLimb.TryGetValue(module, out var tokenBodyLimb))
                        moduleTokenBodyLimb[module] = tokenBodyLimb = new Dictionary<int, bool>();
                    if (!moduleResolvedMethod.TryGetValue(module, out var resolvedMethods))
                        moduleResolvedMethod[module] = resolvedMethods = new Dictionary<int, MethodBase>();

                    bool hasProtected = false;
                    bool hasVictimRef = false;
                    bool hasPhysicalSkip = false;
                    List<int> calledTokens = source >= 0 ? new List<int>() : null;
                    Type[] typeArgs = type.IsGenericType ? type.GetGenericArguments() : null;
                    Type[] methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;

                    int pos = 0;
                    int len = il.Length;
                    while (pos < len)
                    {
                        byte op = il[pos++];
                        bool isPrefix = op == 0xFE;
                        byte op2 = isPrefix && pos < len ? il[pos++] : (byte)0;

                        if (!isPrefix)
                        {
                            if (op == 0x7D && pos + 4 <= len) // stfld
                            {
                                int token = BitConverter.ToInt32(il, pos);
                                pos += 4;
                                if (!fieldProtected.TryGetValue(token, out bool prot))
                                {
                                    bool isBodyLimb = false;
                                    try
                                    {
                                        var f = module.ResolveField(token, typeArgs, methodArgs);
                                        if (f != null)
                                        {
                                            isBodyLimb = IsBodyOrLimbField(f);
                                            prot = (f.DeclaringType == typeof(Body) || f.DeclaringType == typeof(Limb))
                                                && ShieldDamageRules.Rule(f.Name) != 0
                                                && (f.FieldType == typeof(float) || f.FieldType == typeof(int) || f.FieldType == typeof(bool));
                                            if (f.Name == "hearingLoss" || f.Name == "temperature" || f.Name == "radiationSickness"
                                                || f.Name == "septicShock" || f.Name == "fibrillationProgress")
                                                tokenBodyLimb[token] = isBodyLimb;
                                        }
                                    }
                                    catch { prot = false; }
                                    fieldProtected[token] = prot;
                                    if (!tokenBodyLimb.ContainsKey(token)) tokenBodyLimb[token] = isBodyLimb;
                                }
                                if (prot) hasProtected = true;
                                if (tokenBodyLimb.TryGetValue(token, out bool bl) && bl) hasVictimRef = true;
                                if (!hasPhysicalSkip && prot)
                                {
                                    try
                                    {
                                        var f = module.ResolveField(token, typeArgs, methodArgs);
                                        if (f != null && (f.Name == "hearingLoss" || f.Name == "temperature" || f.Name == "radiationSickness"
                                            || f.Name == "septicShock" || f.Name == "fibrillationProgress"))
                                            hasPhysicalSkip = true;
                                    }
                                    catch { }
                                }
                                continue;
                            }
                            if ((op == 0x7B || op == 0x7C || op == 0x7E || op == 0x7F || op == 0x80) && pos + 4 <= len) // ldfld/ldflda/ldsfld/ldsflda/stsfld
                            {
                                int token = BitConverter.ToInt32(il, pos);
                                pos += 4;
                                if (!hasVictimRef)
                                {
                                    if (!tokenBodyLimb.TryGetValue(token, out bool bl))
                                    {
                                        try { bl = IsBodyOrLimbField(module.ResolveField(token, typeArgs, methodArgs)); }
                                        catch { bl = false; }
                                        tokenBodyLimb[token] = bl;
                                    }
                                    if (bl) hasVictimRef = true;
                                }
                                continue;
                            }
                            if ((op == 0x28 || op == 0x6F) && pos + 4 <= len) // call / callvirt
                            {
                                int token = BitConverter.ToInt32(il, pos);
                                pos += 4;
                                if (calledTokens != null) calledTokens.Add(token);
                                if (!methodEffect.TryGetValue(token, out bool eff))
                                {
                                    bool isBodyLimb = false;
                                    try
                                    {
                                        var m = module.ResolveMethod(token, typeArgs, methodArgs) as MethodInfo;
                                        resolvedMethods[token] = m;
                                        if (m != null)
                                        {
                                            isBodyLimb = IsBodyOrLimbMethod(m);
                                            eff = op == 0x28 || op == 0x6F;
                                            eff = eff && !m.IsStatic && m.ReturnType == typeof(void)
                                                && Effects.Contains(m.Name) && typeof(Component).IsAssignableFrom(m.DeclaringType);
                                        }
                                    }
                                    catch { eff = false; }
                                    methodEffect[token] = eff;
                                    tokenBodyLimb[token] = isBodyLimb;
                                }
                                if (eff) hasProtected = true;
                                if (tokenBodyLimb.TryGetValue(token, out bool bl) && bl) hasVictimRef = true;
                                continue;
                            }
                            if (op == 0x45 && pos + 4 <= len) // switch
                            {
                                int count = BitConverter.ToInt32(il, pos);
                                pos += 4 + Math.Max(0, count) * 4;
                                continue;
                            }
                            pos += OperandSize(op);
                        }
                        else
                        {
                            if (op2 == 0x06 && pos + 4 <= len) // ldftn
                            {
                                int token = BitConverter.ToInt32(il, pos);
                                pos += 4;
                                if (calledTokens != null) calledTokens.Add(token);
                                continue;
                            }
                            pos += PrefixOperandSize(op2);
                        }
                    }

                    if (calledTokens != null && calledTokens.Count > 0)
                    {
                        var list = new List<MethodBase>(calledTokens.Count);
                        for (int i = 0; i < calledTokens.Count; i++)
                        {
                            int tok = calledTokens[i];
                            if (!resolvedMethods.TryGetValue(tok, out var m))
                            {
                                try { m = module.ResolveMethod(tok, typeArgs, methodArgs); }
                                catch { m = null; }
                                resolvedMethods[tok] = m;
                            }
                            if (m != null) list.Add(m);
                        }
                        callers[method] = list;
                    }

                    if (!hasProtected) continue;
                    if (!hasVictimRef && !method.GetParameters().Any(p => p.ParameterType == typeof(Body) || p.ParameterType == typeof(Limb)
                        || p.ParameterType == typeof(Rigidbody2D) || p.ParameterType == typeof(Collider2D) || p.ParameterType == typeof(Collision2D))) continue;

                    Sources[method] = source;
                    if (owner != null) Owners[method] = owner;
                    PhysicalMethods[method] = !hasPhysicalSkip;
                    bool attachFeedback = !(type == typeof(TurretScript) && method.Name == "Shoot")
                        && !(type == mp && method.Name == "ApplyBoomLimb")
                        && method.Name != "ApplyShootDamages";
                    // Single Harmony.Patch call merges transpiler + feedback prefix/finalizer to avoid double DMD rebuilds.
                    if (attachFeedback)
                    {
                        string pfx = !method.IsStatic ? "InstanceSource" : method.GetParameters().Length > 0 ? "StaticSource" : "NoSource";
                        harmony.Patch(method,
                            prefix: ShieldFeedback.PrefixMethod(pfx),
                            transpiler: new HarmonyMethod(typeof(ShieldDamageGuard), nameof(GuardWrites)),
                            finalizer: ShieldFeedback.FinalizerMethod());
                    }
                    else
                    {
                        harmony.Patch(method, transpiler: new HarmonyMethod(typeof(ShieldDamageGuard), nameof(GuardWrites)));
                    }
                    PatchedMethods++;
                    scoped.Add(method);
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
        private static bool IsBodyOrLimbField(FieldInfo f) => f != null &&
            (f.DeclaringType == typeof(Body) || f.DeclaringType == typeof(Limb) || f.FieldType == typeof(Body) || f.FieldType == typeof(Limb));
        private static bool IsBodyOrLimbMethod(MethodInfo m) => m != null &&
            (m.DeclaringType == typeof(Body) || m.DeclaringType == typeof(Limb)
             || m.ReturnType == typeof(Body) || m.ReturnType == typeof(Limb)
             || (m.IsGenericMethod && m.GetGenericArguments().Any(t => t == typeof(Body) || t == typeof(Limb))));
        private static int OperandSize(byte op)
        {
            switch (op)
            {
                case 0x0E: case 0x0F: case 0x10: case 0x11: case 0x12: case 0x13:
                case 0x1F: case 0x2B: case 0x2C: case 0x2D: case 0x2E: case 0x2F:
                case 0x30: case 0x31: case 0x32: case 0x33: case 0x34: case 0x35:
                case 0x36: case 0x37: case 0xDE:
                    return 1;
                case 0x20: case 0x22: case 0x27: case 0x29:
                case 0x38: case 0x39: case 0x3A: case 0x3B: case 0x3C: case 0x3D:
                case 0x3E: case 0x3F: case 0x40: case 0x41: case 0x42: case 0x43:
                case 0x44: case 0x70: case 0x71: case 0x72: case 0x73: case 0x74:
                case 0x75: case 0x79: case 0x81: case 0x8C: case 0x8D: case 0x8F:
                case 0xA3: case 0xA4: case 0xA5: case 0xC2: case 0xC6: case 0xD0:
                case 0xDD:
                    return 4;
                case 0x21: case 0x23:
                    return 8;
                default:
                    return 0;
            }
        }
        private static int PrefixOperandSize(byte op2)
        {
            switch (op2)
            {
                case 0x09: case 0x0A: case 0x0B: case 0x0C: case 0x0D: case 0x0E:
                    return 2;
                case 0x07: case 0x15: case 0x16: case 0x1C:
                    return 4;
                case 0x12: case 0x19:
                    return 1;
                default:
                    return 0;
            }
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
