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

namespace UnityEngine
{
    public enum EventType { Layout, Repaint }
    public class Event { public static Event current=new Event(); public EventType type=EventType.Layout; }
    public struct Rect { public float x,y,width,height; public Rect(float x,float y,float width,float height){this.x=x;this.y=y;this.width=width;this.height=height;} }
    public class GUIContent { public GUIContent(string text){} }
    public static class GUI { public static bool enabled=true; }
    public static class Mathf { public static float Max(float a,float b)=>Math.Max(a,b); }
    public static class GUILayout
    {
        public static int Choice=-1;
        public static void Label(string text,object style,params object[] options){}
        public static void Space(float height){}
        public static object Height(float height)=>null;
        public static object ExpandWidth(bool value)=>null;
        public static int Toolbar(int selected,string[] labels,params object[] options)=>GUI.enabled&&Choice>=0?Choice:selected;
    }
    public static class GUILayoutUtility { public static Rect GetRect(float width,float height,params object[] options)=>new Rect{height=height}; }
}
namespace DDEN.Shared
{
    public static class DdenUI
    {
        public sealed class Style { public UnityEngine.Rect CalcSize(UnityEngine.GUIContent content)=>new UnityEngine.Rect(100,0,0,0); }
        public static readonly Style Row=new Style(),Center=new Style();
        public static bool Button(UnityEngine.Rect rect,string text,bool highlight)=>UnityEngine.GUI.enabled&&Array.IndexOf(new[]{"IP 直连","Steam","Steam 转接专服"},text)==UnityEngine.GUILayout.Choice;
    }
}
namespace LiteNetLib.Utils
{
    public class NetDataWriter { public byte[] Data = new byte[0]; public int Length => Data.Length; public byte[] CopyData()=>Data.ToArray(); public void Put(byte[] data,int offset,int length){Data=data.Skip(offset).Take(length).ToArray();} public void Put(string value){Data=System.Text.Encoding.UTF8.GetBytes(value);} }
    public class Reader { public byte[] Data; public byte[] GetRemainingBytes()=>Data; public void SetSource(byte[] value){Data=value;} }
}
namespace LiteNetLib { public class ConnectionRequest { public IPEndPoint RemoteEndPoint = new IPEndPoint(IPAddress.Loopback,12345); public Reader Data=new Reader(); public bool Rejected; public void Reject(byte[] data,int offset,int length,bool force){Rejected=true;} } }
namespace Steamworks
{
    public static class SteamFriends { public static string GetPersonaName()=>"本机 Steam 名"; }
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
    public sealed partial class BridgePlugin
    {
        public const string Guid="com.dden.steambridge"; internal object Gateway; internal bool ServerActive; internal bool Active=>ServerActive||Gateway!=null; internal int Port=7790; internal byte[] Token; internal MpAdapter Mp=new MpAdapter();
        private readonly Role _role=new Role(); private class Role{public string Value="Gateway";}
        public void DrawPage(UnityEngine.Rect area){Test.BridgeDraws++;}
        internal string Folder=System.IO.Path.GetTempPath(); internal void Note(string message) {} internal void TestInstallMenu()=>InstallLocalMenu();
        internal void TestRemoveMenu(){_menuHarmony.UnpatchSelf();_menuOwner=null;}
    }
    internal class MpAdapter
    {
        internal const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
        internal bool Dedicated=true;
        internal bool Running;
        internal Type Type(string name)=>typeof(MpAdapter).Assembly.GetType("Together."+name,true);
        internal MethodInfo Method(string type,string name)=>Type(type).GetMethods(All).Single(m=>m.Name==name);
        internal object Call(string type,string name,params object[] args)=>Method(type,name).Invoke(null,args);
    }
}
namespace Together
{
    public static class ServerMain { [MethodImpl(MethodImplOptions.NoInlining)] public static void SecondUpdateSyncClients() {} } public static class UIMainMenu
    {
        internal static bool _USE_STEAM_MENU=true;
        [MethodImpl(MethodImplOptions.NoInlining)] public static void _GUI__DirectConnect(UnityEngine.Rect area){Test.OriginalDraws++;}
    }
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
    public class ScavPlayer
    {
        public ulong SteamId;
        [MethodImpl(MethodImplOptions.NoInlining)] public string GetPersistentId()=>"NAME_legacy";
        [MethodImpl(MethodImplOptions.NoInlining)] public void ApplyNameAndColor(string name,object color){Test.RefreshedName=name;}
    }
    public static class BasePlayer { [MethodImpl(MethodImplOptions.NoInlining)] public static void ServerCreatePlayer(string name,ulong id,object color,bool host){Test.LastId=id;Test.LastName=name;} }
    public static class Net { [MethodImpl(MethodImplOptions.NoInlining)] public static void ValidateNewClientHandshake(object reader,bool name,bool privileged){Test.Name=name;Test.Privileged=privileged;} }
    public static class BanList { public static bool IsBanned(ulong id)=>id==666; }
    public static class Multiplayer
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public static string[] GetModGUIDs()=>new[]{"normal",BridgePlugin.Guid};
        [MethodImpl(MethodImplOptions.NoInlining)] public static NetDataWriter GetClientConnectIntroductionPacket(){var w=new NetDataWriter();w.Put(new byte[]{1,2,3},0,3);return w;}
    }
    public static class KSteam
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public static string SessionName()=>"IP直连旧名";
        [MethodImpl(MethodImplOptions.NoInlining)] public static string GetSteamUsername(ulong id,bool reload=false)=>id.ToString();
        [MethodImpl(MethodImplOptions.NoInlining)] public static void Server_UpdateLobbyData(){Steamworks.SteamMatchmaking.SetLobbyMemberLimit(default,8);Steamworks.SteamMatchmaking.SetLobbyData(default,"COOP_MOD_VERSION","fixture");}
        [MethodImpl(MethodImplOptions.NoInlining)] public static void OnLobbyEnter(){Test.Callbacks++;}
        public static void OnLobbyDataUpdate(){} public static void OnLobbyChatUpdate(){} public static void OnLobbyChatMsg(){} public static void OnLobbyKicked(){} public static void OnLobbyGameCreated(){} public static void UpdateRichPresence(){} public static void OnGameLobbyJoinRequested(){} public static void OnGameRichPresenceJoinRequested(){}
    }
}
public static class Test
{
    public static int OriginalDraws,BridgeDraws;
    public static string RefreshedName,LastName; public static ulong LastId; public static bool Name,Privileged,Throw;public static int Callbacks;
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
        Together.BasePlayer.ServerCreatePlayer("plain",0,null,false);Check(LastId==0&&LastName=="plain","context restored");
        var named=Request(123); named.Data.Data=BridgeProtocol.Wrap(owner.Token,123,new byte[]{1,2,3},"Steam 名"); listener.OnConnectionRequest(named); Check(LastId==123&&LastName=="player","persona overrides packet name");
        var player=new Together.ScavPlayer{SteamId=123};Check(player.GetPersistentId()=="STEAM_123","IP save uses Steam ID");
        player.ApplyNameAndColor("????",null);Check(RefreshedName=="????","refresh restores authenticated persona");
        player.ApplyNameAndColor("Steam ?",null);Check(RefreshedName=="Steam ?","repeated glyph degradation cannot replace persona");
        Check(Together.KSteam.GetSteamUsername(123)=="Steam 名","offline server persona available to name repair");
        Check(Together.KSteam.GetSteamUsername(999)=="999","unrelated persona lookup unchanged");
        named.Data.Data=BridgeProtocol.Wrap(owner.Token,123,new byte[]{1,2,3},"改名");listener.OnConnectionRequest(named);Check(LastName=="player"&&player.GetPersistentId()=="STEAM_123","rename preserves save identity");
        player.ApplyNameAndColor("??",null);Check(RefreshedName=="??","reconnect updates authoritative persona");
        Check(new Together.ScavPlayer{SteamId=124}.GetPersistentId()!=player.GetPersistentId(),"different IDs cannot merge");
        Check(new Together.ScavPlayer().GetPersistentId()=="NAME_legacy","zero identity fallback");
        Throw=true; named.Data.Data=BridgeProtocol.Wrap(owner.Token,321,new byte[]{1,2,3},"异常姓名");try{listener.OnConnectionRequest(named);}catch{}Throw=false;Together.BasePlayer.ServerCreatePlayer("plain",0,null,false);Check(LastId==0&&LastName=="plain","exception context restored");
        var banned=Request(666);listener.OnConnectionRequest(banned);Check(banned.Rejected,"Steam ban enforced");
        var outside=Request(123);outside.RemoteEndPoint=new IPEndPoint(IPAddress.Parse("192.0.2.1"),1);listener.OnConnectionRequest(outside);Check(outside.Rejected,"nonlocal rejected");
        var wrong=Request(123);wrong.Data.Data[8]^=1;listener.OnConnectionRequest(wrong);Check(wrong.Rejected,"pairing rejected");
        var snapshot=BridgeHooks.Export(owner.Mp,7790);Check(snapshot.Limit==8&&snapshot.Data["COOP_MOD_VERSION"]=="fixture","native metadata captured");Check(BridgeHooks.Capture==null,"capture scope reset");
        Check(Together.Multiplayer.GetModGUIDs().SequenceEqual(new[]{"normal"}),"only bridge excluded");
        owner.ServerActive=false;owner.Gateway=new object();
        Check(Together.KSteam.SessionName()=="IP直连旧名","gateway ignores explicit IP session name");
        new Together.ScavPlayer{SteamId=77}.ApplyNameAndColor("IP直连旧名",null);Check(RefreshedName=="IP直连旧名","local initialization name restored before display capture");
        new Together.ScavPlayer{SteamId=99}.ApplyNameAndColor("其他玩家",null);Check(RefreshedName=="其他玩家","gateway does not rename another player");
        var intro=Together.Multiplayer.GetClientConnectIntroductionPacket();var inner=BridgeProtocol.Unwrap(owner.Token,intro.Data,out ulong own,out string ownName);Check(own==77&&inner.SequenceEqual(new byte[]{1,2,3}),"owner introduction authenticated");
        Check(ownName=="本机 Steam 名","owner persona included");
        owner.ServerActive=true;owner.Gateway=null;listener.OnConnectionRequest(new ConnectionRequest{Data=new Reader{Data=intro.Data}});Check(LastId==77&&LastName=="player","owner follows same server identity path");owner.ServerActive=false;owner.Gateway=new object();
        Together.KSteam.OnLobbyEnter();Check(Callbacks==0,"ordinary lobby callback suppressed");
        Check(!Together.TransportSteamworks.OnWantToHostLobby()&&!Together.TransportSteamworks.OnWantToJoinLobby(),"ordinary Steam transport cannot replace gateway");
        Check(Together.TransportLiteNetLib.OnWantToConnect("127.0.0.1:7790",Together.Mode.Client),"local client permitted");
        Check(!Together.TransportLiteNetLib.OnWantToConnect("127.0.0.1:7790",Together.Mode.Host),"gateway cannot become simulation host");
        owner.Gateway=null;Check(player.GetPersistentId()=="NAME_legacy","disabled save fallback");Check(Together.Multiplayer.GetModGUIDs().Length==2,"disabled original behavior");
        Check(Together.KSteam.SessionName()=="IP直连旧名","closing gateway restores original session name");
        player.ApplyNameAndColor("native",null);Check(RefreshedName=="native"&&Together.KSteam.GetSteamUsername(123)=="123","disabled name hooks retain original behavior");
        owner.TestInstallMenu();var area=new UnityEngine.Rect{height=600,width=500};
        void DrawMenu(){int original=OriginalDraws,bridge=BridgeDraws;Together.UIMainMenu._GUI__DirectConnect(area);OriginalDraws=original;BridgeDraws=bridge;Together.UIMainMenu._GUI__DirectConnect(area);}
        DrawMenu();Check(OriginalDraws==1&&BridgeDraws==0,"ordinary menu retained");
        UnityEngine.GUILayout.Choice=2;DrawMenu();Check(OriginalDraws==1&&BridgeDraws==1,"local relay type uses bridge panel");
        UnityEngine.GUILayout.Choice=0;DrawMenu();Check(OriginalDraws==2&&!Together.UIMainMenu._USE_STEAM_MENU,"IP type restores original branch");
        UnityEngine.GUILayout.Choice=1;DrawMenu();Check(OriginalDraws==3&&Together.UIMainMenu._USE_STEAM_MENU,"Steam type restores original branch");
        owner.Gateway=new object();UnityEngine.GUILayout.Choice=0;DrawMenu();Check(OriginalDraws==3&&BridgeDraws==2&&UnityEngine.GUI.enabled,"active gateway locks choice and restores GUI state");
        owner.Gateway=null;owner.Mp.Running=true;DrawMenu();Check(OriginalDraws==4,"unrelated active session unchanged");owner.Mp.Running=false;
        owner.TestRemoveMenu();DrawMenu();Check(OriginalDraws==5,"local menu unpatch restores original");
        h.UnpatchSelf();Together.KSteam.OnLobbyEnter();Check(Callbacks==1,"unpatch restores callback");
        Console.WriteLine("PASS "+checks+" real HarmonyX bridge fixture checks; no Steam or game invoked.");return 0;
    }
}
