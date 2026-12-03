using EnhancedTools;
using CUCoreLib.Registries;

RecipeOverrides.Initialize(false);
CustomRecipes.RegisterCustomRecipes();
var before = RecipeRegistry.All.ToArray();
string Snapshot(Recipe r) => string.Join(";", r.items.Select(i => $"{i.specificId}:{i.minimumCondition}:{i.quality?.id}:{i.quality?.amount}"));
var snapshots = before.Select(Snapshot).ToArray();
void Check(bool ok, string name) { if (!ok) throw new Exception(name); }
RecipeOverrides.RegisterKitRecipes();
Check(RecipeRegistry.All.Count == before.Length, "Default off changed recipes");
RecipeRegistry.Reset();
RecipeOverrides.Initialize(true);
CustomRecipes.RegisterCustomRecipes();
Check(RecipeRegistry.All.Count == before.Length, "Existing recipe indices shifted");
for(int n = 0; n < before.Length; n++) {
    var original = before[n]; var compact = RecipeRegistry.All[n];
    Check(original.result.id == compact.result.id && original.INT == compact.INT, "Changed result/INT");
    Check(compact.items.Count <= original.items.Count, "Increased rows");
    if(original.isRepair) Check(Snapshot(original) == Snapshot(compact), "Repair changed");
    foreach(var i in original.items.Where(i => !i.destroyItem || i.isLiquid || !RecipeOverrides.Kits.Any(k => k.Replaces.Contains(i.specificId))))
        Check(compact.items.Any(j => j.specificId == i.specificId && j.quality?.id == i.quality?.id && j.minimumCondition == i.minimumCondition), "Lost retained input");
    if(compact.items.Count < original.items.Count)
        Console.WriteLine($"{original.result.id}: {original.items.Count} -> {compact.items.Count} rows");
}
RecipeOverrides.RegisterKitRecipes();
Check(RecipeRegistry.All.Count == before.Length + 4, "Expected four kit recipes");
RecipeOverrides.RegisterKitRecipes();
Check(RecipeRegistry.All.Count == before.Length + 4, "Duplicate registration");
foreach(var kit in RecipeOverrides.Kits.Where(k=>!k.IsMkII)) {
    var r = RecipeRegistry.All.Single(r => r.result.id == kit.Id);
    int requiredInt = kit.Id == "dden.et.structure" ? 6 : kit.Id == "dden.et.textile" ? 5 : kit.Id == "dden.et.electrical" ? 10 : 15;
    Check(r.INT == requiredInt, "Prerequisite INT");
    Check(kit.Name.StartsWith("ET-") && kit.IconId.StartsWith("ET-"), "Component naming");
    Check(r.items.Select(i => i.specificId).SequenceEqual(kit.Ingredients), "Kit cost");
    Check(!r.items.Any(i => i.specificId.StartsWith("dden.et.")), "Recursive kit chain");
}
Check(before.Select(Snapshot).SequenceEqual(snapshots), "Original objects mutated");
Check(RecipeOverrides.ChangedRecipes > 0, "No recipes simplified");
Console.WriteLine($"PASS {before.Length} recipes checked; {RecipeOverrides.ChangedRecipes} compacted; defaults, repair, prerequisites, tools, liquids, INT, indices, no duplicate registration");

