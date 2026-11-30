using DDEN.MPreducer.Integration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

int checks = 0;
void Check(bool value, string why) { checks++; if (!value) throw new Exception(why); }
void Reject(Action action, string why) { bool rejected = false; try { action(); } catch { rejected = true; } Check(rejected, why); }
const string key = "ee3dc5c2-065d-472b-b58b-9b2efecf9d75:06000001";
const string second = "ee3dc5c2-065d-472b-b58b-9b2efecf9d75:06000002";
var client = new BootstrapClient();
DDEN.Shared.Reflect.Found = null; client.Resolve(0);
Check(!client.Available, "missing optional bridge remains unavailable");
DDEN.Shared.Reflect.Found = typeof(FakeBridge); client.Resolve(.5);
Check(!client.Available, "unresolved bridge lookup is throttled to one second");
FakeBridge.ApiVersion = 2; client.Resolve(1);
Check(!client.Available && client.Problem == "bootstrap_api_mismatch", "unknown bridge API is rejected");
FakeBridge.ApiVersion = 1; client.Resolve(2);
Check(client.Available && client.Problem == null, "recognized complete bridge clears resolve error");
FakeBridge.Payload = JsonConvert.SerializeObject(new { registered = true, observe = false, scheduling = false, problem = "", entries = new[] { new { key, @protected = false, allowed = false, calls = 1, averageMs = .2, peakMs = .3 } } });
var snapshot = client.Capture();
Check(snapshot.Problem == null && snapshot.Entries[0].Key == key && snapshot.Entries[0].AverageMs == .2, "camel-case runtime fields map and empty problem becomes healthy null");
string valid = FakeBridge.Payload;
Check(snapshot.Catalog == null, "older API v1 snapshots without optional catalog coverage remain compatible");
var covered = JObject.Parse(valid);
covered["catalog"] = JObject.FromObject(new { limited = true, entryLimitReached = false, assemblyLimitReached = false,
    assemblies = new[] { new { assembly = "OwnedCatalog", retained = 128, limit = 128 } }, futureDetail = new { ignored = true } });
covered["futureBridgeField"] = new JObject { ["ignored"] = true };
FakeBridge.Payload = covered.ToString(Formatting.None);
snapshot = client.Capture();
Check(snapshot.Problem == null && snapshot.Catalog.Limited && !snapshot.Catalog.EntryLimitReached
    && snapshot.Catalog.Assemblies.Single().Retained == 128,
    "optional catalog coverage and unknown future fields do not become runtime failures");
foreach (string legacyProblem in new[] { "assembly_entry_limit_reached", "catalog_limit_reached", "assembly_limit_reached" })
{
    var legacy = JObject.Parse(valid); legacy["problem"] = legacyProblem;
    FakeBridge.Payload = legacy.ToString(Formatting.None); snapshot = client.Capture();
    Check(snapshot.Problem == null && snapshot.Catalog.Limited
        && snapshot.Catalog.EntryLimitReached == (legacyProblem == "catalog_limit_reached")
        && snapshot.Catalog.AssemblyLimitReached == (legacyProblem == "assembly_limit_reached")
        && snapshot.Catalog.Assemblies.Length == 0,
        "known legacy capacity notice is translated without inventing per-assembly omissions: " + legacyProblem);
}
foreach (string problem in new[] { "snapshot_limit_reached", "timing_patch_unavailable", "bootstrap_cleanup_failed", "unknown_future_failure" })
{
    covered["problem"] = problem; FakeBridge.Payload = covered.ToString(Formatting.None);
    Check(client.Capture().Problem == problem, "coverage must preserve actual or unknown runtime failure: " + problem);
}
covered["problem"] = "";
foreach (Action<JObject> corrupt in new Action<JObject>[] {
    item => item.Remove("limited"), item => item.Remove("entryLimitReached"), item => item.Remove("assemblyLimitReached"),
    item => item.Remove("assemblies"), item => item["assemblies"] = null,
    item => item["assemblies"] = new JArray(Enumerable.Range(0, 33).Select(_ => item["assemblies"][0].DeepClone())),
    item => item["assemblies"][0] = null,
    item => item["assemblies"][0]["assembly"] = "", item => item["assemblies"][0]["assembly"] = new string('x', 129),
    item => item["assemblies"][0]["retained"] = -1, item => item["assemblies"][0]["retained"] = 129,
    item => item["assemblies"][0]["limit"] = 0, item => item["assemblies"][0]["limit"] = 257 })
{
    var invalidCoverage = (JObject)covered.DeepClone(); corrupt((JObject)invalidCoverage["catalog"]);
    FakeBridge.Payload = invalidCoverage.ToString(Formatting.None);
    Reject(() => client.Capture(), "malformed optional catalog coverage rejected within bridge bounds");
}
foreach (string invalid in new[] { "", "null", "{}", "{\"registered\":true,\"observe\":false,\"scheduling\":false,\"entries\":null}",
    valid.Replace("\"protected\":false,", ""), valid.Replace("\"allowed\":false,", ""),
    valid.Replace(key, "not-an-entry-id"), valid.Replace("\"calls\":1", "\"calls\":-1"),
    valid.Replace("\"averageMs\":0.2", "\"averageMs\":\"NaN\""),
    valid.Replace("\"peakMs\":0.3", "\"peakMs\":-1"), valid.Replace("[{", "[null,{"), new string('x', 1024 * 1024 + 1) })
{ FakeBridge.Payload = invalid; Reject(() => client.Capture(), "malformed/bounded snapshot rejected"); }
var entryJson = valid.Substring(valid.IndexOf("[{", StringComparison.Ordinal) + 1).TrimEnd('}').TrimEnd(']');
FakeBridge.Payload = valid.Replace("[" + entryJson + "]", "[" + entryJson + "," + entryJson + "]");
Reject(() => client.Capture(), "duplicate entry identities rejected");
var callbackError = new InvalidOperationException("fixture callback"); FakeBridge.ConfigureError = callbackError;
try { client.Configure(true, true, .4, 2); throw new Exception("missing callback exception"); }
catch (InvalidOperationException error) { Check(ReferenceEquals(callbackError, error), "bridge callback exceptions retain identity"); }
FakeBridge.ConfigureError = null;

