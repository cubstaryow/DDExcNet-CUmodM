using System.Collections;
using System.Reflection;
using BepInEx.Configuration;

namespace DDEN.Shared
{
    internal static class ConfigImport
    {
        // Import only unbound settings. Bind will validate values and persist them in the new file.
        public static void ImportMissing(ConfigFile target, string legacyFile, params string[] sections)
        {
            try
            {
                var path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(target.ConfigFilePath), System.IO.Path.GetFileName(legacyFile));
                if (!System.IO.File.Exists(path)) return;
                var legacy = new ConfigFile(path, false) { SaveOnConfigSet = false };
                var property = typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (!(property?.GetValue(legacy) is IDictionary source) || !(property.GetValue(target) is IDictionary destination)) return;
                foreach (DictionaryEntry pair in source)
                    if (pair.Key is ConfigDefinition key && System.Array.IndexOf(sections, key.Section) >= 0
                        && !target.ContainsKey(key) && !destination.Contains(key))
                        destination.Add(key, pair.Value);
            }
            catch (System.Exception ex) { Log.Warn("Legacy configuration import failed: " + ex.Message); }
        }
    }
}
