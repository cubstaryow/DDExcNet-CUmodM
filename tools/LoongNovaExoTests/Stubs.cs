// These stubs model object ownership, clock and message delivery only. They do not run Unity or Together.
using Newtonsoft.Json.Linq;
using System.Reflection;
namespace UnityEngine
{
    public class Object
    {
        public static int Destroyed;
        public static void Destroy(Object obj) { Destroyed++; }
    }
    public class GameObject : Object
    {
        private readonly Dictionary<Type, Component> _components = new();
        public readonly Transform transform;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public T GetComponent<T>() where T : Component => _components.Values.OfType<T>().FirstOrDefault();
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
    public class Transform : Component { public Transform parent; public Vector3 position; }
    public struct Vector2 { public float x,y; public float sqrMagnitude => x*x+y*y; }
    public struct Vector3 { public float x,y,z; }
    public struct Quaternion { public static Quaternion identity => default; }
    public class Rigidbody2D { public Vector2 velocity; }
    public static class Mathf { public static float Clamp01(float value) => Math.Clamp(value,0,1); }
    public static class Time { public static float unscaledTime, deltaTime; public static int frameCount; }
}
public class Item : UnityEngine.Component { public string id; public float condition=1; public bool favourited; }
public class PlayerCamera { public static PlayerCamera main; public Body body; }
public class Limb : UnityEngine.Component { public Body body; public bool dismembered; }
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
    internal static class Registration { internal const string CellId="test-energy-card"; }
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
