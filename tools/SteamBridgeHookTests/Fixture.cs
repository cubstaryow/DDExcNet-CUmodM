using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using DDEN.SteamBridge;
using HarmonyLib;
using LiteNetLib;
using LiteNetLib.Utils;

namespace LiteNetLib.Utils
{
    public class NetDataWriter { public byte[] Data = new byte[0]; public int Length => Data.Length; public byte[] CopyData()=>Data.ToArray(); public void Put(byte[] data,int offset,int length){Data=data.Skip(offset).Take(length).ToArray();} public void Put(string value){Data=System.Text.Encoding.UTF8.GetBytes(value);} }
    public class Reader { public byte[] Data; public byte[] GetRemainingBytes()=>Data; public void SetSource(byte[] value){Data=value;} }
}
namespace LiteNetLib { public class ConnectionRequest { public IPEndPoint RemoteEndPoint = new IPEndPoint(IPAddress.Loopback,12345); public Reader Data=new Reader(); public bool Rejected; public void Reject(byte[] data,int offset,int length,bool force){Rejected=true;} } }
namespace Steamworks
{
    public struct CSteamID { public ulong m_SteamID; }
    public static class SteamUser { public static CSteamID GetSteamID()=>new CSteamID{m_SteamID=77}; }
    public static class SteamMatchmaking
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public static bool SetLobbyData(CSteamID id,string key,string value){throw new Exception("native metadata escaped capture");}
        [MethodImpl(MethodImplOptions.NoInlining)] public static bool SetLobbyMemberLimit(CSteamID id,int limit){throw new Exception("native limit escaped capture");}
    }
}
namespace DDEN.SteamBridge
{
    internal class BridgePlugin { public const string Guid="com.dden.steambridge"; internal object Gateway; internal bool ServerActive; internal bool Active=>ServerActive||Gateway!=null; internal int Port=7790; internal byte[] Token; internal MpAdapter Mp=new MpAdapter(); }
    internal class MpAdapter
    {
        internal const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
        internal bool Dedicated=true;
        internal Type Type(string name)=>typeof(MpAdapter).Assembly.GetType("Together."+name,true);
        internal MethodInfo Method(string type,string name)=>Type(type).GetMethods(All).Single(m=>m.Name==name);
        internal object Call(string type,string name,params object[] args)=>Method(type,name).Invoke(null,args);
    }
}
namespace Together
{
    public interface IListener { void OnConnectionRequest(ConnectionRequest request); }
    public class TransportLiteNetLib:IListener
    {
        [MethodImpl(MethodImplOptions.NoInlining)] void IListener.OnConnectionRequest(ConnectionRequest request)
        { Net.ValidateNewClientHandshake(null,true,true); BasePlayer.ServerCreatePlayer("player",0,null,false); if(Test.Throw)throw new Exception("original"); }
        [MethodImpl(MethodImplOptions.NoInlining)] public static bool OnWantToConnect(string address,Mode mode)=>true;
    }
    public enum Mode {Client,Host}
    public static class TransportSteamworks
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public static bool OnWantToHostLobby()=>true;
        [MethodImpl(MethodImplOptions.NoInlining)] public static bool OnWantToJoinLobby()=>true;
    }
    public static class BasePlayer { [MethodImpl(MethodImplOptions.NoInlining)] public static void ServerCreatePlayer(string name,ulong id,object color,bool host){Test.LastId=id;} }
    public static class Net { [MethodImpl(MethodImplOptions.NoInlining)] public static void ValidateNewClientHandshake(object reader,bool name,bool privileged){Test.Name=name;Test.Privileged=privileged;} }
    public static class BanList { public static bool IsBanned(ulong id)=>id==666; }
    public static class Multiplayer
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public static string[] GetModGUIDs()=>new[]{"normal",BridgePlugin.Guid};
        [MethodImpl(MethodImplOptions.NoInlining)] public static NetDataWriter GetClientConnectIntroductionPacket(){var w=new NetDataWriter();w.Put(new byte[]{1,2,3},0,3);return w;}
    }
    public static class KSteam
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public static void Server_UpdateLobbyData(){Steamworks.SteamMatchmaking.SetLobbyMemberLimit(default,8);Steamworks.SteamMatchmaking.SetLobbyData(default,"COOP_MOD_VERSION","fixture");}
        [MethodImpl(MethodImplOptions.NoInlining)] public static void OnLobbyEnter(){Test.Callbacks++;}
        public static void OnLobbyDataUpdate(){} public static void OnLobbyChatUpdate(){} public static void OnLobbyChatMsg(){} public static void OnLobbyKicked(){} public static void OnLobbyGameCreated(){} public static void UpdateRichPresence(){} public static void OnGameLobbyJoinRequested(){} public static void OnGameRichPresenceJoinRequested(){}
    }
}
public static class Test
{
    public static ulong LastId; public static bool Name,Privileged,Throw;public static int Callbacks;
    private static int checks;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
    public static int Main()
    {
        try { return Run(); }
        catch(Exception error) { Console.WriteLine(error.GetType().FullName);Console.WriteLine(error.Message);return 1; }
    }
    public static int Run()
    {
        var owner=new DDEN.SteamBridge.BridgePlugin{ServerActive=true,Token=Enumerable.Repeat((byte)42,32).ToArray()};BridgeHooks.Owner=owner;
        var h=new Harmony("dden.bridge.fixture");BridgeHooks.Install(h,owner.Mp);
        var listener=(Together.IListener)new Together.TransportLiteNetLib();
        ConnectionRequest Request(ulong id)=>new ConnectionRequest{Data=new Reader{Data=BridgeProtocol.Wrap(owner.Token,id,new byte[]{1,2,3})}};
        var request=Request(123);listener.OnConnectionRequest(request);Check(LastId==123,"Steam ID reaches creation");Check(!Name&&!Privileged,"Steam validation without privilege bypass");Check(request.Data.Data.SequenceEqual(new byte[]{1,2,3}),"envelope removed");
        Together.BasePlayer.ServerCreatePlayer("plain",0,null,false);Check(LastId==0,"context restored");
        Throw=true;try{listener.OnConnectionRequest(Request(321));}catch{}Throw=false;Together.BasePlayer.ServerCreatePlayer("plain",0,null,false);Check(LastId==0,"exception context restored");
        var banned=Request(666);listener.OnConnectionRequest(banned);Check(banned.Rejected,"Steam ban enforced");
        var outside=Request(123);outside.RemoteEndPoint=new IPEndPoint(IPAddress.Parse("192.0.2.1"),1);listener.OnConnectionRequest(outside);Check(outside.Rejected,"nonlocal rejected");
        var wrong=Request(123);wrong.Data.Data[8]^=1;listener.OnConnectionRequest(wrong);Check(wrong.Rejected,"pairing rejected");
        var snapshot=BridgeHooks.Export(owner.Mp,7790);Check(snapshot.Limit==8&&snapshot.Data["COOP_MOD_VERSION"]=="fixture","native metadata captured");Check(BridgeHooks.Capture==null,"capture scope reset");
        Check(Together.Multiplayer.GetModGUIDs().SequenceEqual(new[]{"normal"}),"only bridge excluded");
        owner.ServerActive=false;owner.Gateway=new object();
        var intro=Together.Multiplayer.GetClientConnectIntroductionPacket();var inner=BridgeProtocol.Unwrap(owner.Token,intro.Data,out ulong own);Check(own==77&&inner.SequenceEqual(new byte[]{1,2,3}),"owner introduction authenticated");
        Together.KSteam.OnLobbyEnter();Check(Callbacks==0,"ordinary lobby callback suppressed");
        Check(!Together.TransportSteamworks.OnWantToHostLobby()&&!Together.TransportSteamworks.OnWantToJoinLobby(),"ordinary Steam transport cannot replace gateway");
        Check(Together.TransportLiteNetLib.OnWantToConnect("127.0.0.1:7790",Together.Mode.Client),"local client permitted");
        Check(!Together.TransportLiteNetLib.OnWantToConnect("127.0.0.1:7790",Together.Mode.Host),"gateway cannot become simulation host");
        owner.Gateway=null;Check(Together.Multiplayer.GetModGUIDs().Length==2,"disabled original behavior");
        h.UnpatchSelf();Together.KSteam.OnLobbyEnter();Check(Callbacks==1,"unpatch restores callback");
        Console.WriteLine("PASS "+checks+" real HarmonyX bridge fixture checks; no Steam or game invoked.");return 0;
    }
}
