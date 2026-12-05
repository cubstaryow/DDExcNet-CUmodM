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
        private sealed class Profile { internal float Food, Water, Bite; }
        private static readonly Dictionary<MethodInfo, Profile> Cache = new Dictionary<MethodInfo, Profile>();
        internal static bool TryValue(Item item, out float nutrition)
        {
            nutrition = 0;
            if (item == null || item.id == "nondescriptcan" || item.Stats is LiquidItemInfo liquid && liquid.capacity > 0
                || item.GetComponent<WaterContainerItem>() != null || item.Stats.category != "food"
                || !item.Stats.usable || !NutritionState.Finite(item.condition) || item.condition <= 0) return false;
            var action = item.Stats.useAction;
            if (action == null || action.GetInvocationList().Length != 1) return false;
            var method = action.Method;
            if (!Cache.TryGetValue(method, out var profile)) Cache[method] = profile = Read(method);
            if (profile == null) return false;
            // Match the number of native bites, including a final partially remaining bite.
            double bites = Math.Ceiling(Math.Max(0, item.condition / profile.Bite - 0.00001));
            nutrition = (float)(bites * (profile.Food + profile.Water * 5));
            return NutritionState.Finite(nutrition) && nutrition > 0;
        }
        private static Profile Read(MethodInfo method)
        {
            try
            {
                var reader = typeof(PatchProcessor).GetMethods().Single(m => m.Name == "GetOriginalInstructions" && !m.GetParameters()[1].ParameterType.IsByRef);
                var il = ((IEnumerable<CodeInstruction>)reader.Invoke(null, new object[] { method, null })).Where(c=>c.opcode!=OpCodes.Nop).ToArray();
                var profile = new Profile(); int foods=0, waters=0, deductions=0;
                for(int i=0;i<il.Length;i++)
                {
                    // Only forward branches that cannot skip nutrition/portion changes are safe to price.
                    if(il[i].opcode.FlowControl==FlowControl.Cond_Branch || il[i].opcode.FlowControl==FlowControl.Branch)
                    {
                        // A single initial `if (item.condition > 0)` guard is safe for nonempty input.
                        bool initialGuard=i==3 && (il[i].opcode==OpCodes.Ble_Un || il[i].opcode==OpCodes.Ble_Un_S
                            || il[i].opcode==OpCodes.Ble || il[i].opcode==OpCodes.Ble_S)
                            && il[0].opcode==(method.IsStatic?OpCodes.Ldarg_1:OpCodes.Ldarg_2)
                            && il[1].operand is FieldInfo check && check.DeclaringType==typeof(Item) && check.Name=="condition"
                            && Number(il[2],out float zero) && zero==0
                            && il.Last().opcode==OpCodes.Ret && ((System.Collections.IList)typeof(CodeInstruction).GetField("labels").GetValue(il.Last())).Contains(il[i].operand);
                        if(!initialGuard)
                        {
                            int destination=Array.FindIndex(il,c=>((System.Collections.IList)typeof(CodeInstruction).GetField("labels").GetValue(c)).Contains(il[i].operand));
                            if(destination<=i || il.Skip(i+1).Take(destination-i-1).Any(Sensitive))return null;
                        }
                    }
                    if(il[i].operand is MethodInfo call && call.DeclaringType==typeof(Body))
                    {
                        if(call.Name=="Eat")
                        {
                            int n=call.GetParameters().Length;
                            if(n<2 || n>3 || i<n+1 || !BodyArgument(il[i-n-1],method)
                                || !Number(il[i-n],out float food)) return null;
                            for(int j=i-n;j<i;j++) if(!Number(il[j],out _)) return null;
                            profile.Food=food;foods++;
                        }
                        else if(call.Name=="Drink")
                        {
                            if(i<2 || !BodyArgument(il[i-2],method) || !Number(il[i-1],out float water)) return null;
                            profile.Water=water;waters++;
                        }
                    }
                    if(il[i].opcode==OpCodes.Stfld && il[i].operand is FieldInfo field && field.DeclaringType==typeof(Item) && field.Name=="condition")
                    {
                        if(i<3 || il[i-1].opcode!=OpCodes.Sub || !Number(il[i-2],out float bite)
                            || !(il[i-3].operand is FieldInfo input) || input!=field) return null;
                        profile.Bite=bite;deductions++;
                    }
                }
                return foods==1 && waters<=1 && deductions==1 && profile.Food>0 && profile.Water>=0 && profile.Bite>0
                    && NutritionState.Finite(profile.Food+profile.Water+profile.Bite) ? profile : null;
            }
            catch { return null; }
        }
        private static bool Sensitive(CodeInstruction code)
            => code.operand is MethodInfo method && method.DeclaringType==typeof(Body) && (method.Name=="Eat" || method.Name=="Drink")
                || code.opcode==OpCodes.Stfld && code.operand is FieldInfo field && field.DeclaringType==typeof(Item) && field.Name=="condition";
        private static bool BodyArgument(CodeInstruction code,MethodInfo method)
            => method.IsStatic ? code.opcode==OpCodes.Ldarg_0 : code.opcode==OpCodes.Ldarg_1;
        private static bool Number(CodeInstruction code,out float value)
        {
            value=0;
            if(code.opcode==OpCodes.Ldc_R4 || code.opcode==OpCodes.Ldc_R8 || code.opcode==OpCodes.Ldc_I4 || code.opcode==OpCodes.Ldc_I4_S)
            { value=Convert.ToSingle(code.operand);return true; }
            if(code.opcode==OpCodes.Ldc_I4_0){value=0;return true;}
            if(code.opcode==OpCodes.Ldc_I4_1){value=1;return true;}
            if(code.opcode==OpCodes.Ldc_I4_2){value=2;return true;}
            return false;
        }
    }
}
