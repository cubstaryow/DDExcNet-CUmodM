using DDEN.LoongNova;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

if(args.Length==3 && args[0]=="--assembly-checks") { AssemblyChecks.Run(args[1],args[2]); return; }
if(args.Length==2 && args[0]=="--visual-geometry") { VisualFitChecks.Run(args[1]); return; }
int checks=0;
void Check(bool condition,string message) { checks++; if(!condition) throw new Exception(message); }
void Near(float actual,float expected,string message) => Check(Math.Abs(actual-expected)<0.002f,message+": "+actual+" expected "+expected);
string NewId()=>Guid.NewGuid().ToString("N");
Item MakeItem(string id)
{
    var item = new GameObject().AddComponent<Item>(); item.id=id;
    NetworkAccess.Items[NetworkAccess.Items.Count+1]=item; return item;
}
Body MakeBody(uint peer)
{
    var body = new GameObject().AddComponent<Body>();
    var torso = new GameObject().AddComponent<Limb>(); torso.body=body; body.limbs=new[]{torso};
    NetworkAccess.Bodies[peer]=body; return body;
}
PoweredExoskeleton Equip(Body body)
{
    var item=MakeItem(PoweredExoskeleton.ItemId); item.transform.parent=body.limbs[0].transform;
    body.Worn.Add(item); return PoweredExoskeleton.For(item);
}
void Tick(float dt)
{
    Time.deltaTime=dt; Time.unscaledTime+=dt; Time.frameCount++;
    ExoNetwork.Tick();
}

// Independent state must survive round trips and changing armour condition.
var power=new ExoPowerState();
Check(!power.Powered && !power.Cell.Loaded,"new equipment must have an empty socket");
var epoch=power.Epoch; power.Load(1000,true);
Check(power.Epoch!=epoch && power.Powered,"load rotates epoch and enables power");
power.Advance(10,true,false); Near(power.Cell.Energy,999,"idle power draw");
power.Advance(10,true,true); Near(power.Cell.Energy,991,"movement power draw");
power.Advance(100,false,true); Near(power.Cell.Energy,991,"disabled power does not drain");
foreach(var dt in new[]{0f,-1f,float.NaN,float.PositiveInfinity,float.NegativeInfinity}) power.Advance(dt,true,true);
Near(power.Cell.Energy,991,"invalid elapsed time cannot add or consume energy");
var saved=power.Capture(); var restored=new ExoPowerState();
Check(restored.Restore(saved),"save round trip");
Near(restored.Cell.Energy,991,"save retains energy");
Check(restored.Cell.Favourite && restored.Epoch==power.Epoch,"save retains card metadata");
foreach(var bad in new JToken[]{JValue.CreateNull(),new JObject(),new JValue(1)})
    Check(!restored.Restore(bad),"missing or invalid save rejected");
foreach(var badEnergy in new[]{-1f,1001f,float.NaN,float.PositiveInfinity})
{
    var bad=(JObject)saved.DeepClone(); bad["cell"]["energy"]=badEnergy;
    Check(!restored.Restore(bad),"invalid saved energy rejected"); Near(restored.Cell.Energy,991,"bad restore is atomic");
}
foreach(var (field,value) in new (string,JToken)[]{("energy",new JValue("200")),("energy",new JObject()),
    ("loaded",new JValue(1)),("favourite",new JValue("true")),("revision",new JValue("1")),("revision",new JValue(1.5))})
{
    var bad=(JObject)saved.DeepClone(); bad["cell"][field]=value;
    Check(!restored.Restore(bad),"malformed field rejected: "+field); Near(restored.Cell.Energy,991,"malformed restore is atomic");
}
power.Advance(100000,true,true);
Check(!power.Powered && power.Cell.Loaded && power.Cell.Energy==0,"empty card remains loaded without negative energy");
epoch=power.Epoch; power.Eject(); Check(!power.Cell.Loaded && power.Epoch!=epoch,"eject clears socket and rotates epoch");

