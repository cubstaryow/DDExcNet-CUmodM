using EnhancedTools;
using CUCoreLib.Registries;

// Balance checks inspect pure mode definitions; runtime availability is tested separately.
var before = RecipeOverrides.CollectMode(false).ToArray();
string Snapshot(Recipe r) => string.Join(";", r.items.Select(i => $"{i.specificId}:{i.minimumCondition}:{i.quality?.id}:{i.quality?.amount}"));
var snapshots = before.Select(Snapshot).ToArray();
int checkCount = 0;
void Check(bool ok, string name) { checkCount++; if (!ok) throw new Exception(name); }
Check(RecipeRegistry.All.Count == 0 && RecipeRegistry.RegisteredRecipes.Count == 0, "Definition collection registered live recipes");
RecipeRegistry.All = RecipeOverrides.CollectMode(true);
Check(RecipeRegistry.All.Count == before.Length + 4, "Expected four compact component definitions");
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
Check(RecipeRegistry.RegisteredRecipes.Count == 0, "Compacted definitions reached CCL registration");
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
RecipeRegistry.All = RecipeOverrides.CollectMode(true, true);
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
Check(before.Single(r=>r.result.id=="standardcanteen").INT == 10 &&
 RecipeOverrides.CollectMode(true).Single(r=>r.result.id=="standardcanteen").INT == 10 &&
 RecipeOverrides.CollectMode(true,true).Single(r=>r.result.id=="standardcanteen").INT == 10,
 "Standard canteen must retain INT 10 in all three modes");
RecipeLayoutChecks.Run(Check);
RoundtripChecks.Run(Check);
SavedRecipeModeChecks.Run(Check);
Console.WriteLine($"PASS {checkCount} offline assertions; Unity/Together live execution remains untested");
public class Recipe { public bool specialKnown, isRepair, hasMadeBefore; public int INT, index; public List<RecipeItem> items; public RecipeResult result; public Recipes.RecipeCategory category; }
public class RecipeResult { public string id; public int amount; public bool isLiquid, dontDrainResultLiquid; public float resultCondition; }
public class Body { }
public class SavedRecipeData { public (bool, int)[] saved; }
public static class Recipes { public static List<Recipe> recipes => RecipeRegistry.All; public enum RecipeCategory { Utilities, Tools, Medicine, Materials } }
public class RecipeItem {
    public bool specific, isLiquid, noMaxCondition; public bool destroyItem = true;
    public string specificId, ignoredId; public CraftingQuality quality; public float minimumCondition;
    public RecipeItem(float minimumCondition = .9f) { this.minimumCondition = minimumCondition; }
}
public class CraftingQuality { public string id; public float amount; public CraftingQuality(string id, float amount) { this.id = id; this.amount = amount; } }
namespace CUCoreLib.Registries {
 public static class SaveRegistry {
  public static void RegisterBodyProvider(string key, CUCoreLib.Saving.IBodySaveProvider provider) { }
  public static void RegisterWorldProvider(string key, CUCoreLib.Saving.IWorldSaveProvider provider) { }
 }
 public static class RecipeRegistry {
  public static List<Recipe> All = new();
  internal static List<Recipe> RegisteredRecipes = new();
  internal static bool FailNextRegistration;
  static Dictionary<Recipe,string> owners = new(); static string owner;
  // Test fixture models CCL's ordered ingredient-key dimensions. This is not
  // game execution: its structured encoding merely preserves the same identity distinctions.
  internal static string BuildRecipeKey(Recipe r) => r?.result == null ? "" : new Newtonsoft.Json.Linq.JArray(
   r.result.id, r.result.amount, r.result.resultCondition, r.result.isLiquid,
   new Newtonsoft.Json.Linq.JArray((r.items ?? new()).Select(i => i == null ? Newtonsoft.Json.Linq.JValue.CreateNull() : (Newtonsoft.Json.Linq.JToken)new Newtonsoft.Json.Linq.JArray(
    i.minimumCondition, i.isLiquid, i.specific, i.specificId?.Trim() ?? "", i.destroyItem, i.quality?.id ?? "", i.quality == null ? "" : i.quality.amount.ToString(System.Globalization.CultureInfo.InvariantCulture)))))
   .ToString(Newtonsoft.Json.Formatting.None);
  public static void Register(Recipe r) { if(FailNextRegistration) {FailNextRegistration=false; throw new InvalidOperationException("Injected first-registration failure");} if(All!=null) {r.index=All.Count; All.Add(r);} RegisteredRecipes.Add(r); owners[r]=owner; }
  public static bool TryGetOwnerModGuid(Recipe recipe, out string modGuid) => owners.TryGetValue(recipe,out modGuid) && !string.IsNullOrEmpty(modGuid);
  public static void Reset() { All=new(); RegisteredRecipes=new(); owners.Clear(); owner=null; FailNextRegistration=false; }
  public static IDisposable BeginOwnerRegistration(string id) { var prior=owner; owner=id; return new Scope(()=>owner=prior); }
  public static void ClearOwnerEntries(string id, object unused) { All?.RemoveAll(r=>owners.TryGetValue(r,out var who)&&who==id); RegisteredRecipes.RemoveAll(r=>owners.TryGetValue(r,out var who)&&who==id); }
  class Scope : IDisposable { Action end; public Scope(Action a){end=a;} public void Dispose()=>end(); }
 }
}
namespace CUCoreLib.Saving {
 public class SaveRestoreContext { }
 public class WorldSaveContext { }
 public interface IBodySaveProvider { int GetVersion(); Newtonsoft.Json.Linq.JToken Capture(Body body); void Restore(Body body, Newtonsoft.Json.Linq.JToken payload, int version, SaveRestoreContext context); }
 public interface IWorldSaveProvider { int GetVersion(); Newtonsoft.Json.Linq.JToken Capture(WorldSaveContext world); void Restore(WorldSaveContext world, Newtonsoft.Json.Linq.JToken payload, int version, SaveRestoreContext context); }
}
namespace EnhancedTools.Rewrite { internal static class RecipeProgressSaveProvider { internal const string Key = "com.a4kk.enhancedtools.recipes.v1"; } }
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
