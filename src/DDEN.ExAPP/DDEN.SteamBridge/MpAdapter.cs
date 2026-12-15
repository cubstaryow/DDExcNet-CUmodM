using System;
using System.Linq;
using System.Reflection;

namespace DDEN.SteamBridge
{
    internal sealed class MpAdapter
    {
        internal readonly Assembly Assembly;
        internal const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        internal MpAdapter()
        {
            Assembly = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "CasualtiesMP");
            if (!ReviewedBuild(Assembly.ManifestModule.ModuleVersionId.ToString("D"))) throw new NotSupportedException("Only verified Together 5.5.5 / 5.5.6 / 5.5.8 / 5.5.9 builds are supported.");
        }
        internal static bool ReviewedBuild(string mvid) => mvid == "b3b58466-cc0d-42b6-910c-d744dd135db2"
            || mvid == "bc7fb9ce-a635-410e-87b8-006459d9580a"
            || mvid == "a7ff0e26-0642-4ca2-92d6-660abe5130ce"
            || mvid == "d98d46bf-d556-4f1d-8163-0a97ad081a09";
        internal Type Type(string name) => Assembly.GetType("Together." + name, true);
        internal MethodInfo Method(string type, string name) => Type(type).GetMethods(All).Single(m => m.Name == name);
        internal object Call(string type, string name, params object[] args) => Method(type, name).Invoke(null, args);
        internal object Value(string type, string name) => Type(type).GetProperty(name, All)?.GetValue(null) ?? Type(type).GetField(name, All)?.GetValue(null);
        internal bool Running => (bool)Value("Net", "IsRunning");
        internal bool Dedicated => (bool)Value("Net", "IsDedicatedServer");
        internal bool Client => (bool)Value("Net", "IsClient");
        internal void Join(int port)
        {
            if (Running) throw new InvalidOperationException("请先退出当前联机，再连接本机专服。");
            object mode = Enum.Parse(Type("Net+NetType"), "Client");
            var name = Type("UIMainMenu").GetField("USERINPUT_NAME", All);
            LocalJoinName.Connect(() => (string)name.GetValue(null), value => name.SetValue(null, value),
                value => (string)Call("Multiplayer", "SanitizeTextInput", value), () =>
                {
                    if (!(bool)Call("TransportLiteNetLib", "OnWantToConnect", "127.0.0.1:" + port, mode))
                        throw new IOExceptionProxy("无法启动本机客户端连接。");
                });
        }
        internal bool LocalConnected(int port)
        {
            if (!OwnsLocalConnection(port)) return false;
            object transport = Value("Net", "Transport");
            var peer = (LiteNetLib.NetPeer)transport.GetType().GetProperty("CLIENT_PEER", All).GetValue(transport);
            return peer?.ConnectionState == LiteNetLib.ConnectionState.Connected;
        }
        internal void DisconnectLocal(int port)
        {
            if (!OwnsLocalConnection(port)) return;
            try { Call("Multiplayer", "ShutdownNetwork"); }
            finally
            {
                // Also release a connecting peer if returning to the menu failed before reset.
                if (OwnsLocalConnection(port)) Call("Net", "ShutdownReset");
            }
        }
        private bool OwnsLocalConnection(int port)
        {
            object transport = Value("Net", "Transport");
            if (transport == null || transport.GetType() != Type("TransportLiteNetLib")) return false;
            string ip = (string)transport.GetType().GetField("ip", All).GetValue(transport);
            int actual = Convert.ToInt32(transport.GetType().GetField("port", All).GetValue(transport));
            return Client && ip == "127.0.0.1" && actual == port;
        }
        private sealed class IOExceptionProxy : Exception { internal IOExceptionProxy(string message) : base(message) { } }
    }
}
