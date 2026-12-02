using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using DDEN.ServerManager.Support;
class Program {
 static int Main(){bool active=false; DedicatedLesOrder.Active=()=>active;
 var h=new Harmony("dden.les.order.test");
 DedicatedLesOrder.Install(h,typeof(Server),typeof(Entity),typeof(Item),typeof(Syncable));
 var s=new Server();
 for(int n=0;n<3;n++) {active=n==1; s.Calls.Clear();var e=new Item();
 e.resourceId.Value="labmaterialpouch";
 s.Send(e,16);s.Calls.Add(0);e.CreationState=1;s.Send(e,16);
 string expected=active?"0,16":"16,0,16";
 if(string.Join(",",s.Calls)!=expected)throw new Exception("Order failed");
 if(e.resourceId.Value!="labmaterialpouch")throw new Exception("Value lost");
 s.Calls.Clear();s.Send(new Other(),16);
 if(s.Calls.Count!=1)throw new Exception("Other entities affected");
 s.Calls.Clear();s.Send(new Item(),17);
 if(s.Calls.Count!=1)throw new Exception("Other RPC affected");
 Console.WriteLine("PASS active="+active+" order="+expected+"; resource retained; other entities/RPC unchanged"); }
 h.UnpatchSelf();return 0; }
}
class Entity{public int CreationState {get;set;}}
class Item:Entity{public Syncable resourceId=new Syncable();}
class Other:Entity{}
class Syncable{internal ushort RPCOffset=16;public string Value;}
class Server {
 public List<int> Calls=new List<int>();
 public void Send(Entity e,ushort id){AddRemoteCall<byte>(null,e,new ReadOnlySpan<byte>(new byte[]{1}),id,0);}
 [MethodImpl(MethodImplOptions.NoInlining)] private object AddRemoteCall<T>(object player,Entity entity,ReadOnlySpan<T> bytes,ushort id,int flags)where T:unmanaged{Calls.Add(id);return new object();}
}
