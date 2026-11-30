using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace UnityEngine
{
    public class Object { }
    public class Component : Object
    {
        public GameObject gameObject { get; internal set; }
        public T[] GetComponentsInChildren<T>() => Array.Empty<T>();
    }
    public class Behaviour : Component { public bool enabled = true; public bool isActiveAndEnabled => enabled && gameObject != null && gameObject.activeInHierarchy; }
    public class MonoBehaviour : Behaviour { }
    public class GameObject : Object
    {
        public bool activeInHierarchy = true, activeSelf = true;
        public static int AddCalls;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Component AddComponent(Type type)
        {
            AddCalls++;
            var component = (Component)Activator.CreateInstance(type, true);
            component.gameObject = this;
            var awake = type.GetMethod("Awake", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (awake != null)
            {
                try { awake.Invoke(component, null); }
                catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); }
            }
            return component;
        }
    }
    public static class Time
    {
        private static int _frame;
        private static double _now;
        private static float _delta = .016f;
        public static int Reads;
        public static int frameCount { get { Reads++; return _frame; } set { _frame = value; } }
        public static double realtimeSinceStartupAsDouble { get { Reads++; return _now; } set { _now = value; } }
        public static float unscaledDeltaTime { get { Reads++; return _delta; } set { _delta = value; } }
        public static float deltaTime => unscaledDeltaTime;
    }
    public static class Input { public static bool GetKey(int key) => false; }
    public static class Physics2D { public static void SyncTransforms() { } }
    public static class Debug { public static void Log(object message) { } public static void LogWarning(object message) { } public static void LogError(object message) { } }
}
namespace BepInEx
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class BepInPlugin : Attribute
    {
        public string GUID { get; }
        public string Name { get; }
        public Version Version { get; }
        public BepInPlugin(string guid, string name, string version) { GUID = guid; Name = name; Version = new Version(version); }
    }
    public class BaseUnityPlugin : UnityEngine.MonoBehaviour { }
}
namespace BepInEx.Bootstrap
{
    public static class Chainloader
    {
        public static UnityEngine.GameObject ManagerObject = new UnityEngine.GameObject();
        public static Type[] PluginTypes = Array.Empty<Type>();
        public static int Starts;
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        public static void Start()
        {
            Starts++;
            foreach (Type type in PluginTypes) ManagerObject.AddComponent(type);
        }
    }
}
namespace BepInEx.Logging
{
    [Flags] public enum LogLevel { None = 0, Fatal = 1, Error = 2, Warning = 4, Message = 8, Info = 16, Debug = 32, All = 63 }
    public interface ILogSource : IDisposable { string SourceName { get; } event EventHandler<LogEventArgs> LogEvent; }
    public interface ILogListener : IDisposable { void LogEvent(object sender, LogEventArgs eventArgs); }
    public sealed class LogEventArgs : EventArgs
    {
        public object Data { get; }
        public LogLevel Level { get; }
        public ILogSource Source { get; }
        public LogEventArgs(object data, LogLevel level, ILogSource source) { Data = data; Level = level; Source = source; }
    }
    public sealed class ManualLogSource : ILogSource
    {
        public string SourceName { get; }
        public event EventHandler<LogEventArgs> LogEvent;
        public ManualLogSource(string name) { SourceName = name; }
        public void LogWarning(object message) { LogEvent?.Invoke(this, new LogEventArgs(message, LogLevel.Warning, this)); }
        public void Dispose() { }
    }
    public static class Logger
    {
        public static System.Collections.Generic.ICollection<ILogListener> Listeners { get; } = new System.Collections.Generic.List<ILogListener>();
        public static ManualLogSource CreateLogSource(string name) => new ManualLogSource(name);
    }
}
namespace LiteNetLib { public static class OwnedPeer { public static void Send() { } } }
