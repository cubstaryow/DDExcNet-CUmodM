// These stubs model object ownership, clock and message delivery only. They do not run Unity or Together.
using Newtonsoft.Json.Linq;
using System.Reflection;
namespace UnityEngine
{
    public class Object
    {
        public string name;
        public static int Destroyed;
        public static void Destroy(Object obj) { Destroyed++; }
    }
    public class GameObject : Object
    {
        private readonly Dictionary<Type, Component> _components = new();
        public readonly Transform transform;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public T GetComponent<T>() where T : Component => _components.Values.OfType<T>().FirstOrDefault();
        public bool TryGetComponent<T>(out T component) where T : Component { component=GetComponent<T>(); return component!=null; }
        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this }; _components[typeof(T)] = component;
            typeof(T).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(component, null);
            return component;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public T GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
    }
    public class MonoBehaviour : Component { public bool isActiveAndEnabled = true; }
    public class Transform : Component { public Transform parent; public Vector3 position,localScale,localPosition; }
    public struct Vector2
    {
        public float x,y; public Vector2(float x,float y) { this.x=x;this.y=y; } public float sqrMagnitude => x*x+y*y;
        public static Vector2 operator /(Vector2 v,float n)=>new(v.x/n,v.y/n);
        public static Vector2 operator *(Vector2 v,float n)=>new(v.x*n,v.y*n);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
    }
    public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z) { this.x=x;this.y=y;this.z=z; } }
    public struct Rect { public Vector2 size; public Rect(float width,float height) { size=new(width,height); } }
    public class Sprite : Object { public Rect rect; public Vector2 pivot; public float pixelsPerUnit; }
    public class SpriteRenderer : Component { public Sprite sprite; }
    public struct Quaternion { public static Quaternion identity => default; }
    public class Rigidbody2D { public Vector2 velocity; }
    public static class Mathf { public static float Clamp01(float value) => Math.Clamp(value,0,1); }
    public static class Time { public static float unscaledTime, deltaTime; public static int frameCount; }
}
public class ItemInfo { public string fullName,description; public Recognition rec=new(); public float wearableArmor=1; }
public class Recognition { public bool recognizable=true; }
public class Item : UnityEngine.Component
{
    public string id; public float condition=1; public bool favourited;
    public ItemInfo Stats=new(); public static ItemInfo GetItem(string id)=>new();
}
public class PlayerCamera { public static PlayerCamera main; public Body body; public Item dragItem; public (string,string) ItemHoverDescription(Item item)=>default; }
public class Limb : UnityEngine.Component
{
    public Body body; public bool dismembered;
    public readonly List<Item> Wearables=new();
    public List<Item> GetLimbWearables()=>Wearables;
    public float GetArmorReduction()=>1;
}
public class InventorySlot { public Limb limb; }
public class Wearable : UnityEngine.Component
{
    public UnityEngine.GameObject[] secondaryObjects; public string[] secondaryLimbs;
    public void CreateSprites(Body body) { }
}
public class Locale { public static void LoadLanguage() { } }
public class InvButton : UnityEngine.Component { public Item GetItem()=>null; public bool Overlaps(List<UnityEngine.EventSystems.RaycastResult> casts)=>true; }
public class Body : UnityEngine.Component
{
    public enum LimbNum { UpTorso }
    public Limb[] limbs;
    public bool conscious = true;
    public readonly HashSet<Item> Worn = new();
    public UnityEngine.Rigidbody2D rb = new();
    public UnityEngine.Vector2 moveDir;
    public bool HasWearable(Item item) => Worn.Contains(item);
    public Item GetWearableBySlotID(string slot, Limb limb) => Worn.FirstOrDefault();
    public void AutoPickUpItem(Item item) { }
    public float GetTotalEncumberance()=>0;
    public bool CanCombine(Item it1,Item it2)=>false;
    public void CombineItems(Item it1,Item it2) { }
    public void Jump() { }
    public Limb LimbByName(string name)=>limbs?.FirstOrDefault(l=>l.name==name);
    public void WearWearable(Item item) { }
}
namespace UnityEngine.EventSystems { public struct RaycastResult { public UnityEngine.GameObject gameObject; } }
namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class|AttributeTargets.Method,AllowMultiple=true)]
    public class HarmonyPatch : Attribute { public HarmonyPatch() { } public HarmonyPatch(Type type,string name) { } }
    public class HarmonyFinalizer : Attribute { }
    public class HarmonyPostfix : Attribute { }
    public class HarmonyPrefix : Attribute { }
    public class HarmonyPriority : Attribute { public HarmonyPriority(int priority) { } }
    public class HarmonyAfter : Attribute { public HarmonyAfter(string id) { } }
    public static class Priority { public const int First=0,Last=1; }
}
namespace CUCoreLib.Helpers
{
    public static class CustomInstantiate
    {
        public static int Created;
        public static UnityEngine.GameObject InstantiateReturn(string id, UnityEngine.Vector3 pos, UnityEngine.Quaternion rotation,float condition)
        { Created++; var go = new UnityEngine.GameObject(); var item = go.AddComponent<Item>(); item.id=id; item.condition=condition; return go; }
    }
}
namespace CUCoreLib.Saving
{
    public class SaveRestoreContext { }
    public interface IItemSaveProvider
    {
        int GetVersion(); JToken Capture(Item item,string key);
        void Restore(Item item,string key,JToken data,int version,SaveRestoreContext context);
    }
}
namespace CUCoreLib.Networking
{
    public static class MultiplayerBridge
    {
        public static Func<uint,JToken,JToken> Handler;
        public static void RegisterServerHandler(string channel,Func<uint,JToken,JToken> handler) { Handler=handler; }
    }
}
namespace DDEN.Shared
{
    internal static class Reflect { internal static Type Type(string name) => typeof(CUCoreLib.Networking.MultiplayerBridge); }
    internal static class Mp
    {
        internal static bool IsRunning,IsServer,CoreReady=true;
        internal static readonly List<JToken> Broadcasts = new();
        internal static Action<JToken> ClientHandler;
        internal static JToken LastRequest;
        internal static Action<JToken> PendingReply;
        internal static bool RegisterClientHandler(string channel,Action<JToken> callback) { ClientHandler=callback; return true; }
        internal static bool Broadcast(string channel,JToken packet) { Broadcasts.Add(packet.DeepClone()); return true; }
        internal static bool RequestServer(string channel,JToken packet,Action<JToken> callback) { LastRequest=packet; PendingReply=callback; return true; }
    }
}
namespace DDEN.LoongNova
{
    internal static class Registration { internal const string CellId="test-energy-card"; internal static string Text(string key)=>key; }
    internal static class ExoFeature { internal static bool Available=true; internal static void Fail(Exception error) { Available=false; } }
    internal static class ExoRegistration
    {
        internal static string Text(string key)=>key; internal static void RefreshText() { }
        internal static readonly Dictionary<string,UnityEngine.Sprite> Helmets=new();
        internal static UnityEngine.Sprite HelmetFor(string name)=>Helmets.GetValueOrDefault(name);
    }
    internal static class WeaponPatches { internal static bool IsTool(Item item)=>false; }
    internal static class EquipmentStatusText { internal static string Card(bool known,bool loaded,float energy,Func<string,string> text)=>""; }
    internal static class GravityBelt { internal static Body LocalBody; internal static bool Local(Body body) => !DDEN.Shared.Mp.IsRunning || body==LocalBody; }
    internal static class NetworkAccess
    {
        internal static object Connection = new();
        internal static readonly Dictionary<int,Item> Items=new();
        internal static readonly Dictionary<uint,Body> Bodies=new();
        internal static readonly HashSet<Item> Inaccessible=new();
        internal static int Id(Item item) => Items.FirstOrDefault(p=>p.Value==item).Key;
        internal static Item Item(int id) => Items.GetValueOrDefault(id);
        internal static Body Body(uint id) => Bodies.GetValueOrDefault(id);
        internal static bool CanAccess(Body body,Item item) => body!=null && item!=null && !Inaccessible.Contains(item);
        internal static bool Carries(Body body,Item item) => body!=null && body.Worn.Contains(item);
    }
    internal sealed class TestLog { internal readonly List<string> Warnings=new(); internal void Warn(string message) => Warnings.Add(message); }
    internal static class LoongNovaPlugin { internal static readonly TestLog Log=new(); }
}