// Bonuses derive from native values, preserving injury/immobility and never accumulating in stored stats.
Near(ExoRules.Encumbrance(32,true),12,"20u load compensation");
Near(ExoRules.Encumbrance(20,true),0,"exactly 20u load fully compensated");
Near(ExoRules.Encumbrance(4,true),0,"load cannot become negative");
Near(ExoRules.Movement(10,true),11.5f,"movement assistance");
Near(ExoRules.Movement(0,true),0,"injury or movement lock remains zero");
Near(ExoRules.JumpSpeed(10,true),12,"jump assistance multiplier");
Near(ExoRules.JumpSpeed(0,true),0,"jump cannot revive zero velocity");
Near(ExoRules.JumpSpeed(-5,true),-5,"falling velocity is not boosted");
Near(ExoRules.JumpSpeed(10,false),10,"unpowered jump preserves native result");
Near(ExoRules.MuscleForce(1,true),1.25f,"healthy hand output exceeds native cap with power");
Near(ExoRules.MuscleForce(0.4f,true),0.5f,"injured muscle retains native reduction");
Near(ExoRules.MuscleForce(0,true),0,"broken or severed muscle cannot be revived");
Near(ExoRules.MuscleForce(1,false),1,"unpowered muscle preserves native result");
Near(ExoRules.Armor(3,1,false),3,"intact unpowered armour retains protection");
Near(ExoRules.Armor(3,1,true),2,"broken armour removes only its own contribution");
Near(ExoRules.Armor(0.5f,1,true),0.1f,"broken armour preserves native reduction floor");
Near(ExoRules.Armor(3,0,true),3,"zero contribution does not change other armour");
Near(ExoRules.Armor(3,float.NaN,true),3,"invalid armour contribution cannot poison result");
for(int i=0;i<100;i++)
{
    Near(ExoRules.Encumbrance(20,false),20,"disabled load stays original");
    Near(ExoRules.Movement(10,false),10,"disabled speed stays original");
    Near(ExoRules.Movement(10,true),11.5f,"repeated calculation does not accumulate");
}

bool enabled=true;
ExoNetwork.Initialize(()=>enabled);
var body=MakeBody(1); GravityBelt.LocalBody=body; var exo=Equip(body);
exo.Item.condition=0.4f; exo.State.Load(200,false); Tick(0);
Check(exo.Assisting(body),"single player wearer has power"); Tick(10);
Near(exo.Item.condition,0.4f,"energy consumption does not repair or damage armour");
Near(exo.State.Cell.Energy,199,"worn idle drains host time");
JumpPatchChecks.Run(exo,body,Check,Near);
enabled=false; Tick(10);
Check(!exo.Assisting(body),"config disable removes assistance"); Near(exo.State.Cell.Energy,199,"disabled charge preserved");
enabled=true; body.conscious=false; Check(!exo.Assisting(body),"unconscious body receives no assistance"); body.conscious=true;
exo.Item.condition=0;
Check(exo.State.Powered && !exo.Assisting(body),"charged but broken armour cannot assist");
Near(ExoRules.Armor(2,1,exo.Item.condition<=0),1,"charged but broken suit contributes no armour");
exo.Item.condition=0.4f;
exo.State.Cell.Set(true,0,false);
Check(!exo.Assisting(body),"intact suit with empty card loses assistance");
Near(ExoRules.Armor(2,1,exo.Item.condition<=0),2,"intact suit keeps armour with no energy");
exo.State.Cell.Set(true,199,false);
body.limbs[0].dismembered=true; Check(!exo.Assisting(body),"severed attachment cannot assist"); body.limbs[0].dismembered=false;
exo.Item.transform.parent=null; Check(!exo.Assisting(body),"dropped item provides no assistance"); exo.Item.transform.parent=body.limbs[0].transform;
var provider=new ExoSaveProvider(); var itemSave=provider.Capture(exo.Item,""); epoch=exo.State.Epoch;
exo.State.Eject(); provider.Restore(exo.Item,"",itemSave,1,null);
Near(exo.State.Cell.Energy,199,"provider restores cell separately"); Near(exo.Item.condition,0.4f,"provider leaves armour durability intact");
Check(exo.State.Epoch!=epoch,"live reload rejects prior mutation epoch");
provider.Restore(exo.Item,"",itemSave,999,null); Near(exo.State.Cell.Energy,199,"unknown save version ignored");
Check(provider.Capture(MakeItem("ordinary-armour"),"")==null,"save provider ignores other items");
var legacySave=JObject.Parse("{\"epoch\":\"11223344556677889900aabbccddeeff\",\"cell\":{\"loaded\":true,\"energy\":321.5,\"favourite\":true,\"revision\":8}}");
provider.Restore(exo.Item,"",legacySave,1,null);
Near(exo.State.Cell.Energy,321.5f,"v1 exoskeleton save survives capability and protocol upgrade");
Check(exo.State.Cell.Favourite && provider.GetVersion()==1,"original save version and favourite metadata retained");
Near(exo.Item.condition,0.4f,"legacy save restore does not change durability");