snapshot = new InterceptionSnapshot { Entries = new[] { new InterceptionEntry { Key = key } } };
var permissions = new InterceptionPermissions(); int applies = 0;
Func<string, bool, bool> apply = (_, _) => { applies++; return true; };
Check(permissions.Restore(snapshot, key, apply) == null && applies == 1 && snapshot.Entries[0].Allowed, "saved opt-in restored once for discovered exact identity");
snapshot.Entries[0].Allowed = false;
permissions.Restore(snapshot, key, apply);
Check(applies == 1 && !snapshot.Entries[0].Allowed, "runtime revocation never triggers periodic re-authorization");
permissions.Restore(snapshot, "", apply); permissions.Restore(snapshot, key, apply);
Check(applies == 2 && snapshot.Entries[0].Allowed, "explicit remove then add authorizes a new attempt");
snapshot.Entries[0].Protected = true; permissions.Restore(snapshot, key, apply);
Check(applies == 2 && snapshot.Entries[0].Allowed, "temporary protection does not automatically erase requested permission");
permissions.Restore(snapshot, "", apply);
Check(applies == 3 && !snapshot.Entries[0].Allowed, "explicit revoke works while entry is protected");
Check(permissions.Restore(snapshot, key, apply) == key && applies == 3, "protected entry cannot receive restored permission");
snapshot.Entries[0].Protected = false; permissions.Restore(snapshot, key, apply);
Check(applies == 3 && !snapshot.Entries[0].Allowed, "protection removal does not silently retry failed permission");
snapshot.Entries = new[] { snapshot.Entries[0], new InterceptionEntry { Key = second } };
permissions.Restore(snapshot, key + ";" + second, apply);
Check(applies == 4 && snapshot.Entries[1].Allowed, "newly discovered entry has a separate bounded restore attempt");
Reject(() => permissions.Restore(snapshot, key, (_, _) => false), "failed revoke raises control failure for native fallback");
permissions.Restore(snapshot, key, apply);
Check(applies == 5 && !snapshot.Entries[1].Allowed, "failed revocation is retried rather than remembered as completed");
var rejected = new InterceptionPermissions(); int attempts = 0;
rejected.Restore(snapshot, key, (_, _) => { attempts++; return false; });
rejected.Restore(snapshot, key, (_, _) => { attempts++; return true; });
Check(attempts == 1 && !snapshot.Entries[0].Allowed, "rejected allow callback is not retried every snapshot");
rejected.Remember(key, true); snapshot.Entries[0].Allowed = true;
rejected.Restore(snapshot, key, apply);
Check(applies == 5, "successful manual selection is not duplicated by restoration");
Console.WriteLine("PASS " + checks + " bootstrap client/permission checks; no game started");

public static class FakeBridge
{
    public static int ApiVersion { get; set; } = 1;
    public static string Payload;
    public static Exception ConfigureError;
    public static void Configure(bool observe, bool scheduling, double budget, int delay) { if (ConfigureError != null) throw ConfigureError; }
    public static bool SetAllowed(string key, bool allowed) => true;
    public static string GetSnapshotJson() => Payload;
    public static void ResetLearning() { }
}
namespace DDEN.Shared
{
    internal static class Reflect
    {
        internal static Type Found;
        internal static Type Type(string name) => name == "DDEN.ModLoader.RuntimeBridge" ? Found : null;
    }
}
