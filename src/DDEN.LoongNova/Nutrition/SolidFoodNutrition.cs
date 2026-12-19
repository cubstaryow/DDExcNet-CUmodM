using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace DDEN.LoongNova
{
    // Conservative, read-only recognition. Never execute an arbitrary food callback as a probe.
    internal static class SolidFoodNutrition
    {
        private sealed class Profile
        {
            internal float Food, Water, Bite;
        }

        private enum ValKind : byte
        {
            Unknown = 0,
            Const = 1,
            Body = 2,
            Item = 3,
            ItemCondition = 4,
            ConditionMinus = 5
        }

        private struct Val
        {
            internal ValKind Kind;
            internal float Num;

            internal static Val FromConst(float v) => new Val { Kind = ValKind.Const, Num = v };
            internal static Val BodyVal() => new Val { Kind = ValKind.Body };
            internal static Val ItemVal() => new Val { Kind = ValKind.Item };
            internal static Val CondVal() => new Val { Kind = ValKind.ItemCondition };
            internal static Val CondMinus(float v) => new Val { Kind = ValKind.ConditionMinus, Num = v };
        }

        private sealed class NodeState
        {
            internal bool Reached;
            internal float MinFood = float.MaxValue;
            internal float MaxFood;
            internal float MinWater = float.MaxValue;
            internal float MaxWater;
            internal float MaxBite;
            internal int MinEats = int.MaxValue;
            internal int MaxEats;
            internal int MinMutates = int.MaxValue;
            internal int MaxMutates;
            internal bool HasUnknown;
            internal List<Val> Stack;

            internal NodeState CloneWithStack(List<Val> stack) => new NodeState
            {
                Reached = true,
                MinFood = MinFood,
                MaxFood = MaxFood,
                MinWater = MinWater,
                MaxWater = MaxWater,
                MaxBite = MaxBite,
                MinEats = MinEats,
                MaxEats = MaxEats,
                MinMutates = MinMutates,
                MaxMutates = MaxMutates,
                HasUnknown = HasUnknown,
                Stack = stack
            };

            internal bool MergeFrom(NodeState src, List<Val> incomingStack)
            {
                if (!Reached)
                {
                    Reached = true;
                    MinFood = src.MinFood;
                    MaxFood = src.MaxFood;
                    MinWater = src.MinWater;
                    MaxWater = src.MaxWater;
                    MaxBite = src.MaxBite;
                    MinEats = src.MinEats;
                    MaxEats = src.MaxEats;
                    MinMutates = src.MinMutates;
                    MaxMutates = src.MaxMutates;
                    HasUnknown = src.HasUnknown;
                    Stack = new List<Val>(incomingStack);
                    return true;
                }

                bool changed = false;
                if (src.MinFood < MinFood) { MinFood = src.MinFood; changed = true; }
                if (src.MaxFood > MaxFood) { MaxFood = src.MaxFood; changed = true; }
                if (src.MinWater < MinWater) { MinWater = src.MinWater; changed = true; }
                if (src.MaxWater > MaxWater) { MaxWater = src.MaxWater; changed = true; }
                if (src.MaxBite > MaxBite) { MaxBite = src.MaxBite; changed = true; }
                if (src.MinEats < MinEats) { MinEats = src.MinEats; changed = true; }
                if (src.MaxEats > MaxEats) { MaxEats = src.MaxEats; changed = true; }
                if (src.MinMutates < MinMutates) { MinMutates = src.MinMutates; changed = true; }
                if (src.MaxMutates > MaxMutates) { MaxMutates = src.MaxMutates; changed = true; }
                if (src.HasUnknown && !HasUnknown) { HasUnknown = true; changed = true; }
                return changed;
            }
        }

        private static readonly Dictionary<MethodInfo, Profile> Cache = new Dictionary<MethodInfo, Profile>();

        internal static bool TryValue(Item item, out float nutrition)
        {
            nutrition = 0f;
            if (item == null || item.id == "dden.loongnova.life-support-converter" || item.Stats == null
                || (item.Stats is LiquidItemInfo liquid && liquid.capacity > 0f)
                || item.GetComponent<WaterContainerItem>() != null
                || !item.Stats.usable
                || !NutritionState.Finite(item.condition)
                || item.condition <= 0f)
                return false;

            if (item.id == "nondescriptcan")
                return TryNonDescriptCanValue(item, out nutrition);

            var action = item.Stats.useAction;
            if (action == null || action.GetInvocationList().Length != 1)
                return false;

            var method = action.Method;
            if (!Cache.TryGetValue(method, out var profile))
                Cache[method] = profile = Read(method);
            if (profile == null)
                return false;

            // Match the number of native bites, including a final partially remaining bite.
            double bites = Math.Ceiling(Math.Max(0.0, item.condition / profile.Bite - 0.00001));
            nutrition = (float)(bites * (profile.Food + profile.Water * 5f));
            return NutritionState.Finite(nutrition) && nutrition > 0f;
        }

        private static bool TryNonDescriptCanValue(Item item, out float nutrition)
        {
            nutrition = 0f;
            try
            {
                var getCompByName = item.GetType().GetMethod("GetComponent", new[] { typeof(string) });
                object can = getCompByName?.Invoke(item, new object[] { "NonDescriptCan" });
                if (can == null) return false;

                var canType = can.GetType();
                float food = Convert.ToSingle(canType.GetField("foodValue")?.GetValue(can) ?? 0f);
                float water = Convert.ToSingle(canType.GetField("waterValue")?.GetValue(can) ?? 0f);
                if (!NutritionState.Finite(food) || !NutritionState.Finite(water)) return false;

                float perBite = Math.Max(0f, food) + Math.Max(0f, water) * 5f;
                if (perBite <= 0f) return false;

                double bites = Math.Ceiling(Math.Max(0.0, item.condition / 0.201 - 0.00001));
                nutrition = (float)(bites * perBite);
                return NutritionState.Finite(nutrition) && nutrition > 0f;
            }
            catch
            {
                return false;
            }
        }

        private static Profile Read(MethodInfo method)
        {
            try
            {
                var reader = typeof(PatchProcessor).GetMethods()
                    .Single(m => m.Name == "GetOriginalInstructions" && !m.GetParameters()[1].ParameterType.IsByRef);
                var il = ((IEnumerable<CodeInstruction>)reader.Invoke(null, new object[] { method, null })).ToArray();
                if (il.Length == 0) return null;

                var labelToIndex = new Dictionary<Label, int>();
                var labelsField = typeof(CodeInstruction).GetField("labels");
                for (int i = 0; i < il.Length; i++)
                {
                    if (labelsField?.GetValue(il[i]) is System.Collections.IList labels)
                    {
                        foreach (var lbl in labels)
                        {
                            if (lbl is Label l && !labelToIndex.ContainsKey(l))
                                labelToIndex[l] = i;
                        }
                    }
                }

                var states = new NodeState[il.Length];
                states[0] = new NodeState
                {
                    Reached = true,
                    MinFood = 0f,
                    MaxFood = 0f,
                    MinWater = 0f,
                    MaxWater = 0f,
                    MaxBite = 0f,
                    MinEats = 0,
                    MaxEats = 0,
                    MinMutates = 0,
                    MaxMutates = 0,
                    Stack = new List<Val>()
                };

                var queue = new Queue<int>();
                queue.Enqueue(0);

                var exitStates = new List<NodeState>();
                int steps = 0;
                int maxSteps = Math.Max(256, il.Length * 8);

                while (queue.Count > 0 && steps++ < maxSteps)
                {
                    int i = queue.Dequeue();
                    var state = states[i];
                    var code = il[i];
                    var op = code.opcode;

                    if (op == OpCodes.Ret || op == OpCodes.Throw)
                    {
                        if (op == OpCodes.Ret)
                            exitStates.Add(state);
                        continue;
                    }

                    if (op.FlowControl == FlowControl.Branch)
                    {
                        if (code.operand is Label targetLabel && labelToIndex.TryGetValue(targetLabel, out int targetIdx))
                        {
                            if (targetIdx > i)
                            {
                                var nextStack = new List<Val>(state.Stack);
                                if (op == OpCodes.Leave || op == OpCodes.Leave_S)
                                    nextStack.Clear();
                                EnqueueEdge(il, states, queue, targetIdx, state, nextStack);
                            }
                            else
                            {
                                state.HasUnknown = true;
                            }
                        }
                        continue;
                    }

                    if (op.FlowControl == FlowControl.Cond_Branch)
                    {
                        var nextStack = new List<Val>(state.Stack);
                        int popCount = PopCountForBranch(op);
                        PopN(nextStack, popCount);

                        if (i + 1 < il.Length)
                            EnqueueEdge(il, states, queue, i + 1, state, nextStack);

                        if (code.operand is Label targetLabel && labelToIndex.TryGetValue(targetLabel, out int targetIdx))
                        {
                            if (targetIdx > i)
                                EnqueueEdge(il, states, queue, targetIdx, state, nextStack);
                        }
                        else if (code.operand is Label[] switchLabels)
                        {
                            for (int s = 0; s < switchLabels.Length; s++)
                            {
                                if (labelToIndex.TryGetValue(switchLabels[s], out int swIdx) && swIdx > i)
                                    EnqueueEdge(il, states, queue, swIdx, state, nextStack);
                            }
                        }
                        continue;
                    }

                    var cur = state.CloneWithStack(new List<Val>(state.Stack));
                    StepInstruction(code, method, cur);
                    if (cur.HasUnknown)
                        return null;

                    if (i + 1 < il.Length)
                        EnqueueEdge(il, states, queue, i + 1, cur, cur.Stack);
                }

                if (steps >= maxSteps || exitStates.Count == 0)
                    return null;

                float minFood = float.MaxValue;
                float minWater = float.MaxValue;
                float maxBite = 0f;
                int activePaths = 0;

                for (int e = 0; e < exitStates.Count; e++)
                {
                    var ex = exitStates[e];
                    if (ex.HasUnknown) return null;

                    // Pure early-return guard path (no Eat, no Drink, no condition/destroy mutation)
                    if (ex.MaxEats == 0 && ex.MaxMutates == 0 && ex.MaxWater == 0f)
                        continue;

                    // Any active path that mutates condition without eating, or fails to eat, is unsafe
                    if (ex.MinEats <= 0 || ex.MinMutates <= 0 || ex.MinFood <= 0f || ex.MaxBite <= 0f)
                        return null;

                    activePaths++;
                    if (ex.MinFood < minFood) minFood = ex.MinFood;
                    if (ex.MinWater < minWater) minWater = ex.MinWater;
                    if (ex.MaxBite > maxBite) maxBite = ex.MaxBite;
                }

                if (activePaths == 0 || minFood <= 0f || minWater < 0f || maxBite <= 0f)
                    return null;

                float sum = minFood + minWater + maxBite;
                return NutritionState.Finite(sum) ? new Profile { Food = minFood, Water = minWater, Bite = maxBite } : null;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsPureNoOpToRet(CodeInstruction[] il, int idx, NodeState src)
        {
            if (src.HasUnknown || src.MaxEats != 0 || src.MaxMutates != 0 || src.MaxWater != 0f)
                return false;
            while (idx >= 0 && idx < il.Length && il[idx].opcode == OpCodes.Nop)
                idx++;
            return idx < il.Length && il[idx].opcode == OpCodes.Ret;
        }

        private static void EnqueueEdge(CodeInstruction[] il, NodeState[] states, Queue<int> queue, int targetIdx, NodeState src, List<Val> stack)
        {
            if (targetIdx < 0 || targetIdx >= states.Length) return;
            if (IsPureNoOpToRet(il, targetIdx, src)) return;
            if (states[targetIdx] == null) states[targetIdx] = new NodeState();
            if (states[targetIdx].MergeFrom(src, stack))
                queue.Enqueue(targetIdx);
        }

        private static void StepInstruction(CodeInstruction code, MethodInfo method, NodeState cur)
        {
            var op = code.opcode;
            var stk = cur.Stack;

            if (op == OpCodes.Nop) return;

            if (TryNumber(code, out float literal))
            {
                stk.Add(Val.FromConst(literal));
                return;
            }

            if (op == OpCodes.Ldarg_0 || op == OpCodes.Ldarg_1 || op == OpCodes.Ldarg_2 || op == OpCodes.Ldarg_3 || op == OpCodes.Ldarg || op == OpCodes.Ldarg_S)
            {
                int argIdx = ArgIndex(code);
                int bodyArg = method.IsStatic ? 0 : 1;
                int itemArg = method.IsStatic ? 1 : 2;
                if (argIdx == bodyArg) stk.Add(Val.BodyVal());
                else if (argIdx == itemArg) stk.Add(Val.ItemVal());
                else stk.Add(default);
                return;
            }

            if (op == OpCodes.Dup)
            {
                stk.Add(stk.Count > 0 ? stk[stk.Count - 1] : default);
                return;
            }

            if (op == OpCodes.Pop)
            {
                PopN(stk, 1);
                return;
            }

            if (op == OpCodes.Conv_R4 || op == OpCodes.Conv_R8 || op == OpCodes.Conv_I4 || op == OpCodes.Conv_I8)
                return;

            if (op == OpCodes.Sub)
            {
                Val b = Pop(stk);
                Val a = Pop(stk);
                if (a.Kind == ValKind.ItemCondition && b.Kind == ValKind.Const)
                    stk.Add(Val.CondMinus(b.Num));
                else if (a.Kind == ValKind.Const && b.Kind == ValKind.Const)
                    stk.Add(Val.FromConst(a.Num - b.Num));
                else
                    stk.Add(default);
                return;
            }

            if (op == OpCodes.Add || op == OpCodes.Mul || op == OpCodes.Div)
            {
                Val b = Pop(stk);
                Val a = Pop(stk);
                if (a.Kind == ValKind.Const && b.Kind == ValKind.Const)
                {
                    float res = op == OpCodes.Add ? a.Num + b.Num
                        : op == OpCodes.Mul ? a.Num * b.Num
                        : (b.Num != 0f ? a.Num / b.Num : float.NaN);
                    stk.Add(NutritionState.Finite(res) ? Val.FromConst(res) : default);
                }
                else
                {
                    stk.Add(default);
                }
                return;
            }

            if (op == OpCodes.Ldsfld && code.operand is FieldInfo sField)
            {
                if (TryReadStaticField(sField, out float fv))
                    stk.Add(Val.FromConst(fv));
                else
                    stk.Add(default);
                return;
            }

            if (op == OpCodes.Ldfld && code.operand is FieldInfo iField)
            {
                Val obj = Pop(stk);
                if (obj.Kind == ValKind.Item && iField.DeclaringType == typeof(Item) && iField.Name == "condition")
                    stk.Add(Val.CondVal());
                else
                    stk.Add(default);
                return;
            }

            if (op == OpCodes.Stfld && code.operand is FieldInfo stField)
            {
                Val val = Pop(stk);
                Val obj = Pop(stk);
                if (stField.DeclaringType == typeof(Item) && stField.Name == "condition")
                {
                    if (obj.Kind != ValKind.Item)
                    {
                        cur.HasUnknown = true;
                        return;
                    }
                    if (val.Kind == ValKind.ConditionMinus && val.Num > 0f && NutritionState.Finite(val.Num))
                    {
                        cur.MaxBite = Math.Max(cur.MaxBite, val.Num);
                        cur.MinMutates++;
                        cur.MaxMutates++;
                    }
                    else if (val.Kind == ValKind.Const && val.Num == 0f)
                    {
                        cur.MaxBite = Math.Max(cur.MaxBite, 1f);
                        cur.MinMutates++;
                        cur.MaxMutates++;
                    }
                    else
                    {
                        cur.HasUnknown = true;
                    }
                }
                return;
            }

            if (op == OpCodes.Call || op == OpCodes.Callvirt)
            {
                if (code.operand is MethodInfo call)
                {
                    HandleCall(call, cur);
                    return;
                }
                if (code.operand is ConstructorInfo ctor)
                {
                    PopN(stk, ctor.GetParameters().Length);
                    stk.Add(default);
                    return;
                }
            }

            if (op == OpCodes.Newobj && code.operand is ConstructorInfo nCtor)
            {
                PopN(stk, nCtor.GetParameters().Length);
                stk.Add(default);
                return;
            }

            // Generic fallback stack adjustment for remaining simple opcodes
            int pop = StackBehaviourCount(op.StackBehaviourPop);
            int push = StackBehaviourCount(op.StackBehaviourPush);
            PopN(stk, pop);
            for (int p = 0; p < push; p++) stk.Add(default);
        }

        private static void HandleCall(MethodInfo call, NodeState cur)
        {
            var stk = cur.Stack;
            int paramCount = call.GetParameters().Length;
            int totalPop = paramCount + (call.IsStatic ? 0 : 1);

            if (call.DeclaringType == typeof(Body))
            {
                if (call.Name == "Eat" && paramCount >= 2 && paramCount <= 3)
                {
                    var args = PopList(stk, paramCount);
                    Val recv = Pop(stk);
                    if (recv.Kind != ValKind.Body || args[0].Kind != ValKind.Const || args[0].Num <= 0f || !NutritionState.Finite(args[0].Num))
                    {
                        cur.HasUnknown = true;
                        return;
                    }
                    cur.MinFood += args[0].Num;
                    cur.MaxFood += args[0].Num;
                    cur.MinEats++;
                    cur.MaxEats++;
                    return;
                }

                if (call.Name == "Drink" && paramCount == 1)
                {
                    Val water = Pop(stk);
                    Val recv = Pop(stk);
                    if (recv.Kind != ValKind.Body || water.Kind != ValKind.Const || water.Num < 0f || !NutritionState.Finite(water.Num))
                    {
                        cur.HasUnknown = true;
                        return;
                    }
                    cur.MinWater += water.Num;
                    cur.MaxWater += water.Num;
                    return;
                }
            }

            if (!call.IsStatic && call.Name == "get_gameObject" && paramCount == 0)
            {
                Val recv = Pop(stk);
                stk.Add(recv.Kind == ValKind.Item ? Val.ItemVal() : default);
                return;
            }

            if (call.IsStatic && call.Name == "Destroy" && (paramCount == 1 || paramCount == 2)
                && call.DeclaringType != null && call.DeclaringType.Name == "Object")
            {
                if (paramCount == 2) Pop(stk);
                Val target = Pop(stk);
                if (target.Kind == ValKind.Item)
                {
                    cur.MaxBite = Math.Max(cur.MaxBite, 1f);
                    cur.MinMutates++;
                    cur.MaxMutates++;
                }
                return;
            }

            if (call.IsStatic && call.Name == "Max" && paramCount == 2
                && (call.DeclaringType == typeof(Math) || call.DeclaringType?.Name == "Mathf"))
            {
                Val b = Pop(stk);
                Val a = Pop(stk);
                if (a.Kind == ValKind.Const && a.Num == 0f && b.Kind == ValKind.ConditionMinus)
                    stk.Add(b);
                else if (b.Kind == ValKind.Const && b.Num == 0f && a.Kind == ValKind.ConditionMinus)
                    stk.Add(a);
                else if (a.Kind == ValKind.Const && b.Kind == ValKind.Const)
                    stk.Add(Val.FromConst(Math.Max(a.Num, b.Num)));
                else
                    stk.Add(default);
                return;
            }

            if (call.IsStatic && paramCount == 0 && call.Name.StartsWith("get_", StringComparison.Ordinal)
                && TryReadStaticProperty(call, out float pv))
            {
                stk.Add(Val.FromConst(pv));
                return;
            }

            PopN(stk, totalPop);
            if (call.ReturnType != typeof(void))
                stk.Add(default);
        }

        private static bool TryReadStaticField(FieldInfo field, out float value)
        {
            value = 0f;
            if (field == null || !field.IsStatic || !IsNumericType(field.FieldType)) return false;
            string ns = field.DeclaringType?.Namespace ?? "";
            if (ns.StartsWith("UnityEngine", StringComparison.Ordinal)) return false;
            try
            {
                float v = Convert.ToSingle(field.GetValue(null));
                if (!NutritionState.Finite(v)) return false;
                value = v;
                return true;
            }
            catch { return false; }
        }

        private static bool TryReadStaticProperty(MethodInfo getter, out float value)
        {
            value = 0f;
            if (getter == null || !getter.IsStatic || !IsNumericType(getter.ReturnType)) return false;
            string ns = getter.DeclaringType?.Namespace ?? "";
            if (ns.StartsWith("UnityEngine", StringComparison.Ordinal) || ns.StartsWith("System", StringComparison.Ordinal))
                return false;
            try
            {
                float v = Convert.ToSingle(getter.Invoke(null, null));
                if (!NutritionState.Finite(v)) return false;
                value = v;
                return true;
            }
            catch { return false; }
        }

        private static bool IsNumericType(Type t) =>
            t == typeof(float) || t == typeof(double) || t == typeof(int) || t == typeof(long)
            || t == typeof(short) || t == typeof(byte);

        private static int ArgIndex(CodeInstruction code)
        {
            if (code.opcode == OpCodes.Ldarg_0) return 0;
            if (code.opcode == OpCodes.Ldarg_1) return 1;
            if (code.opcode == OpCodes.Ldarg_2) return 2;
            if (code.opcode == OpCodes.Ldarg_3) return 3;
            return Convert.ToInt32(code.operand);
        }

        private static bool TryNumber(CodeInstruction code, out float value)
        {
            value = 0f;
            var op = code.opcode;
            if (op == OpCodes.Ldc_R4 || op == OpCodes.Ldc_R8 || op == OpCodes.Ldc_I4 || op == OpCodes.Ldc_I4_S)
            {
                value = Convert.ToSingle(code.operand);
                return NutritionState.Finite(value);
            }
            if (op == OpCodes.Ldc_I4_M1) { value = -1f; return true; }
            if (op == OpCodes.Ldc_I4_0) { value = 0f; return true; }
            if (op == OpCodes.Ldc_I4_1) { value = 1f; return true; }
            if (op == OpCodes.Ldc_I4_2) { value = 2f; return true; }
            if (op == OpCodes.Ldc_I4_3) { value = 3f; return true; }
            if (op == OpCodes.Ldc_I4_4) { value = 4f; return true; }
            if (op == OpCodes.Ldc_I4_5) { value = 5f; return true; }
            if (op == OpCodes.Ldc_I4_6) { value = 6f; return true; }
            if (op == OpCodes.Ldc_I4_7) { value = 7f; return true; }
            if (op == OpCodes.Ldc_I4_8) { value = 8f; return true; }
            return false;
        }

        private static int PopCountForBranch(OpCode op)
        {
            if (op == OpCodes.Brtrue || op == OpCodes.Brtrue_S || op == OpCodes.Brfalse || op == OpCodes.Brfalse_S || op == OpCodes.Switch)
                return 1;
            return 2;
        }

        private static int StackBehaviourCount(StackBehaviour b)
        {
            switch (b)
            {
                case StackBehaviour.Pop0:
                case StackBehaviour.Push0:
                    return 0;
                case StackBehaviour.Pop1:
                case StackBehaviour.Popi:
                case StackBehaviour.Popref:
                case StackBehaviour.Push1:
                case StackBehaviour.Pushi:
                case StackBehaviour.Pushi8:
                case StackBehaviour.Pushr4:
                case StackBehaviour.Pushr8:
                case StackBehaviour.Pushref:
                    return 1;
                case StackBehaviour.Pop1_pop1:
                case StackBehaviour.Popi_pop1:
                case StackBehaviour.Popi_popi:
                case StackBehaviour.Popi_popi8:
                case StackBehaviour.Popi_popr4:
                case StackBehaviour.Popi_popr8:
                case StackBehaviour.Popref_pop1:
                case StackBehaviour.Popref_popi:
                case StackBehaviour.Push1_push1:
                    return 2;
                case StackBehaviour.Popi_popi_popi:
                case StackBehaviour.Popref_popi_popi:
                case StackBehaviour.Popref_popi_popi8:
                case StackBehaviour.Popref_popi_popr4:
                case StackBehaviour.Popref_popi_popr8:
                case StackBehaviour.Popref_popi_popref:
                case StackBehaviour.Popref_popi_pop1:
                    return 3;
                default:
                    return 0;
            }
        }

        private static Val Pop(List<Val> stk)
        {
            if (stk.Count == 0) return default;
            int idx = stk.Count - 1;
            Val v = stk[idx];
            stk.RemoveAt(idx);
            return v;
        }

        private static void PopN(List<Val> stk, int n)
        {
            int remove = Math.Min(n, stk.Count);
            if (remove > 0) stk.RemoveRange(stk.Count - remove, remove);
        }

        private static List<Val> PopList(List<Val> stk, int n)
        {
            var res = new List<Val>(n);
            for (int i = 0; i < n; i++) res.Add(default);
            for (int i = n - 1; i >= 0; i--) res[i] = Pop(stk);
            return res;
        }
    }
}