// Client-side delivery simulation: delayed/out-of-order snapshots cannot extend the lease.
Mp.IsRunning=true; Mp.IsServer=false; exo.ResetConnection(NetworkAccess.Connection);
string session=NewId(), instance=NewId();
JObject Snapshot(long seq,float energy=100,string sessionId=null) => new JObject
{
    ["version"]=ExoNetwork.ProtocolVersion,["item"]=NetworkAccess.Id(exo.Item),["session"]=sessionId??session,["instance"]=instance,["sequence"]=seq,
    ["enabled"]=true,["active"]=true,["state"]=new JObject
    { ["epoch"]=NewId(),["cell"]=new JObject{["loaded"]=true,["energy"]=energy,["favourite"]=false,["revision"]=seq} }
};
Check(!exo.Assisting(body),"client cannot use unsynchronized saved power");
Check(ExoNetwork.ProtocolVersion==2 && ExoNetwork.ActionChannel.EndsWith(".v2"),"changed assistance rules use protocol v2");
var oldProtocol=Snapshot(1); oldProtocol["version"]=1;
Check(!exo.Receive(oldProtocol,true) && !exo.Known,"v1 peer cannot authorize new capabilities");
exo.Receive(Snapshot(1)); Check(!exo.Known,"unsolicited initial broadcast cannot establish session");
exo.Receive(Snapshot(1),true); Check(!exo.Assisting(body),"raw handshake snapshot cannot grant liveness without a matched request");
void ReadReply(JObject snapshot)
{
    exo.Request("read",body);
    var id=Mp.LastRequest.Value<string>("request");
    Mp.PendingReply(new JObject{["ok"]=true,["request"]=id,["peer"]=NewId(),["snapshot"]=snapshot});
}
ReadReply(Snapshot(1)); Check(exo.Assisting(body),"authenticated read reply grants lease");
Time.unscaledTime+=2; exo.Receive(Snapshot(1,1000)); Near(exo.State.Cell.Energy,100,"same sequence cannot refill energy");
Time.unscaledTime+=1.1f; Check(!exo.Assisting(body),"duplicate snapshot cannot renew lease");
exo.Receive(Snapshot(2,90)); Check(!exo.Assisting(body),"new broadcast sequence cannot renew expired lease");
ReadReply(Snapshot(2,90)); Check(exo.Assisting(body),"fresh read renews lease");
exo.Receive(Snapshot(1,1000)); Near(exo.State.Cell.Energy,90,"old sequence ignored");
exo.Receive(Snapshot(50,1000,NewId())); Near(exo.State.Cell.Energy,90,"other session broadcast ignored");
var reusedId=Snapshot(50,1000); reusedId["instance"]=NewId(); exo.Receive(reusedId);
Near(exo.State.Cell.Energy,90,"reused network item id cannot replace live item instance");
var disabled=Snapshot(3,89); disabled["enabled"]=false; exo.Receive(disabled); Check(!exo.Assisting(body),"host config disable applies to client");
exo.Receive(Snapshot(4,0)); Check(!exo.Assisting(body),"host zero charge disables assistance");
var wrongItem=Snapshot(5); wrongItem["item"]=-1; exo.Receive(wrongItem); Near(exo.State.Cell.Energy,0,"wrong item ignored");
exo.Receive(Snapshot(6)); exo.InvalidateLease(); Check(!exo.Assisting(body),"subsystem fault immediately disables assistance");
exo.ResetConnection(new object()); Check(!exo.Known && !exo.Assisting(body),"connection reset removes learned state");