var weightTotals = new Dictionary<string,float> { ["dden.et.structure"]=.7f,["dden.et.textile"]=.53f,["dden.et.electrical"]=.16f,["dden.et.precision"]=1.5f };
foreach(var kit in RecipeOverrides.Kits.Where(k=>!k.IsMkII)) Check(kit.Weight > 0 && kit.Weight < weightTotals[kit.Id], "Kit too heavy");
Check(RecipeRegistry.All.SelectMany(r=>r.items).Where(i=>i.specificId?.StartsWith("dden.et.")==true).All(i=>i.minimumCondition==0), "Component condition requirement");
var foreign=new Recipe{result=new RecipeResult{id="foreign"},items=new()};
using(RecipeRegistry.BeginOwnerRegistration("foreign.mod")) RecipeRegistry.Register(foreign);
for(int n=0;n<6;n++) {
    bool enabled=n%2==1; EnhancedTools.Fixes.FixSettings.DdenOverride.Value=enabled;
    EnhancedTools.Rewrite.RecipeMenuControl.Tick();
    Check(RecipeOverrides.Applied==enabled,"Menu toggle failed");
    Check(RecipeRegistry.All.Count==before.Length+(enabled?4:0)+1,"Recipes leaked");
    Check(RecipeRegistry.All.Contains(foreign),"Foreign recipe removed");
    Check(RecipeRegistry.All.Select((r,i)=>r.index==i).All(x=>x),"Stale index");
}
UnityEngine.SceneManagement.SceneManager.Current.name="SampleScene";
EnhancedTools.Fixes.FixSettings.DdenOverride.Value=false;
EnhancedTools.Rewrite.RecipeMenuControl.Tick();
Check(RecipeOverrides.Applied && EnhancedTools.Fixes.FixSettings.DdenOverride.Value,"Gameplay switch not blocked");
UnityEngine.SceneManagement.SceneManager.Current.name="PreGen";
EnhancedTools.Rewrite.MultiplayerAuthority.IsRunning=true;
EnhancedTools.Fixes.FixSettings.DdenOverride.Value=false;
EnhancedTools.Rewrite.RecipeMenuControl.Tick();
Check(RecipeOverrides.Applied && EnhancedTools.Fixes.FixSettings.DdenOverride.Value,"Connected menu switch not blocked");
Console.WriteLine("PASS component weight and condition; six menu switches; foreign recipes; indices; gameplay and MP lock");
UnityEngine.SceneManagement.SceneManager.Current.name="PreGen";
EnhancedTools.Rewrite.MultiplayerAuthority.IsRunning=false;
foreach(var mode in new[] { (false,true),(true,true),(true,false),(true,true),(false,false),(true,true) }) {
 EnhancedTools.Fixes.FixSettings.DdenOverride.Value=mode.Item1;
 EnhancedTools.Fixes.FixSettings.DeepRecipeOptimization.Value=mode.Item2;
 EnhancedTools.Rewrite.RecipeMenuControl.Tick();
 Check(RecipeOverrides.DeepApplied==(mode.Item1&&mode.Item2),"Parent-child gating");
 Check(RecipeRegistry.All.Count==before.Length+1+(mode.Item1?4:0)+(mode.Item1&&mode.Item2?9:0),"Mode recipe count");
 Check(RecipeRegistry.All.Contains(foreign),"Mode change removed foreign recipe");
 Check(RecipeRegistry.All.Select((r,i)=>r.index==i).All(x=>x),"Mode recipe indices");
 if(!mode.Item1) Check(RecipeRegistry.All.Where(r=>r!=foreign).Select(Snapshot).SequenceEqual(snapshots),"Original mode changed");
}
var deepPrimary=new List<Recipe>();
foreach(var original in before) {
 var target=RecipeRegistry.All.First(r=>r.result.id==original.result.id && r.isRepair==original.isRepair);
 deepPrimary.Add(target);
 Check(target.INT>=original.INT,"Deep lowered primary INT");
 if(original.isRepair) Check(Snapshot(target)==Snapshot(original),"Deep repair mutation");
 foreach(var input in original.items.Where(i=>!i.destroyItem||i.isLiquid))
  Check(target.items.Any(i=>i.specificId==input.specificId && i.quality?.id==input.quality?.id && i.quality?.amount==input.quality?.amount && i.minimumCondition==input.minimumCondition),"Deep lost tool/liquid");
 foreach(var kit in RecipeOverrides.Kits)
  if(target.items.Any(i=>i.specificId==kit.Id)) Check(kit.Intelligence<=target.INT,"Unnecessary higher component INT");
}
Check(RecipeRegistry.All.Single(r=>r.result.id=="ivlegpouch").items.Any(i=>i.specificId=="saline"),"Missing medical ingredient");
foreach(var pair in new[]{("militarymaterialpouch","materialpouch"),("lightarmordbelt","belt"),("opslegpouch","legpouch"),("reinforcedmedpack","fannypack"),("hardwraps","limbwraps")}) {
 var routes=RecipeRegistry.All.Where(r=>r.result.id==pair.Item1).ToArray();
 Check(routes.Length==2,"Missing upgrade option");
 Check(routes[1].items[0].specificId==pair.Item2,"Incorrect direct base");
 Check(routes[1].items.Count>routes[0].items.Count,"Direct route lacks additional materials");
}
var military=RecipeRegistry.All.Last(r=>r.result.id=="militarymaterialpouch");
Check(military.items.Single(i=>i.specificId=="biochem").minimumCondition==45f,"Skipped liquid stages lost");
WorldGeneration.world=new WorldGeneration {generatingWorld=true};
EnhancedTools.Fixes.FixSettings.DeepRecipeOptimization.Value=false;
EnhancedTools.Rewrite.RecipeMenuControl.Tick();
Check(RecipeOverrides.DeepApplied && EnhancedTools.Fixes.FixSettings.DeepRecipeOptimization.Value,"Deep toggle during load");
WorldGeneration.world=null;
UnityEngine.SceneManagement.SceneManager.Current.name="SampleScene";
EnhancedTools.Fixes.FixSettings.DeepRecipeOptimization.Value=false;
EnhancedTools.Rewrite.RecipeMenuControl.Tick();
Check(RecipeOverrides.DeepApplied && EnhancedTools.Fixes.FixSettings.DeepRecipeOptimization.Value,"Deep toggle during gameplay");
Console.WriteLine("PASS deep modes, 37 curated recipes, 5 direct routes, baseline restoration, tools/liquids, component INT gates, menu/loading/gameplay locks");
foreach(var id in new[]{"militarymaterialpouch","labmaterialpouch","labbelt","surgicalrig","liquidcentrifugev2","aru"}) {
 var recipe=deepPrimary.First(r=>r.result.id==id); Console.WriteLine($"DEEP {id}: {recipe.items.Count} rows");
}
foreach(var recipe in RecipeRegistry.All.Where(r=>r.items.Any(i=>i.specificId=="dden.et.textile.mk2"))) {
 Check(recipe.items.Count(i=>i.specificId=="dden.et.textile.mk2")==1,"Duplicate sewing MKII charge");
 Check(!recipe.items.Any(i=>i.specificId=="dden.et.textile"),"Redundant base sewing kit alongside MKII");
}
var kitMap=RecipeOverrides.Kits.ToDictionary(k=>k.Id);
var rawWeights=new Dictionary<string,float>{["nails"]=.1f,["plasticchunk"]=.3f,["scrapcube"]=.5f,["largecarcass"]=.5f,["canvas"]=.18f,["processedcopper"]=.8f,["smallbattery"]=.1f,["titaniumslab"]=1f};
void WalkKit(string id, HashSet<string> path) {
 Check(path.Add(id),"Component cycle");
 foreach(var child in kitMap[id].Ingredients.Where(kitMap.ContainsKey)) WalkKit(child,path);
 path.Remove(id);
}
foreach(var kit in RecipeOverrides.Kits.Where(k=>k.IsMkII)) {
 WalkKit(kit.Id,new());
 var recipe=RecipeRegistry.All.Single(r=>r.result.id==kit.Id);
 Check(recipe.items.Any(i=>i.quality?.id=="modification" && !i.destroyItem),"MKII lacks modification requirement");
 var weight=kit.Ingredients.Sum(id=>kitMap.TryGetValue(id,out var parent)?parent.Weight:rawWeights[id]);
 Check(kit.Weight<weight && Math.Abs(kit.Weight*2-weight)<.0001f,"MKII weight not half inputs");
 Check(recipe.items.Where(i=>i.destroyItem).All(i=>i.minimumCondition==0),"MKII durability gate");
}
foreach(var original in before.Where(r=>!r.items.Any(i=>i.quality?.id=="modification")))
 foreach(var recipe in RecipeRegistry.All.Where(r=>r.result.id==original.result.id && r.isRepair==original.isRepair))
  Check(!recipe.items.Any(i=>i.quality?.id=="modification"),"Deep route introduced modification requirement");
