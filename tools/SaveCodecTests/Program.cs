using DDEN.Shared;
using Newtonsoft.Json.Linq;

int checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
}

string folder = Path.Combine(AppContext.BaseDirectory, "save-test-" + Guid.NewGuid().ToString("N"));
string path = Path.Combine(folder, "slot.sv");
string backup = path + ".cumod.bak", legacyTemp = path + ".cumod-tmp";
try
{
    var original = new JObject { ["name"] = "玩家 🌙", ["mod"] = new JArray("未知", 123) };
    var edit = (JObject)original.DeepClone();
    edit["name"] = "更新";
    Check(SaveCodec.Write(path, original) == null, "first write creates a new slot without a backup");
    Check(JToken.DeepEquals(original, SaveCodec.Read(path)), "Unicode and unknown fields survive the save format");
    byte[] first = File.ReadAllBytes(path);
    string firstHash = SaveFile.Hash(first);
    Check(SaveFile.Matches(path, firstHash) && SaveFile.Decode(first) == SaveCodec.ReadJson(path), "read baseline matches the decoded bytes");

    File.WriteAllText(legacyTemp, "other writer");
    byte[] bytes = SaveCodec.Encode(edit);
    string writtenHash = SaveFile.Hash(bytes);
    Check(SaveFile.TryWrite(path, bytes, firstHash, out var previous) && previous == backup, "guarded replace returns the backup");
    Check(first.SequenceEqual(File.ReadAllBytes(backup)), "backup contains the exact previous slot");
    Check(SaveFile.Matches(path, writtenHash) && JToken.DeepEquals(edit, SaveCodec.Read(path)), "written bytes supply the next baseline");

    // A second writer saves after loading/encoding, before the pending edit commits.
    var external = new JObject { ["name"] = "external" };
    Check(SaveCodec.Write(path, external) == backup, "legacy Write replaces and updates the backup");
    Check(!SaveFile.TryWrite(path, first, writtenHash, out previous) && previous == null, "external edit invalidates the pending save");
    Check(JToken.DeepEquals(external, SaveCodec.Read(path)) && bytes.SequenceEqual(File.ReadAllBytes(backup)), "conflict preserves both the newer save and backup");
    Check(File.ReadAllText(legacyTemp) == "other writer", "unrelated staging file stays untouched");

    if (OperatingSystem.IsWindows())
    {
        bool refused = false;
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { SaveCodec.Write(path, original); }
            catch (IOException) { refused = true; }
        }
        Check(refused && JToken.DeepEquals(external, SaveCodec.Read(path)), "locked replacement does not truncate the source");
    }

    File.Delete(path);
    Check(!SaveFile.TryWrite(path, bytes, writtenHash, out _) && !File.Exists(path), "deleted save is not silently recreated");
    Check(Directory.GetFiles(folder, "*.cumod-tmp").Single() == legacyTemp, "success, conflicts and failed replacements clean their own staging files");
    Console.WriteLine($"PASS {checks} save codec checks using temporary slots only");
}
finally
{
    File.Delete(path);
    File.Delete(backup);
    File.Delete(legacyTemp);
    if (Directory.Exists(folder)) Directory.Delete(folder);
}