// Host request delivery simulation uses real handler, ownership gate, replay cache and quota.
Mp.IsServer=true; NetworkAccess.Connection=new object(); Tick(0); exo.State.Eject();
var handler=CUCoreLib.Networking.MultiplayerBridge.Handler;
Check(handler!=null && ExoNetwork.Ready,"network channels registered");
string clientSession=NewId();
JObject Request(string operation,JToken handshake=null,int cell=0,string request=null) => new JObject
{
    ["version"]=ExoNetwork.ProtocolVersion,["client"]=clientSession,["request"]=request??NewId(),["operation"]=operation,["item"]=NetworkAccess.Id(exo.Item),["cell"]=cell,
    ["session"]=handshake?["snapshot"]?["session"],["instance"]=handshake?["snapshot"]?["instance"],
    ["epoch"]=handshake?["snapshot"]?["state"]?["epoch"],["peer"]=handshake?["peer"]
};
bool Ok(JToken packet)=>packet?.Value<bool?>("ok")==true;
var oldRead=Request("read"); oldRead["version"]=1; Check(!Ok(handler(1,oldRead)),"server rejects old protocol handshake");
var hello=handler(1,Request("read")); Check(Ok(hello),"read handshake succeeds for reachable equipment");
var cell=MakeItem(Registration.CellId); cell.condition=0.7f;
var load=Request("load",hello,NetworkAccess.Id(cell));
Check(!Ok(handler(99,load)),"unidentified peer denied");
var wrongSession=(JObject)load.DeepClone(); wrongSession["request"]=NewId(); wrongSession["session"]=NewId();
Check(!Ok(handler(1,wrongSession)),"mutation with wrong session denied");
var wrongPeer=(JObject)load.DeepClone(); wrongPeer["request"]=NewId(); wrongPeer["peer"]=NewId();
Check(!Ok(handler(1,wrongPeer)),"mutation with wrong body nonce denied");
var loaded=handler(1,load); Check(Ok(loaded),"valid load accepted"); Near(exo.State.Cell.Energy,700,"server uses real card charge");
int destroyed=UnityEngine.Object.Destroyed;
Check(Ok(handler(1,load)) && UnityEngine.Object.Destroyed==destroyed,"duplicate request returns result without consuming twice");
var stale=Request("eject",hello); Check(!Ok(handler(1,stale)),"old equipment epoch denied");
var current=handler(1,Request("read")); enabled=false;
Check(Ok(handler(1,Request("eject",current))),"disabled assistance still allows card recovery"); enabled=true;
var big=Request("read"); big["padding"]=new string('x',3000); Check(!Ok(handler(1,big)),"oversized payload rejected");
NetworkAccess.Inaccessible.Add(exo.Item); Check(!Ok(handler(1,Request("read"))),"unreachable equipment denied"); NetworkAccess.Inaccessible.Remove(exo.Item);
Time.unscaledTime+=2;
for(int i=0;i<12;i++) Check(Ok(handler(1,Request("read"))),"bounded normal reads accepted");
Check(!Ok(handler(1,Request("read"))),"thirteenth request in one second denied");
Time.unscaledTime+=1.1f; Check(Ok(handler(1,Request("read"))),"quota recovers after interval");

