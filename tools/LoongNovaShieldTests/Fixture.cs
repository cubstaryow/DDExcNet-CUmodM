using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using DDEN.LoongNova;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public static implicit operator bool(Object v) => v != null; public static void Destroy(Object o){} }
    public class GameObject : Object { public int layer; public Transform transform = new Transform(); public GameObject(string name=""){} public T AddComponent<T>() where T:Component,new(){return new T{transform=transform};} }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public readonly Dictionary<Type, Component> Parts = new Dictionary<Type, Component>();
        public T GetComponent<T>() where T : Component => this is T self ? self : Parts.TryGetValue(typeof(T), out var v) ? (T)v : null;
        public T GetComponentInParent<T>() where T : Component => GetComponent<T>();
    }
    public class MonoBehaviour : Component { }
    public class Transform : Object
    {
        public Transform parent;
        public bool IsChildOf(Transform ancestor){for(var p=parent;p!=null;p=p.parent)if(p==ancestor)return true;return false;}
        public Vector3 TransformVector(Vector3 v)=>TransformPoint(v)-position;
        public Vector3 localEulerAngles { get=>new Vector3(0,0,rotation);set=>rotation=value.z; }
        public void SetParent(Transform p,bool world=true){var old=position;var angle=eulerAngles;parent=p;if(world){position=old;eulerAngles=angle;}}
        public Vector3 localPosition, localScale=new Vector3(1,1,1);
        private float rotation;
        public Vector3 position { get=>parent==null?localPosition:parent.TransformPoint(localPosition);set=>localPosition=parent==null?value:parent.InverseTransformPoint(value); }
        public Vector3 eulerAngles { get=>new Vector3(0,0,rotation+(parent?.eulerAngles.z??0));set=>rotation=value.z-(parent?.eulerAngles.z??0); }
        public Vector3 lossyScale { get { var s=parent?.lossyScale??new Vector3(1,1,1);return new Vector3(s.x*localScale.x,s.y*localScale.y,s.z*localScale.z); } }
        public Vector3 TransformPoint(Vector3 v){float a=eulerAngles.z*Mathf.Deg2Rad;var s=lossyScale;return position+new Vector3(v.x*s.x*Mathf.Cos(a)-v.y*s.y*Mathf.Sin(a),v.x*s.x*Mathf.Sin(a)+v.y*s.y*Mathf.Cos(a),v.z);}
        public Vector3 InverseTransformPoint(Vector3 v){v=v-position;float a=-eulerAngles.z*Mathf.Deg2Rad;var s=lossyScale;return new Vector3((v.x*Mathf.Cos(a)-v.y*Mathf.Sin(a))/s.x,(v.x*Mathf.Sin(a)+v.y*Mathf.Cos(a))/s.y,v.z);}
        public void RotateAround(Vector3 pivot,Vector3 axis,float degrees){var v=position-pivot;float a=degrees*Mathf.Deg2Rad;position=pivot+new Vector3(v.x*Mathf.Cos(a)-v.y*Mathf.Sin(a),v.x*Mathf.Sin(a)+v.y*Mathf.Cos(a),v.z);eulerAngles=new Vector3(0,0,eulerAngles.z+degrees);}
    }
    public struct Vector2
    {
        public float x,y;
        public Vector2(float a,float b) { x=a;y=b; }
        public float sqrMagnitude => x*x+y*y;
        public Vector2 normalized { get { float l=(float)Math.Sqrt(sqrMagnitude);return l==0?zero:new Vector2(x/l,y/l); } }
        public static Vector2 zero => new Vector2();
        public static implicit operator Vector2(Vector3 a)=>new Vector2(a.x,a.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new Vector2(a.x-b.x,a.y-b.y);
        public static Vector2 operator *(Vector2 a,float b)=>new Vector2(a.x*b,a.y*b);
        public static float SignedAngle(Vector2 a,Vector2 b)=>Mathf.Atan2(a.x*b.y-a.y*b.x,Dot(a,b))*Mathf.Rad2Deg;
        public static float Dot(Vector2 a,Vector2 b)=>a.x*b.x+a.y*b.y;
        public static float Distance(Vector2 a,Vector2 b)=>(float)Math.Sqrt((a-b).sqrMagnitude);
    }
    public struct Vector3
    {
        public float x,y,z;
        public static Vector3 zero=>new Vector3();
        public static Vector3 forward=>new Vector3(0,0,1);
        public Vector3(float a,float b,float c){x=a;y=b;z=c;}
        public static implicit operator Vector3(Vector2 a)=>new Vector3(a.x,a.y,0);
        public static Vector3 operator *(Vector3 a,float b)=>new Vector3(a.x*b,a.y*b,a.z*b);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
    }
    public static class Mathf
    {
        public const float Rad2Deg=57.29578f,Deg2Rad=0.017453292f,PI=(float)Math.PI;
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float MoveTowards(float a,float b,float step)=>Math.Abs(b-a)<=step?b:a+Math.Sign(b-a)*step;
        public static float Abs(float a)=>Math.Abs(a); public static float Sign(float a)=>Math.Sign(a);
        public static float Sin(float a)=>(float)Math.Sin(a);
        public static float Cos(float a)=>(float)Math.Cos(a);
        public static float Atan2(float a,float b)=>(float)Math.Atan2(a,b);
        public static float Clamp(float a,float b,float c)=>Math.Max(b,Math.Min(c,a));
    }
    public class AudioSource : Object { }
    public class Joint2D : Component { public Vector2 anchor; }
    public class Sprite : Object { public float pixelsPerUnit=44f/4.8f; }
    public class SpriteRenderer : Component { public Sprite sprite; public bool flipX,enabled=true; public object sharedMaterial,color;public int sortingLayerID,sortingOrder; }
    public class Collider2D : Component { public int Hits; }
    public struct ContactPoint2D { public Vector2 normal; }
    public class Collision2D { public Collider2D collider; public int contactCount=1; public Vector2 relativeVelocity; public ContactPoint2D contact; public ContactPoint2D GetContact(int i)=>contact; }
    public class Rigidbody2D : Component
    {
        public int Forces;
        [MethodImpl(MethodImplOptions.NoInlining)] public void AddForce(Vector2 force){Forces++;}
    }
    public class Animator { public Transform transform=new Transform(); public bool Gun; public float Angle; public void SetBool(string n,bool v){if(n=="gun")Gun=v;} public void SetFloat(string n,float v){if(n=="gunangle")Angle=v;} }
    public class LineRenderer : Component { public void SetPosition(int i, Vector3 p){} }
    public static class Time { public static float time;public static float deltaTime=1f/60; }
    public struct RaycastHit2D
    { public Collider2D collider; public float distance; public Vector2 point; public Transform transform => collider.transform; }
    public static class Physics2D
    {
        public static RaycastHit2D[] Rays;
        public static Collider2D[] Overlaps;
        [MethodImpl(MethodImplOptions.NoInlining)] public static RaycastHit2D[] RaycastAll(Vector2 p,Vector2 d,float n,int mask)=>Rays;
        [MethodImpl(MethodImplOptions.NoInlining)] public static Collider2D[] OverlapCircleAll(Vector2 p,float n)=>Overlaps;
    }
}
public class Item : Component { public string id; public float condition=1; public bool Powered=true; public double Energy=100000; }
public class Limb : Component
{
    public Transform animLimb; public Body body; public float muscleHealth=100; public bool dismembered; public Joint2D joint=new Joint2D();
    [MethodImpl(MethodImplOptions.NoInlining)] public void Dismember(){dismembered=true;}
    [MethodImpl(MethodImplOptions.NoInlining)] public void OnCollisionEnter2D(Collision2D c){if(Math.Abs(Vector2.Dot(c.relativeVelocity,c.contact.normal))>body.jumpSpeed)muscleHealth-=10;}
}
public class Slot { public bool isHand; public Transform transform=new Transform(); public Limb[] useLimbs; }
public class Body : Component
{
    public Limb[] limbs=new[]{new Limb(),new Limb()}; public bool standing=true; public Talker talker;
    public float consciousness=100,hearingLoss,jumpSpeed=10,shock;public int Ragdolls;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Ragdoll(){Ragdolls++;}
    public bool isRight=true,conscious=true,crouching;
    public int handSlot;
    public float attackCooldown,bonusRot;
    public Vector3 targetLookPos=new Vector3(10,0,0);
    public Slot[] slots={new Slot{isHand=true},new Slot{isHand=true},new Slot()};
    public Item[] items=new Item[3];
    public float heightMultiplier=1; public Animator bodyAnimator=new Animator();public Animator armsAnimator=new Animator();
    public bool HoldingItem(int i)=>items[i]!=null;
    public Item GetItem(int i)=>items[i];
    public AttackInfo LastAttack;public Action OnAttack;public void Attack(AttackInfo a,int i){LastAttack=a;OnAttack?.Invoke();}
    public Action DuringVisuals;
    [MethodImpl(MethodImplOptions.NoInlining)] public void HandleVisuals(){DuringVisuals?.Invoke();}
}
public class PlayerCamera : Component { public static PlayerCamera main; public Body body; public Component shaker; public float threatMusicTime; }
public class BuildingEntity : Component { public string id; public bool animal; }
public class Talker : Component { public int Lines; [MethodImpl(MethodImplOptions.NoInlining)] public void Talk(string text){Lines++;} }
public static class Sound { public static int Played;[MethodImpl(MethodImplOptions.NoInlining)] public static AudioSource Play(string clip,Vector2 pos){Played++;return new AudioSource();} }
public class WorldComponent : Component { public WorldComponent(){Parts[typeof(BuildingEntity)]=new BuildingEntity();} }
public class CoilScript : WorldComponent { [MethodImpl(MethodImplOptions.NoInlining)] public void Shock(Limb limb){limb.muscleHealth-=10;} }
public class AttackInfo { public float damage,structuralDamage,distance,knockBack,cooldown,attackCooldownMult,staminaUse,rotateAmount,volume;public bool doAttackAnim,physicalSwing;public string[] swingSounds; }
public class FireInfo { public Vector2 pos,dir;public Transform ignoreTrans;public bool ignoreBody; }
public struct RangeF { public float max; }
public class ExplosionParams { public Vector2 position; public RangeF muscleDamage=new RangeF{max=60},skinDamage,bleedAmount; public float skinDamageChance,bleedChance,boneBreakChance,dislocationChance,disfigureChance,dismemberChance,shrapnelChance; }
public static class TurretScript
{
    [MethodImpl(MethodImplOptions.NoInlining)] public static void Shoot(FireInfo info)
    { foreach(var hit in Physics2D.RaycastAll(info.pos,info.dir,200,0)) hit.collider.Hits++; }
}
public static class WorldGeneration
{
    [MethodImpl(MethodImplOptions.NoInlining)] public static void CreateExplosion(ExplosionParams param)
    { foreach(var hit in Physics2D.OverlapCircleAll(param.position,12)) hit.Hits++; }
}
namespace DDEN.Shared { public static class Mp {public static bool IsRunning,IsServer=true;} public static class Reflect { public static object GetInstance(object o,string n)=>o?.GetType().GetField(n)?.GetValue(o); public static Type Type(string n)=>typeof(Reflect).Assembly.GetType(n); } }
namespace DDEN.LoongNova
{
    internal static class PodSalvage {internal static BuildingEntity Target;internal static BuildingEntity Building(int id)=>Target;}
    internal static class ShieldResources {
      public static int Spends;
      public static bool Powered(Item i)=>i!=null && i.condition>0 && ShieldRules.Powered(i.Powered,i.Energy);
      public static void Spend(Item i,bool powered,bool radiation=false){if(radiation&&powered)return;if(DDEN.Shared.Mp.IsRunning&&!DDEN.Shared.Mp.IsServer)return;Spends++;if(powered)i.Energy-=ShieldRules.GuardCost;else i.condition=ShieldRules.Wear(i.condition,ShieldRules.BlockWear);}
    }
    internal static class BreachTargets { internal static bool IsTrapId(string id)=>id=="piston"; }
    internal static class Registration
    { public const string ShieldId="shield";public static Sprite ShieldItemSprite=new Sprite(),ShieldHeldSprite=new Sprite(),ShieldGuardSprite=new Sprite(); }
}
namespace Together
{
    public struct knetid {public ushort id;}
    public class NetBody : Component {public Body body;}
    public struct ClientToServer_NetBodySyncPacket {
        [MethodImpl(MethodImplOptions.NoInlining)] public void Apply(NetBody target){target.body.shock=42;target.body.Ragdoll();}
    }
    public class ReferenceHealthPacket {
        public NetBody owner;
        [MethodImpl(MethodImplOptions.NoInlining)] public void Apply(NetBody target){target.body.shock=17;}
    }
    public static class TurretScript_Shoot_MultiplayerPatch
    {
        public static Limb[] Last;
        [MethodImpl(MethodImplOptions.NoInlining)] public static void ApplyShootDamages(Component gst,IEnumerable<Limb> hitLimbs)=>Last=hitLimbs.ToArray();
    }
    public static class TrapClaim
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public static void Relay(){ }
        [MethodImpl(MethodImplOptions.NoInlining)] public static void AcceptImpulse(knetid id,NetBody victim,bool valid){if(valid){Relay();Relay();}}
        [MethodImpl(MethodImplOptions.NoInlining)] public static void ApplyRaw(Limb victim){victim.muscleHealth-=15;victim.body.consciousness-=2;}
        [MethodImpl(MethodImplOptions.NoInlining)] public static void FromWorld(UnlistedHazard source,Limb victim){ApplyRaw(victim);}
        [MethodImpl(MethodImplOptions.NoInlining)] public static void AcceptProbe(knetid id,NetBody victim,bool valid){if(valid)ApplyRaw(victim.body.limbs[0]);}