Check(kitMap["dden.et.structure.mk2"].Ingredients.SequenceEqual(new[]{"dden.et.structure","scrapcube","nails","plasticchunk"}),"Structural MKII materials changed");
var gravityRecipe=deepPrimary.First(r=>r.result.id=="gravbagv2");
Check(gravityRecipe.items.Where(i=>i.destroyItem).Select(i=>i.specificId).SequenceEqual(new[]{"gravbag","largebattery","dden.et.electrical","flexiglass","flexiglass","flexiglass","plasticchunk","plasticchunk","nails"}),"Gravity bag original material balance lost");
Check(!deepPrimary.First(r=>r.result.id=="refittedwrench1" && !r.isRepair).items.Any(i=>i.quality?.id=="modification"),"Wrench requires itself");
foreach(var id in new[]{"labmaterialpouch","aru","enhancedmachete","enhancedpickaxe"})
 Check(deepPrimary.First(r=>r.result.id==id).items.Any(i=>i.specificId?.EndsWith(".mk2")==true),"Powerful equipment lacks MKII");
Console.WriteLine("PASS MKII DAG, modification tool gates, bootstrap, tiered equipment, half-weight costs, no durability gate");
foreach(var id in DeepRecipes.ExperimentalItems) {
 var experimental=deepPrimary.First(r=>r.result.id==id);
 Check(experimental.items.Any(i=>i.specificId=="dden.et.precision.mk2"),"Experimental recipe missing precision MKII");
 Check(experimental.INT>=15,"Experimental INT below material chain");
}
EnhancedTools.Rewrite.HostRecipeAuthority.Install();
var hostRules=EnhancedTools.Rewrite.HostRecipeAuthority.Capture();
var snapshot=new Newtonsoft.Json.Linq.JObject { ["modules"] = new Newtonsoft.Json.Linq.JObject { [EnhancedTools.Rewrite.HostRecipeAuthority.Module]=hostRules } };
EnhancedTools.Fixes.FixSettings.DdenOverride.Value=false;
EnhancedTools.Fixes.FixSettings.DeepRecipeOptimization.Value=false;
EnhancedTools.Rewrite.RecipeMenuControl.Rebuild(false,false);
CUCoreLib.Networking.MultiplayerBridge.IsRunning=true;
CUCoreLib.Networking.MultiplayerBridge.IsClient=true;
Together.Net.Transport=new object();
Check(EnhancedTools.Rewrite.HostRecipeAuthority.BeforeSnapshot(snapshot),"Host snapshot rejected");
Check(EnhancedTools.Rewrite.HostRecipeAuthority.Confirmed && RecipeOverrides.DeepApplied,"Host settings not applied before recipe import");
EnhancedTools.Rewrite.RecipeMenuControl.Tick();
Check(!EnhancedTools.Fixes.FixSettings.DdenOverride.Value && !EnhancedTools.Fixes.FixSettings.DeepRecipeOptimization.Value,"Host wrote local config");
Check(EnhancedTools.Rewrite.HostRecipeAuthority.Status(true).Contains("Host controlled"),"No host notice");
CUCoreLib.Networking.MultiplayerBridge.IsRunning=false;
EnhancedTools.Rewrite.HostRecipeAuthority.Tick();
Check(RecipeOverrides.DeepApplied,"Restored during world teardown");
UnityEngine.SceneManagement.SceneManager.Current.name="PreGen";
EnhancedTools.Rewrite.HostRecipeAuthority.Tick();
Check(!RecipeOverrides.Applied && !EnhancedTools.Rewrite.HostRecipeAuthority.ControlsRecipes,"Local settings not restored");
CUCoreLib.Networking.MultiplayerBridge.IsRunning=true;
Together.Net.Transport=new object();
Check(!EnhancedTools.Rewrite.HostRecipeAuthority.BeforeSnapshot(snapshot),"Old transport snapshot accepted");
Check(!EnhancedTools.Rewrite.HostRecipeAuthority.Confirmed,"Old host still confirmed");
Check(EnhancedTools.Rewrite.HostRecipeAuthority.BeforeSnapshot((Newtonsoft.Json.Linq.JObject)snapshot.DeepClone()),"New host snapshot rejected");
Check(EnhancedTools.Rewrite.HostRecipeAuthority.Confirmed,"Reconnect failed");
var bad=(Newtonsoft.Json.Linq.JObject)hostRules.DeepClone(); bad["override"]="true";
Check(!EnhancedTools.Rewrite.HostRecipeAuthority.TryRead(bad,out _,out _),"String bool accepted");
bad=(Newtonsoft.Json.Linq.JObject)hostRules.DeepClone(); bad["revision"]="old";
Check(!EnhancedTools.Rewrite.HostRecipeAuthority.TryRead(bad,out _,out _),"Old protocol accepted");
Console.WriteLine("PASS experimental MKII/INT, host authority, unchanged local config, menu restoration, reconnect/stale-cache isolation, strict protocol");
var intBefore=RecipeRegistry.All.Where(r=>r!=foreign).ToDictionary(r=>r,r=>r.INT);
foreach(var r in intBefore.Keys) {r.INT=18;r.hasMadeBefore=true;}
foreign.INT=88;
Check(RecipeIntCompatibility.Repair()==intBefore.Count,"Did not repair all elevated ET INT values");
foreach(var entry in intBefore) Check(entry.Key.INT==entry.Value && entry.Key.hasMadeBefore,"Repair changed history or wrong INT");
Check(foreign.INT==88,"Touched foreign recipe");
var learned=intBefore.Keys.First(r=>r.INT>1);learned.INT--;
var hostInt=RecipeIntCompatibility.Capture();
int expectedLearned=learned.INT;learned.INT=0;
RecipeRegistry.All.Reverse();
RecipeIntCompatibility.Apply(hostInt);
Check(learned.INT==expectedLearned,"Host INT did not match after reorder");
Check(RecipeIntCompatibility.Repair()==0,"Legal learned INT discarded");
var savedInt=learned.INT;hostInt[RecipeIntCompatibility.Key(learned)]=999;
RecipeIntCompatibility.Apply(hostInt);Check(learned.INT==savedInt,"Invalid host INT accepted");
Console.WriteLine("PASS old positional INT=18 repair, foreign recipes/history preserved, learned INT retained, host INT matched after reorder");
RoundtripChecks.Run(Check);
public class Recipe { public bool specialKnown, isRepair, hasMadeBefore; public int INT, index; public List<RecipeItem> items; public RecipeResult result; public Recipes.RecipeCategory category; }
public class RecipeResult { public string id; public int amount; public bool isLiquid; public float resultCondition; }
public static class Recipes { public static List<Recipe> recipes => RecipeRegistry.All; public enum RecipeCategory { Utilities, Tools, Medicine, Materials } }
public class RecipeItem {
    public bool specific, isLiquid, noMaxCondition; public bool destroyItem = true;
    public string specificId, ignoredId; public CraftingQuality quality; public float minimumCondition;
    public RecipeItem(float minimumCondition = .9f) { this.minimumCondition = minimumCondition; }
}
public class CraftingQuality { public string id; public float amount; public CraftingQuality(string id, float amount) { this.id = id; this.amount = amount; } }
namespace CUCoreLib.Registries {
 public static class RecipeRegistry {
  public static List<Recipe> All = new();
  internal static List<Recipe> RegisteredRecipes = new();
  internal static bool FailNextRegistration;
  static Dictionary<Recipe,string> owners = new(); static string owner;
  public static void Register(Recipe r) { if(FailNextRegistration) {FailNextRegistration=false; throw new InvalidOperationException("Injected first-registration failure");} if(All!=null) {r.index=All.Count; All.Add(r);} RegisteredRecipes.Add(r); owners[r]=owner; }
  public static bool TryGetOwnerModGuid(Recipe recipe, out string modGuid) => owners.TryGetValue(recipe,out modGuid) && !string.IsNullOrEmpty(modGuid);
  public static void Reset() { All=new(); RegisteredRecipes=new(); owners.Clear(); owner=null; FailNextRegistration=false; }
  public static IDisposable BeginOwnerRegistration(string id) { var prior=owner; owner=id; return new Scope(()=>owner=prior); }
  public static void ClearOwnerEntries(string id, object unused) { All?.RemoveAll(r=>owners.TryGetValue(r,out var who)&&who==id); RegisteredRecipes.RemoveAll(r=>owners.TryGetValue(r,out var who)&&who==id); }
  class Scope : IDisposable { Action end; public Scope(Action a){end=a;} public void Dispose()=>end(); }
 }
}
public class PreRunScript { public static PreRunScript instance = new(); public bool isActiveAndEnabled=true; }
public class WorldGeneration { public static WorldGeneration world; public bool worldExists,generatingWorld; }
namespace UnityEngine.SceneManagement {
 public class Scene { public string name="PreGen"; }
 public static class SceneManager { public static Scene Current=new(); public static Scene GetActiveScene()=>Current; }
}
namespace EnhancedTools.Rewrite { public static class MultiplayerAuthority { public static bool IsRunning; } }
namespace EnhancedTools.Fixes { public static class FixSettings { public static Switch DdenOverride=new(); public static Switch DeepRecipeOptimization=new(); public class Switch { public bool Value; } } }
namespace EnhancedTools { public class Plugin { public static Log Logger=new(); public class Log { public void LogError(string x)=>Console.WriteLine(x); public void LogInfo(string x)=>Console.WriteLine(x); public void LogWarning(string x)=>Console.WriteLine(x); } } }namespace CUCoreLib.Networking {
 public static class MultiplayerBridge { public static bool IsRunning,IsClient,IsServer; }
 public static class MultiplayerSyncRegistry {
  public static Dictionary<string,Func<Newtonsoft.Json.Linq.JObject>> Modules=new();
  public static void RegisterModule(string key,Func<Newtonsoft.Json.Linq.JObject> capture)=>Modules[key]=capture;
 }
}
namespace Together { public static class Net { public static object Transport {get;set;}=new(); } }
namespace HarmonyLib {
 public static class AccessTools {
  public static Type TypeByName(string name)=>name=="Together.Net"?typeof(Together.Net):null;
  public static System.Reflection.PropertyInfo Property(Type t,string name)=>t.GetProperty(name);
 }
}