// One Unity frame may process more than one request before Destroy takes effect.
var duplicateCard=MakeItem(Registration.CellId); duplicateCard.condition=0.5f;
var second=PoweredExoskeleton.For(MakeItem(PoweredExoskeleton.ItemId));
Check(Ok(exo.Execute("load",body,duplicateCard)),"first consumer claims card");
Check(!Ok(second.Execute("load",body,duplicateCard)) && !second.State.Cell.Loaded,"same card cannot load two exoskeletons in one frame");
var stranger=MakeBody(2);
Check(!Ok(exo.Execute("read",stranger,null)),"other player cannot read worn equipment through distance gate");
Check(!Ok(exo.Execute("eject",stranger,null)),"other player cannot eject worn equipment through distance gate");
GravityBelt.LocalBody=stranger;
Time.unscaledTime+=PoweredExoskeleton.LeaseSeconds+0.1f;
Check(!exo.CarryAssisting(body),"remote wearer without a current v2 read lease stays passive");
float beforeRemoteLease=exo.State.Cell.Energy; Tick(0.5f);
Near(exo.State.Cell.Energy,beforeRemoteLease,"host does not drain an unconfirmed remote wearer's card");
oldRead=Request("read"); oldRead["version"]=1;
Check(!Ok(handler(1,oldRead)) && !exo.CarryAssisting(body),"legacy protocol cannot activate server-side remote assistance");
Check(!Ok(handler(2,Request("read"))) && !exo.CarryAssisting(body),"another player cannot authorize the remote wearer");
var remoteRead=Request("read"); var remoteReply=handler(1,remoteRead);
Check(Ok(remoteReply) && remoteReply["snapshot"].Value<bool>("active"),"first authenticated v2 read reports active assistance immediately");
Time.unscaledTime+=2; Check(Ok(handler(1,remoteRead)),"duplicate read returns prior result");
Time.unscaledTime+=1.1f;
Check(!exo.CarryAssisting(body),"cached read replay does not extend remote capability lease");
var wrongReadNonce=Request("read"); wrongReadNonce["peer"]=NewId();
Check(!Ok(handler(1,wrongReadNonce)) && !exo.CarryAssisting(body),"wrong read nonce cannot authorize remote assistance");
Check(Ok(handler(1,Request("read"))),"fresh valid read restores remote capability lease");
Check(exo.CarryAssisting(body),"server compensates remote body load for shared medical and stamina calculations");
Check(!exo.Assisting(body),"server never applies movement assistance to remote player physics");
body.rb.velocity=new Vector2(3,10); ExoPatches.AfterJump(body,0.2f,0);
Near(body.rb.velocity.y,10,"remote jump is not pushed again by host");
float remoteMuscle=0.4f; ExoPatches.MuscleForce(new InventorySlot{limb=body.limbs[0]},ref remoteMuscle);
Near(remoteMuscle,0.5f,"server applies remote muscle assistance for authoritative combat");
GravityBelt.LocalBody=body;
Check(exo.CarryAssisting(body) && exo.Assisting(body),"host-owned player receives both assistance kinds");
enabled=false;
Check(!exo.CarryAssisting(body) && !exo.Assisting(body),"disabled state removes both assistance kinds"); enabled=true;
Mp.CoreReady=false; float chargeBeforeBridgeFailure=exo.State.Cell.Energy;
Check(!exo.CarryAssisting(body) && !exo.Assisting(body),"bridge unavailable disables server assistance");
Tick(5); Near(exo.State.Cell.Energy,chargeBeforeBridgeFailure,"bridge unavailable does not consume power");
Mp.CoreReady=true;
Check(exo.CarryAssisting(body) && exo.Assisting(body),"bridge recovery restores synchronized operation");

Time.unscaledTime+=2; current=handler(1,Request("read")); var beforeReconnect=Request("eject",current);
var beforeReconnectRead=Request("read");
clientSession=NewId(); var afterReconnect=handler(1,Request("read"));
Check(Ok(afterReconnect) && afterReconnect.Value<string>("peer")!=current.Value<string>("peer"),"new client session receives a new body token");
Check(!Ok(handler(1,beforeReconnect)),"previous connection mutation rejected despite unchanged body");
Check(!Ok(handler(1,beforeReconnectRead)),"late read from retired connection rejected");
Check(handler(1,Request("read")).Value<string>("peer")==afterReconnect.Value<string>("peer"),"late read cannot roll authorization back to old session");
Time.unscaledTime+=2;
for(int i=0;i<12;i++)
{
    clientSession=NewId();
    Check(Ok(handler(1,Request("read"))),"session rotation within sender budget accepted");
}
clientSession=NewId(); Check(!Ok(handler(1,Request("read"))),"session rotation cannot bypass sender quota");

// Respawn replaces the authenticated body, so a former body's token is no longer valid.
Time.unscaledTime+=2; current=handler(1,Request("read"));
var replaceBody=MakeBody(1); exo.Item.transform.parent=null;
Check(!Ok(handler(1,Request("eject",current))),"old body token rejected after respawn");
exo.Item.transform.parent=body.limbs[0].transform; NetworkAccess.Bodies[1]=body;

