using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using DDEN.LoongNova;
using HarmonyLib;
using Mono.Cecil;
using Instruction=Mono.Cecil.Cil.Instruction;

internal static class ActualIlChecks
{
    internal static void Run(string gameDir,Action<bool,string> check)
    {
        int before=0;
        void Assert(bool ok,string message) { before++;check(ok,message); }
        using(var game=AssemblyDefinition.ReadAssembly(Path.Combine(gameDir,"CasualtiesUnknown_Data/Managed/Assembly-CSharp.dll")))
        using(var mp=AssemblyDefinition.ReadAssembly(Path.Combine(gameDir,"BepInEx/plugins/Together/CasualtiesMP.dll")))
        {
            var targets=new[]{game.MainModule.GetType("Body").Methods.Single(m=>m.Name=="Attack" && m.Parameters.Count==2),
                mp.MainModule.GetType("Together.Body_Attack_MultiplayerPatch").Methods.Single(m=>m.Name=="BodyAttack_StolenHitEffectsOrWhatever")};
            foreach(var method in targets)
            {
                var original=Convert(method);
                var emitted=ExoClawWear.Transpile(original,typeof(Body).GetMethod("Attack")).ToList();
                Assert(emitted.Count==original.Count+4,"actual installed IL accepts exactly one wear guard: "+method.FullName);
                Assert(emitted.Count(i=>i.operand is MethodInfo call && call.DeclaringType==typeof(ExoClawWear) && call.Name=="TryAbsorb")==1,"actual installed IL gets one redirect only");
                Assert(original.Count(i=>i.operand is MethodInfo call && call.DeclaringType==typeof(ExoClawWear))==0,"original metadata instruction list remains untouched");
                var changed=original.Select(i=>new CodeInstruction(i)).ToList();
                var store=changed.FindIndex(i=>i.opcode==OpCodes.Stfld && i.operand is FieldInfo f && f.Name=="clawHealth");
                changed[store-2].operand=0.4f;
                bool rejected=false; try { ExoClawWear.Transpile(changed,typeof(Body).GetMethod("Attack")).ToList(); }
                catch(InvalidOperationException) { rejected=true; }
                Assert(rejected,"changed native wear pattern must fail closed");
            }
        }
        Console.WriteLine("PASS "+before+" claw matcher checks using complete IL from installed Assembly-CSharp and CasualtiesMP; metadata only, no Unity assembly loaded into execution.");
    }
    private static List<CodeInstruction> Convert(MethodDefinition method)
    {
        var opcodes=typeof(OpCodes).GetFields(BindingFlags.Static|BindingFlags.Public)
            .Where(f=>f.FieldType==typeof(OpCode)).Select(f=>(OpCode)f.GetValue(null)).ToDictionary(op=>op.Value);
        var generator=new DynamicMethod("ClawIlLabels",typeof(void),Type.EmptyTypes).GetILGenerator();
        var converted=method.Body.Instructions.ToDictionary(i=>i,i=>new CodeInstruction(opcodes[i.OpCode.Value]));
        foreach(var item in method.Body.Instructions)
        {
            var code=converted[item];
            if(item.Operand is Instruction target)
            {
                // Each branch receives its own label, matching Harmony's distinct-label representation.
                var label=generator.DefineLabel(); code.operand=label; converted[target].labels.Add(label);
            }
            else if(item.Operand is FieldReference field)
            {
                Type type=field.DeclaringType.FullName=="Body"?typeof(Body):field.DeclaringType.FullName=="Limb"?typeof(Limb):null;
                code.operand=(object)type?.GetField(field.Name)??field;
            }
            else if(item.Operand is MethodReference call && call.DeclaringType.FullName=="UnityEngine.Random" && call.Name=="get_value")
                code.operand=typeof(UnityEngine.Random).GetProperty("value").GetMethod;
            else code.operand=item.Operand;
        }
        foreach(var handler in method.Body.ExceptionHandlers)
        {
            converted[handler.TryStart].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            converted[handler.HandlerStart].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginCatchBlock));
        }
        return method.Body.Instructions.Select(i=>converted[i]).ToList();
    }
}
