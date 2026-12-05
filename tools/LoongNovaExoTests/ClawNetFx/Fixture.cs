using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DDEN.LoongNova;

namespace UnityEngine
{
    public class Object { public static implicit operator bool(Object value)=>value!=null; }
    public struct Vector2 { public float x,y; }
    public static class Mathf { public static float Max(float a,float b)=>Math.Max(a,b); public static float Clamp01(float n)=>Math.Max(0,Math.Min(1,n)); }
    public static class Random { public static float value=>0; public static float Range(float min,float max)=>(min+max)/2; }
}
public class Item : UnityEngine.Object { public float condition=1; }
public class Prosthetic { public bool hasProsthetic; }
public class Limb { public Body body; public float skinHealth=100,muscleHealth=100,pain,bleedAmount; public Prosthetic prostheticInfo=new Prosthetic(); }
public class InventorySlot { public Limb limb; }
public class AttackInfo { public bool unarmed=true; }
public class Body : UnityEngine.Object
{
    public float clawHealth=100;
    public bool hit=true,otherInjury;
    public bool loopback,throwAfterEcho;
    public int handSlot;
    public InventorySlot[] slots;
    public PoweredExoskeleton Suit;
    public Body() { slots=new[]{new InventorySlot{limb=new Limb{body=this}}}; }
    public Limb GetAttackingLimb()=>slots[handSlot].limb;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool Attack(AttackInfo atk,int slot=0)
    {
        if(!hit)return false;
        if(otherInjury)slots[handSlot].limb.skinHealth-=5;
        if(atk.unarmed)
        {
            if(!GetAttackingLimb().prostheticInfo.hasProsthetic)
            {
                clawHealth-=0.3f;
                if(clawHealth<20f && UnityEngine.Random.value<0.1f)
                {
                    slots[handSlot].limb.skinHealth-=3;
                    slots[handSlot].limb.muscleHealth-=2;
                    slots[handSlot].limb.pain+=12;
                    slots[handSlot].limb.bleedAmount+=UnityEngine.Random.Range(0.35f,0.85f);
                }
            }
            else GetAttackingLimb().skinHealth-=0.35f;
        }
        return true;
    }
}
namespace Together
{
    public static class Body_Attack_MultiplayerPatch
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void BodyAttack_StolenHitEffectsOrWhatever(Body attacker,AttackInfo atk,float power=1,UnityEngine.Vector2 direction=default)
        {
            if(attacker.otherInjury)attacker.slots[attacker.handSlot].limb.skinHealth-=5;
            if(atk.unarmed)
            {
                attacker.clawHealth-=0.3f;
                if(attacker.clawHealth<20 && UnityEngine.Random.value<0.1f)
                {
                    var limb=attacker.slots[attacker.handSlot].limb;
                    limb.skinHealth-=3;
                    limb.muscleHealth-=2;
                    limb.pain+=12;
                    limb.bleedAmount+=UnityEngine.Random.Range(0.35f,0.85f);
                }
            }
        }
    }
}
namespace DDEN.Shared
{
    public static class Mp { public static bool IsRunning,IsServer; }
    public static class Reflect { public static Type Type(string name)=>typeof(Body).Assembly.GetType(name); }
}
namespace DDEN.LoongNova
{
    public class PoweredExoskeleton
    {
        public Item Item=new Item();
        public static PoweredExoskeleton Worn(Body body)=>body?.Suit;
    }
    public static class ExoPowerState { public static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value); }
    public class TestLog
    {
        public readonly List<string> Messages=new List<string>();
        public void Warn(string message) { Messages.Add(message); }
        public void Info(string message) { Messages.Add(message); }
        public void Exception(Exception error,string message) { throw new Exception(message,error); }
    }
    public static class LoongNovaPlugin { public const string Guid="com.dden.loongnova.test"; public static readonly TestLog Log=new TestLog(); }
}
internal static class Program
{
    private static int checks;
    private static void Check(bool value,string message) { checks++; if(!value)throw new Exception(message); }
    private static void Near(float value,float expected,string message)=>Check(Math.Abs(value-expected)<0.0001f,message+": "+value+" != "+expected);
    private static Body Equipped(float condition=1,float claw=100) => new Body { clawHealth=claw,Suit=new PoweredExoskeleton{Item=new Item{condition=condition}} };
    private static void Main(string[] args)
    {
        try { Run(); ActualIlChecks.Run(args[0],Check); }
        catch(Exception error)
        {
            for(var current=error;current!=null;current=current.InnerException)
                Console.WriteLine(current.GetType().FullName+": "+current.Message);
            Environment.ExitCode=1;
        }
    }
    private static void Run()
    {
        ExoClawWear.Install();
        if(!ExoClawWear.Ready)
            foreach(var instruction in HarmonyLib.PatchProcessor.GetOriginalInstructions(HarmonyLib.AccessTools.Method(typeof(Body),"Attack")))
                Console.WriteLine(instruction.ToString());
        Check(ExoClawWear.Ready,"exact native and MP fixture branches patched: "+string.Join(";",LoongNovaPlugin.Log.Messages));
        var attack=new AttackInfo();
        var plain=new Body(); plain.Attack(attack); Near(plain.clawHealth,99.7f,"unequipped claw wear remains native");
        var body=Equipped(); body.Attack(attack);
        Near(body.clawHealth,100,"claw self-wear redirected"); Near(body.Suit.Item.condition,0.997f,"exactly one armour wear debit");
        body=Equipped(1,10); body.otherInjury=true; body.Attack(attack);
        Near(body.clawHealth,10,"low original claw health does not bypass metal claws");
        Near(body.GetAttackingLimb().skinHealth,95,"unrelated simultaneous skin damage is preserved");
        Near(body.GetAttackingLimb().muscleHealth,100,"native claw self-injury muscle branch skipped");
        Near(body.GetAttackingLimb().pain,0,"native claw self-injury pain branch skipped");
        Near(body.GetAttackingLimb().bleedAmount,0,"native claw self-injury bleeding branch skipped");
        body=Equipped(0.001f,10); body.Attack(attack); Near(body.Suit.Item.condition,0,"small residual durability clamps to zero");
        Near(body.clawHealth,10,"last protected strike consumes the remaining armour");
        body.Attack(attack); Near(body.clawHealth,9.7f,"broken armour returns to native claw wear");
        Near(body.GetAttackingLimb().skinHealth,97,"broken armour restores native low-claw self-injury");
        body=Equipped(); body.hit=false; body.Attack(attack); Near(body.Suit.Item.condition,1,"missed attack does not charge armour");
        body.hit=true; body.Attack(new AttackInfo{unarmed=false}); Near(body.Suit.Item.condition,1,"ordinary weapon attack does not charge claws");
        body=Equipped(); body.GetAttackingLimb().prostheticInfo.hasProsthetic=true; body.Attack(attack);
        Near(body.Suit.Item.condition,1,"native prosthetic branch unaffected"); Near(body.GetAttackingLimb().skinHealth,99.65f,"prosthetic native damage remains intact");
        DDEN.Shared.Mp.IsRunning=true; DDEN.Shared.Mp.IsServer=false;
        body=Equipped(1,10); body.Attack(attack);
        Near(body.clawHealth,10,"client prediction does not injure protected claws"); Near(body.Suit.Item.condition,1,"client does not debit authoritative armour");
        DDEN.Shared.Mp.IsServer=true;
        Together.Body_Attack_MultiplayerPatch.BodyAttack_StolenHitEffectsOrWhatever(body,attack);
        Near(body.clawHealth,10,"host multiplayer path redirects claw injury"); Near(body.Suit.Item.condition,0.997f,"client plus host sequence debits armour once");
        Near(body.GetAttackingLimb().skinHealth,100,"multiplayer claw self-injury is skipped");
        var loopback=new HarmonyLib.Harmony("exo-tests.loopback");
        loopback.Patch(HarmonyLib.AccessTools.Method(typeof(Body),"Attack"),postfix:new HarmonyLib.HarmonyMethod(typeof(Program),"Echo"));
        body=Equipped(1,10); body.loopback=true; body.Attack(attack);
        Near(body.Suit.Item.condition,0.997f,"host native hit plus synchronous MP loopback debit once");
        Near(body.clawHealth,10,"host loopback does not reapply protected claw injury");
        body.Attack(attack); Near(body.Suit.Item.condition,0.994f,"another attack in the same frame gets a new debit");
        body=Equipped(0.001f,10); body.loopback=true; body.Attack(attack);
        Near(body.Suit.Item.condition,0,"host last protected swing exhausts armour once");
        Near(body.clawHealth,10,"host helper keeps last protected swing safe after armour reaches zero");
        body=Equipped(); body.loopback=true; body.throwAfterEcho=true;
        try { body.Attack(attack); Check(false,"expected loopback exception"); }
        catch(InvalidOperationException) { Check(true,"original failure propagates through finalizer"); }
        body.throwAfterEcho=false; body.Attack(attack);
        Near(body.Suit.Item.condition,0.994f,"exception finalizer clears absorbed scope for following attacks");
        loopback.UnpatchSelf();
        ExoClawWear.Stop(); body=Equipped(); DDEN.Shared.Mp.IsRunning=false; body.Attack(attack);
        Near(body.clawHealth,99.7f,"rollback restores native claw processing"); Near(body.Suit.Item.condition,1,"rollback no longer debits armour");
        Console.WriteLine("PASS "+checks+" exoskeleton claw checks using actual HarmonyX on owned .NET Framework fixtures; no game process or save loaded.");
    }
    private static void Echo(Body __instance,AttackInfo atk,bool __result)
    {
        if(!__instance.loopback || !__result)return;
        Together.Body_Attack_MultiplayerPatch.BodyAttack_StolenHitEffectsOrWhatever(__instance,atk);
        if(__instance.throwAfterEcho)throw new InvalidOperationException("simulated MP send failure");
    }
}