// Delayed replies from old connections and timed-out requests cannot reactivate assistance.
Mp.IsServer=false; exo.ResetConnection(NetworkAccess.Connection); PlayerCamera.main=new PlayerCamera{body=body};
exo.Request("read",body); var oldCallback=Mp.PendingReply; var oldRequest=Mp.LastRequest.Value<string>("request");
NetworkAccess.Connection=new object();
oldCallback(new JObject{["ok"]=true,["request"]=oldRequest,["peer"]=NewId(),["snapshot"]=Snapshot(100)});
Check(!exo.Known,"late reply from disconnected server ignored");
exo.ResetConnection(NetworkAccess.Connection); exo.Request("read",body);
oldCallback=Mp.PendingReply; oldRequest=Mp.LastRequest.Value<string>("request");
Time.unscaledTime+=PoweredExoskeleton.LeaseSeconds+0.1f; exo.Tick(0);
oldCallback(new JObject{["ok"]=true,["request"]=oldRequest,["peer"]=NewId(),["snapshot"]=Snapshot(100)});
Check(!exo.Known,"timed-out request cannot reactivate client");

exo.ResetConnection(NetworkAccess.Connection); exo.Request("read",body);
oldCallback=Mp.PendingReply; oldRequest=Mp.LastRequest.Value<string>("request");
Time.unscaledTime+=PoweredExoskeleton.LeaseSeconds+0.1f;
oldCallback(new JObject{["ok"]=true,["request"]=oldRequest,["peer"]=NewId(),["snapshot"]=Snapshot(100)});
Check(!exo.Known && !exo.Assisting(body),"callback checks expiry even before the next update tick");

exo.ResetConnection(NetworkAccess.Connection); ReadReply(Snapshot(200,100));
Time.unscaledTime+=2; exo.Request("read",body);
oldCallback=Mp.PendingReply; oldRequest=Mp.LastRequest.Value<string>("request");
exo.Receive(Snapshot(202,88)); Time.unscaledTime+=0.5f;
oldCallback(new JObject{["ok"]=true,["request"]=oldRequest,["peer"]=NewId(),["snapshot"]=Snapshot(201,900)});
Check(exo.Assisting(body),"on-time older read reply still proves liveness");
Near(exo.State.Cell.Energy,88,"older read reply preserves state from newer broadcast");
Time.unscaledTime+=2.6f; Check(!exo.Assisting(body),"renewed lease expires from request send time rather than response arrival");
for(int seq=203;seq<210;seq++) { exo.Receive(Snapshot(seq,88)); Check(!exo.Assisting(body),"buffered broadcast cannot perpetuate a dead connection lease"); }

exo.ResetConnection(NetworkAccess.Connection); ReadReply(Snapshot(300,100));
Check(exo.Assisting(body),"client read lease is active before token rejection");
exo.Request("read",body); var rejectedRead=Mp.LastRequest.Value<string>("request");
Mp.PendingReply(new JObject{["ok"]=false,["request"]=rejectedRead});
Check(!exo.Assisting(body),"rejected read revokes client assistance immediately");
exo.Request("read",body);
Check(string.IsNullOrEmpty(Mp.LastRequest.Value<string>("peer")),"next read bootstraps after an expired body token");

// Loading from the UI before the first read is automatically retried only after a successful handshake.
exo.ResetConnection(NetworkAccess.Connection); var readyCard=MakeItem(Registration.CellId);
exo.Request("load",body,readyCard);
Check(Mp.LastRequest.Value<string>("operation")=="read","unknown state first requests a read");
var readRequest=Mp.LastRequest.Value<string>("request");
Mp.PendingReply(new JObject{["ok"]=true,["request"]=readRequest,["peer"]=NewId(),["snapshot"]=Snapshot(101)});
Check(Mp.LastRequest.Value<string>("operation")=="load" && Mp.LastRequest.Value<int>("cell")==NetworkAccess.Id(readyCard),"handshake retries the intended load once");
ExoNetwork.Shutdown(); Check(!exo.Assisting(body),"shutdown removes client assistance immediately");

Console.WriteLine($"PASS {checks} exoskeleton checks (real energy/network code; simulated Unity objects and message delivery). No real multiplayer or game save was run.");