        [MethodImpl(MethodImplOptions.NoInlining)] public static ushort ApplyBoomLocal(Body body,ExplosionParams param)=>1;
        public static int LimbHits;
        [MethodImpl(MethodImplOptions.NoInlining)] public static void ApplyBoomLimb(Limb limb,ExplosionParams param)=>LimbHits++;
    }
    public static class Body_Attack_MultiplayerPatch
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public static float DoPVPMeleeDamage(Body attacker,Limb target,out Vector2 knockback){knockback=new Vector2(1,0);return 20;}
    }
}
public class SoundCannon : WorldComponent
{
    public int Fired;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Fire(Body[] targets)
    { Fired++;foreach(var body in targets){body.consciousness-=69;body.hearingLoss+=60;body.talker?.Talk("hit");if(PlayerCamera.main && PlayerCamera.main.body==body)Sound.Play("tinnitus",transform.position);} }
}
public class JumpPadScript : WorldComponent
{
    public int Triggered;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Kick(Rigidbody2D target){Triggered++;target.AddForce(new Vector2(0,100));}
}
public class SpiderHandlerTBE : WorldComponent
{
    public int Bites;
    [MethodImpl(MethodImplOptions.NoInlining)] public void DamageLimb(Limb limb)
    { Bites++;limb.muscleHealth-=50;limb.Dismember(); }
}
public class UnlistedHazard : WorldComponent
{
    public int Attempts;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Stun(Body target){target.talker?.Talk("dizzy");target.consciousness-=30;target.shock+=20;target.Ragdoll();}
    [MethodImpl(MethodImplOptions.NoInlining)] public void MixedHit(Limb target){Stun(target.body);Hit(target);}
    [MethodImpl(MethodImplOptions.NoInlining)] public void Hit(Limb target){Attempts++;target.body.talker?.Talk("before damage");target.muscleHealth-=20;target.body.consciousness-=5;target.Dismember();}
    [MethodImpl(MethodImplOptions.NoInlining)] public void Heal(Limb target){target.muscleHealth+=20;target.body.consciousness+=5;target.body.talker?.Talk("healed");}
    [MethodImpl(MethodImplOptions.NoInlining)] public void NoDamage(Limb target){target.muscleHealth-=0;}
    [MethodImpl(MethodImplOptions.NoInlining)] public void Dig(){PlayerCamera.main.threatMusicTime=5;}
    public System.Collections.IEnumerator DelayedHit(Limb target){Attempts++;target.muscleHealth-=20;yield return null;}
}
public class OrdinaryTreatment : Component
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void Procedure(Limb target){target.muscleHealth-=2;}
}
static class Program
{
    static int checks;
    static void Check(bool ok,string message){checks++;if(!ok)throw new Exception(message);}
    static void Main() { try { Run(); } catch(Exception ex) { Console.WriteLine(ex.GetType().FullName); Console.WriteLine(ex.Message); if(ex.InnerException!=null){Console.WriteLine(ex.InnerException.GetType().FullName);Console.WriteLine(ex.InnerException.Message);} Environment.ExitCode=1; } }
    static void Run()
    {
        ShieldProtection.Install(new Harmony("shield.fixture"));
        ShieldDamageGuard.Install(new Harmony("shield.damage.fixture"));
        ShieldFeedback.Install(new Harmony("shield.feedback.fixture"));
        Check(!ShieldDamageGuard.ScanType(typeof(Together.ClientToServer_NetBodySyncPacket)) && !ShieldDamageGuard.ScanType(typeof(Together.NetBody)),
            "Value-type network packets and player state wrappers are never attack instrumentation targets");
        Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(Together.ClientToServer_NetBodySyncPacket),"Apply"))==null
            && Harmony.GetPatchInfo(AccessTools.Method(typeof(Together.ReferenceHealthPacket),"Apply"))==null,
            "Neither struct nor reference state replication Apply receives a shield patch");
        var body=new Body();body.items[0]=new Item{id=Registration.ShieldId};
        Check(BlastShield.Blocks(body,new Vector2(10,0)),"Main hand guards while standing");
        Check(BlastShield.Blocks(body,new Vector2(-10,0)),"Powered guard covers the rear");
        Check(!BlastShield.Blocks(body,Vector2.zero),"Internal explosion has no front direction");
        body.items[1]=body.items[0];body.items[0]=null;
        Check(!BlastShield.Guarding(body,1) && BlastShield.Blocks(body,new Vector2(10,0)),"Standing offhand retains passive physical protection");
        body.crouching=true;Check(BlastShield.Blocks(body,new Vector2(10,0)),"Crouched offhand guards");
        body.conscious=false;Check(!BlastShield.Guarding(body,1),"Unconscious body cannot use powered guard");body.conscious=true;
        var aimItem=body.items[1];
        body.items[0]=aimItem;body.items[1]=null;body.crouching=false;
        aimItem.Energy=0;
        body.targetLookPos=new Vector3(0,10,0);
        Check(!BlastShield.Guarding(body,0) && BlastShield.Aiming(body,0), "Empty card retains manual aiming without powered protection");
        ShieldPose.Apply(body);
        Check(Math.Abs(aimItem.transform.eulerAngles.z-25)<0.001, "Passive shield uses the same 25 degree elevation limit");
        Check(BlastShield.Protects(body,new Vector2(0,10),true,false)
            && !BlastShield.Protects(body,new Vector2(0,-10),true,false), "Raising a passive shield covers overhead but exposes below");
        body.targetLookPos=new Vector3(0,-10,0);
        ShieldPose.Apply(body);
        Check(Math.Abs(aimItem.transform.eulerAngles.z+25)<0.001
            && BlastShield.Protects(body,new Vector2(0,-10),true,false)
            && !BlastShield.Protects(body,new Vector2(0,10),true,false), "Lowering a passive shield covers feet at the existing depression limit");
        body.targetLookPos=new Vector3(10,0,0);
        Check(BlastShield.Protects(body,new Vector2(1,10),true,false)
            && BlastShield.Protects(body,new Vector2(0,10),true,false)
            && !BlastShield.Protects(body,new Vector2(-1,10),true,false), "Physical protection spans the entire front 180 degree half-plane including its boundary");
        Check(!BlastShield.Protects(body,new Vector2(10,0),false,false), "Manual aiming does not grant unpowered energy protection");
        aimItem.Energy=1000;body.items[0]=null;body.items[1]=aimItem;
        body.targetLookPos=new Vector3(0,10,0);Check(Math.Abs(BlastShield.Facing(body).y-(float)Math.Sin(25*Math.PI/180))<0.0001,"Upward clamp");
        body.targetLookPos=new Vector3(0,-10,0);Check(Math.Abs(BlastShield.Facing(body).y-(float)Math.Sin(-25*Math.PI/180))<0.0001,"Downward clamp");
        body.targetLookPos=new Vector3(10,0,0);
        var target=new Collider2D();target.Parts[typeof(Body)]=body;
        var front=new Collider2D();var behind=new Collider2D();
        Physics2D.Rays=new[]{new RaycastHit2D{collider=front,distance=1},new RaycastHit2D{collider=target,distance=2},new RaycastHit2D{collider=behind,distance=3}};
        var shot=new FireInfo{pos=new Vector2(10,0)};
        TurretScript.Shoot(shot);
        Check(front.Hits==1 && target.Hits==0 && behind.Hits==0,"Patched raycast stops at guarded body, preserving earlier collisions");
        body.crouching=false;TurretScript.Shoot(shot);Check(target.Hits==0 && behind.Hits==0,"Standing offhand physically intercepts bullets");body.crouching=true;
        Physics2D.Overlaps=new[]{front,target};WorldGeneration.CreateExplosion(new ExplosionParams{position=new Vector2(10,0)});
        Check(front.Hits==3 && target.Hits==0,"Explosion filter preserves unrelated objects");
        var limb=new Limb{body=body};var source=new Component();source.transform.position=new Vector3(10,0,0);
        Together.TurretScript_Shoot_MultiplayerPatch.ApplyShootDamages(source,new[]{limb});
        Check(Together.TurretScript_Shoot_MultiplayerPatch.Last.Length==0,"MP filters before limb damage and dismemberment loops");
        var blast=new ExplosionParams{position=new Vector2(10,0)};
        Check(Together.TrapClaim.ApplyBoomLocal(body,blast)==1,"MP local explosion preserves native hit claim");
        Together.TrapClaim.ApplyBoomLimb(limb,blast);Check(Together.TrapClaim.LimbHits==0,"MP host limb explosion suppressed");
        var attacker=new Body();attacker.transform.position=source.transform.position;
        Check(Together.Body_Attack_MultiplayerPatch.DoPVPMeleeDamage(attacker,limb,out var kb)==0 && kb.sqrMagnitude==0,"MP melee guards damage and knockback");
        body.isRight=false;body.targetLookPos=new Vector3(-10,0,0);
        Check(BlastShield.Blocks(body,new Vector2(10,0)) && BlastShield.Blocks(body,new Vector2(-10,0)),"Powered guard remains omnidirectional after turning");
        body.items[2]=body.items[1];body.items[1]=null;Check(!BlastShield.Blocks(body,new Vector2(-10,0)),"Backpack shield cannot guard");
        var item=body.items[2];body.items[2]=null;body.items[0]=item;
        var visual=new BlastShield();var renderer=new SpriteRenderer();
        visual.Parts[typeof(Item)]=item;visual.Parts[typeof(SpriteRenderer)]=renderer;visual.Parts[typeof(Body)]=body;
        item.Parts[typeof(BlastShield)]=visual;
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        typeof(BlastShield).GetMethod("Awake",flags).Invoke(visual,null);
        Action refresh=()=>typeof(BlastShield).GetMethod("LateUpdate",flags).Invoke(visual,null);
        refresh();Check(renderer.sprite==Registration.ShieldGuardSprite,"Main hand uses guard art");
        body.items[0]=null;body.items[1]=item;body.crouching=false;
        refresh();Check(renderer.sprite==Registration.ShieldHeldSprite,"Standing offhand uses passive art");
        body.crouching=true;refresh();Check(renderer.sprite==Registration.ShieldGuardSprite,"Crouched offhand uses guard art");
        body.conscious=false;refresh();Check(renderer.sprite==Registration.ShieldHeldSprite,"Unconscious state clears guard art");
        body.items[1]=null;refresh();Check(renderer.sprite==Registration.ShieldItemSprite,"Putting away restores inventory art");
        body.conscious=true;body.items[0]=item;body.targetLookPos=new Vector3(0,10,0);body.HandleVisuals();
        Check(Math.Abs(item.transform.eulerAngles.z+25)<0.01,"Live Harmony guard pose hook executes");
        body.isRight=true;body.targetLookPos=new Vector3(10,0,0);body.crouching=false;
        var cannon=new SoundCannon();cannon.transform.position=new Vector3(10,0,0);
        var exposed=new Body();cannon.Fire(new[]{body,exposed});
        Check(body.consciousness==100 && body.hearingLoss==0,"Sound shield prevents consciousness and hearing damage before writes");
        Check(exposed.consciousness==31 && exposed.hearingLoss==60 && cannon.Fired==1,"Protected player does not disable cannon or protect other players");
        var elder=new SpiderHandlerTBE();elder.transform.position=cannon.transform.position;
        elder.DamageLimb(limb);Check(!limb.dismembered && limb.muscleHealth==100 && elder.Bites==1,"Elder limb removal is intercepted before Dismember, attack still executes");
        elder.transform.position=new Vector3(-10,0,0);elder.DamageLimb(limb);
        Check(!limb.dismembered && limb.muscleHealth==100,"Powered guard stops rear elder attack");
        item.Energy=0;elder.DamageLimb(limb);item.Energy=1000;
        Check(limb.dismembered && limb.muscleHealth==50,"Unpowered rear elder attack still damages and removes limbs");
        body.items[1]=body.items[0];body.items[0]=null;cannon.Fire(new[]{body});
        Check(body.consciousness==31,"Standing offhand cannot stop sound");
        body.crouching=true;cannon.Fire(new[]{body});Check(body.consciousness==31,"Crouching offhand stops sound");
        var pad=new JumpPadScript();pad.transform.position=new Vector3(10,0,0);
        var rb=new Rigidbody2D();rb.Parts[typeof(Body)]=body;pad.Kick(rb);
        Check(rb.Forces==0 && pad.Triggered==1,"Guard blocks trap impulse without suppressing trap activation");
        pad.transform.position=new Vector3(-10,0,0);pad.Kick(rb);Check(rb.Forces==0,"Powered guard blocks rear trap impulse");
        body.items[0]=null;body.items[1]=item;body.crouching=false;body.handSlot=1;
        Check(!BlastShield.Guarding(body,1),"Selecting offhand attack must not enable standing guard");
        body.items[0]=item;body.items[1]=null;body.handSlot=0;body.talker=new Talker();body.talker.Parts[typeof(Body)]=body;
        PlayerCamera.main=new PlayerCamera{body=body};int sounds=Sound.Played;
        cannon.Fire(new[]{body});Check(body.talker.Lines==0 && Sound.Played==sounds,"Guard suppresses injury text and tinnitus");
        Sound.Play("tinnitus",new Vector2(0,0));Check(Sound.Played==sounds+1,"No suppression outside attack scope");
        item.Energy=0;cannon.transform.position=new Vector3(-10,0,0);cannon.Fire(new[]{body});Check(body.talker.Lines==1 && Sound.Played==sounds+2,"Unpowered rear hit retains text and tinnitus");item.Energy=1000;
        var coil=new CoilScript();coil.transform.position=new Vector3(-10,0,0);limb.muscleHealth=100;
        body.OnAttack=()=>coil.Shock(limb);BlastShield.Strike(body,item);
        Check(limb.muscleHealth==100 && body.LastAttack.damage==35 && body.LastAttack.structuralDamage==10,"Shield strike has 35 creature / 10 structure damage and scoped coil protection");
        float unchangedDurability=item.condition;
        for(int n=0;n<20;n++)BlastShield.Strike(body,item);
        Check(item.condition==unchangedDurability && body.LastAttack.cooldown==1,
            "Repeated shield attacks use a one-second interval without wearing the shield");
        item.Energy=0;coil.Shock(limb);item.Energy=1000;Check(limb.muscleHealth==90 && BlastShield.StrikingBody==null,"Coil immunity ends with the strike");
        body.OnAttack=()=>{throw new Exception("strike failure");};try{BlastShield.Strike(body,item);}catch(Exception){}Check(BlastShield.StrikingBody==null,"Failed strike cannot leak coil immunity");
        var arm=new[]{new Limb(),new Limb(),new Limb()};arm[0].transform.position=new Vector3(0,0,0);arm[1].transform.position=new Vector3(0.8f,0,0);arm[2].transform.position=new Vector3(1.6f,0,0);
        body.slots[0].useLimbs=arm;body.slots[0].transform.parent=arm[2].transform;body.slots[0].transform.localPosition=new Vector3(0.3f,0,0);item.transform.parent=body.slots[0].transform;
        item.Parts[typeof(SpriteRenderer)]=renderer;body.targetLookPos=new Vector3(10,0,0);Time.time=10;
        ShieldPose.Apply(body);Check(Vector2.Distance(item.transform.position,body.slots[0].transform.position)<0.001f,"Native hand and shield grip coincide without moving physical limbs");
        Check(Vector2.Distance(arm[0].transform.position,arm[1].transform.position)>0.79f && Vector2.Distance(arm[0].transform.position,arm[1].transform.position)<0.81f,"Shield rendering leaves original arm bone length unchanged");
        Check(arm[0].transform.position.x==0 && arm[1].transform.position.x==0.8f && arm[2].transform.position.x==1.6f
            && arm.All(part=>part.transform.eulerAngles.z==0) && !body.armsAnimator.Gun,
            "Shield does not impose a competing gun animation or alter physical arm bones in the rendering postfix");
        body.items[0]=null;body.items[1]=item;body.slots[1].useLimbs=arm;body.slots[1].transform=body.slots[0].transform;body.crouching=false;body.targetLookPos=new Vector3(0,10,0);
        ShieldPose.Apply(body);Check(item.transform.eulerAngles.z==0 && renderer.sprite==Registration.ShieldHeldSprite,"Passive shield stays upright and uses passive sprite");
        body.items[1]=null;body.items[2]=item;ShieldPose.Apply(body);refresh();Check(renderer.sprite==Registration.ShieldHeldSprite && !BlastShield.Guarding(body,2) && !BlastShield.Blocks(body,new Vector2(10,0)),"Back carry protects only rear physically");
        // A newly discovered world attacker needs no class-name registration.
        body.items[2]=null;body.items[0]=item;body.conscious=true;body.crouching=false;body.isRight=true;
        body.targetLookPos=new Vector3(10,0,0);item.Energy=1000;item.condition=1;limb.muscleHealth=100;limb.dismembered=false;
        var unknown=new UnlistedHazard();unknown.transform.position=new Vector3(10,0,0);
        int lines=body.talker.Lines;int spent=ShieldResources.Spends;unknown.Hit(limb);
        Check(body.talker.Lines==lines,"Pain text issued before damage is suppressed only when a real interception follows");
        Check(ShieldResources.Spends==spent+1 && item.Energy==950 && limb.muscleHealth==100 && !limb.dismembered,
            "Unlisted attacker: health, consciousness and limb removal share one real interception");
        int stunCost=ShieldResources.Spends;double stunEnergy=item.Energy;float consciousness=body.consciousness,shock=body.shock;int fallen=body.Ragdolls;
        unknown.Stun(body);
        Check(ShieldResources.Spends==stunCost && item.Energy==stunEnergy && body.consciousness==consciousness && body.shock==shock && body.Ragdolls==fallen,
            "Powered guard blocks stun, shock and forced ragdoll without energy or durability cost");
        Check(body.talker.Lines==lines,"Free stun interception still suppresses dizziness text");
        unknown.MixedHit(limb);
        Check(ShieldResources.Spends==stunCost+1 && item.Energy==stunEnergy-50 && limb.muscleHealth==100,
            "An attack with both stun and damage charges only the real damage interception once");
        spent=ShieldResources.Spends;unknown.NoDamage(limb);unknown.Heal(limb);unknown.Dig();
        Check(ShieldResources.Spends==spent && limb.muscleHealth==120 && PlayerCamera.main.threatMusicTime==5,
            "No-change writes, healing, digging and threat music must not consume resources");
        Check(body.talker.Lines==lines+1,"Healing dialogue is replayed because no damage was intercepted");
        new OrdinaryTreatment().Procedure(limb);
        Check(limb.muscleHealth==118 && ShieldResources.Spends==spent,"Player procedures without an external world attacker remain untouched");
        unknown.DelayedHit(limb).MoveNext();
        Check(limb.muscleHealth==118 && ShieldResources.Spends==spent+1,"Coroutine attacks recover the external owner automatically");
        var contact=new Collider2D();contact.transform.position=new Vector3(10,0,0);
        var collision=new Collision2D{collider=contact,relativeVelocity=new Vector2(100,0),contact=new ContactPoint2D{normal=new Vector2(1,0)}};
        spent=ShieldResources.Spends;limb.OnCollisionEnter2D(collision);
        Check(ShieldResources.Spends==spent,"Ground contact is not a shield interception");
        var hazardBuilding=new BuildingEntity();hazardBuilding.transform.position=contact.transform.position;contact.Parts[typeof(BuildingEntity)]=hazardBuilding;
        collision.relativeVelocity=new Vector2(1,0);limb.OnCollisionEnter2D(collision);
        Check(ShieldResources.Spends==spent,"Non-damaging world contact must not cost resources");
        collision.relativeVelocity=new Vector2(100,0);float health=limb.muscleHealth;limb.OnCollisionEnter2D(collision);
        Check(ShieldResources.Spends==spent+1 && limb.muscleHealth==health,"A genuinely damaging world impact is intercepted once");
        DDEN.Shared.Mp.IsRunning=true;DDEN.Shared.Mp.IsServer=false;spent=ShieldResources.Spends;unknown.Hit(limb);
        Check(ShieldResources.Spends==spent && limb.muscleHealth==health,"MP client predicts protection without authoritative resource deduction");
        DDEN.Shared.Mp.IsServer=true;unknown.Hit(limb);
        Check(ShieldResources.Spends==spent+1 && limb.muscleHealth==health,"MP host owns the single deduction for an actual hit");
        spent=ShieldResources.Spends;Together.TrapClaim.FromWorld(unknown,limb);
        Check(ShieldResources.Spends==spent+1 && limb.muscleHealth==health,"MP helper without a source parameter inherits its verified world caller and shares one receipt");
        PodSalvage.Target=hazardBuilding;body.limbs[0]=limb;spent=ShieldResources.Spends;
        var remote=new Together.NetBody{body=body};var networkId=new Together.knetid{id=12};
        Together.TrapClaim.AcceptProbe(networkId,remote,false);
        Check(ShieldResources.Spends==spent,"Rejected native MP hit claim consumes no shield resources");
        Together.TrapClaim.AcceptProbe(networkId,remote,true);
        Check(ShieldResources.Spends==spent+1 && limb.muscleHealth==health,"Accepted MP claim supplies source to its damage replay without replacing native validation");
        spent=ShieldResources.Spends;
        Together.TrapClaim.AcceptImpulse(networkId,remote,false);
        Check(ShieldResources.Spends==spent,"Rejected MP impulse request does not cost resources");
        Together.TrapClaim.AcceptImpulse(networkId,remote,true);
        Check(ShieldResources.Spends==spent+1,"Validated MP impulse relays charge the host once even when body effects run on the client");
        spent=ShieldResources.Spends;
        WorldGeneration.CreateExplosion(new ExplosionParams{position=new Vector2(10,0),muscleDamage=new RangeF{max=0}});
        Check(ShieldResources.Spends==spent,"Pure visual explosion does not count as another attack");
        var wall=new Collider2D();wall.gameObject.layer=6;
        var blockedRay=new[]{new RaycastHit2D{collider=wall,distance=1},new RaycastHit2D{collider=target,distance=2}};
        Check(ReferenceEquals(ShieldProtection.FilterShots(blockedRay,shot),blockedRay) && ShieldResources.Spends==spent,
            "A wall stops shield hit prediction; aiming through terrain cannot charge a shield");
        DDEN.Shared.Mp.IsRunning=false;
        body.items[0]=null;body.items[2]=item;item.transform.SetParent(body.slots[2].transform,true);
        body.limbs[1].transform.eulerAngles=new Vector3(0,0,45);ShieldPose.Apply(body);
        var back=(SpriteRenderer)typeof(BlastShield).GetField("_back",flags).GetValue(visual);
        Check(back.transform.parent==body.limbs[1].transform && item.transform.parent==body.slots[2].transform && !renderer.enabled && back.enabled,
            "Back visual is torso-parented while native slot ownership stays intact; original renderer is hidden");
        body.limbs[1].transform.eulerAngles=new Vector3(0,0,70);
        Check(Math.Abs(back.transform.eulerAngles.z-70)<0.001,"Back art follows torso angle without a pose update");
        Vector2 rear=ShieldPose.BackFacing(body);
        Check(BlastShield.Protects(body,rear*10,true,false) && !BlastShield.Protects(body,rear*-10,true,false),
            "Rear defense uses the torso orientation independently of sprite mirroring");
        body.limbs[1].transform.SetParent(body.transform,false);body.limbs[1].transform.localEulerAngles=Vector3.zero;
        body.isRight=true;body.transform.localScale=new Vector3(1,1,1);ShieldPose.Apply(body);
        Vector3 rightPoint=back.transform.TransformPoint(new Vector3(0.5f,1,0));
        body.isRight=false;body.transform.localScale=new Vector3(-1,1,1);ShieldPose.Apply(body);
        Vector3 leftPoint=back.transform.TransformPoint(new Vector3(0.5f,1,0));
        Check(Math.Abs(rightPoint.x+leftPoint.x)<0.0001f && Math.Abs(rightPoint.y-leftPoint.y)<0.0001f && back.transform.localScale.x>0,
            "Back artwork mirrors once through the body, producing symmetric left/right placement");
        body.items[2]=null;refresh();Check(renderer.enabled && !back.enabled && !renderer.flipX,"Dropping restores the original renderer and hides the torso attachment");
        body.isRight=true;body.transform.localScale=new Vector3(1,1,1);body.items[0]=item;body.handSlot=0;body.targetLookPos=new Vector3(10,0,0);
        body.slots[0].useLimbs=arm;body.slots[0].transform.parent=arm[2].transform;
        arm[0].animLimb=new Transform{position=new Vector3(0,0,0)};
        arm[1].animLimb=new Transform{position=new Vector3(0.5f,0.6f,0)};
        arm[2].animLimb=new Transform{position=new Vector3(1.1f,0.3f,0)};
        Vector3 gripLocal=arm[2].transform.InverseTransformPoint(body.slots[0].transform.position);
        Vector3 originalGrip=arm[2].animLimb.TransformPoint(gripLocal);
        Vector3[] originalAnim=arm.Select(part=>part.animLimb.position).ToArray();
        Vector3[] originalPhysics=arm.Select(part=>part.transform.position).ToArray();
        body.limbs[1].animLimb=new Transform{position=new Vector3(0,0.75f,0)};
        Check(visual.ArmPose.Prepare(body,0),"Soft arm correction accepts a complete standing animation rig");
        Check(arm[2].animLimb.TransformPoint(gripLocal).x>originalGrip.x && Math.Abs(visual.ArmPose.Tilt)<=16.001f,
            "Hand moves forward gently with bounded per-frame angular change, without changing artwork grip");
        Check(arm.Select((part,index)=>Vector2.Distance(part.transform.position,originalPhysics[index])<0.00001f).All(v=>v),
            "Soft solver modifies only animation bones, not physical limb transforms");
        visual.ArmPose.Restore();
        Check(arm.Select((part,index)=>Vector2.Distance(part.animLimb.position,originalAnim[index])<0.00001f).All(v=>v),
            "Restoring the animation rig prevents correction accumulation");
        bool sawCorrection=false;
        body.DuringVisuals=()=>{sawCorrection=arm[2].animLimb.TransformPoint(gripLocal).x>originalGrip.x;throw new Exception("native visual failure");};
        try{body.HandleVisuals();}catch(Exception){}
        Check(sawCorrection && arm.Select((part,index)=>Vector2.Distance(part.animLimb.position,originalAnim[index])<0.00001f).All(v=>v),
            "Harmony applies correction before native visuals and restores it even when native processing throws");
        body.DuringVisuals=null;
        Vector3 lastRunningGrip=Vector3.zero;
        for(int frame=0;frame<100;frame++)
        {
            float swing=frame%2==0?35:-35;
            for(int j=0;j<arm.Length;j++)
            {
                arm[j].animLimb.position=originalAnim[j];arm[j].animLimb.eulerAngles=new Vector3(0,0,0);
                arm[j].animLimb.RotateAround(originalAnim[0],Vector3.forward,swing);
            }
            Vector3[] runningInput=arm.Select(part=>part.animLimb.position).ToArray();
            visual.ArmPose.Prepare(body,0);
            Vector3 heldGrip=arm[2].animLimb.TransformPoint(gripLocal);
            if(frame>50)Check(Vector2.Distance(heldGrip,lastRunningGrip)<0.03f,
                "Alternating running swing must not pull the settled shield hand back and forth");
            lastRunningGrip=heldGrip;
            visual.ArmPose.Restore();
            Check(arm.Select((part,j)=>Vector2.Distance(part.animLimb.position,runningInput[j])<0.00001f).All(v=>v),
                "Each running frame restores the native animation exactly after copying the held pose");
        }
        body.standing=false;
        var looseAngle=new Vector3(0,0,37);item.transform.eulerAngles=looseAngle;
        Check(!visual.ArmPose.Prepare(body,0), "Ragdoll immediately releases arm pose");
        ShieldPose.Apply(body);
        Check(item.transform.eulerAngles.z==37, "Ragdoll retains native held shield rotation instead of imposing a guard pose");
        body.standing=true;

        Console.WriteLine("PASS "+checks+" shield direction / hand / native and MP patch fixture checks");
    }
}

