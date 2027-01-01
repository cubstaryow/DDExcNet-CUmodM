using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace DDEN.LoongNova
{
    /// <summary>Values intentionally mirror CUCoreLib.Networking.KrokMpSaveScope.</summary>
    internal enum ResolvedSaveScope
    {
        NotActive = 0,
        Client = 1,
        Shared = 2,
        Player = 3,
        Unsupported = 4
    }

    internal static class MultiSlotSaveRules
    {
        internal static string NormalizeDir(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            return Path.GetFullPath(path.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        internal static ResolvedSaveScope ResolveMpScope(
            bool isRunning,
            bool isClient,
            string activePath,
            string sessionRoot,
            string mpSaveFolder,
            string hostSaveFolder,
            string vanillaFolder,
            out string directory)
        {
            directory = null;
            if (!isRunning)
            {
                directory = NormalizeDir(activePath) ?? NormalizeDir(vanillaFolder);
                return ResolvedSaveScope.NotActive;
            }
            if (isClient) return ResolvedSaveScope.Client;

            string active = NormalizeDir(activePath);
            if (active == null) return ResolvedSaveScope.Unsupported;

            string[] roots = { NormalizeDir(sessionRoot), NormalizeDir(mpSaveFolder), NormalizeDir(hostSaveFolder) };
            for (int i = 0; i < roots.Length; i++)
            {
                string root = roots[i];
                if (root == null) continue;
                bool duplicate = false;
                for (int prev = 0; prev < i; prev++)
                {
                    if (roots[prev] != null && string.Equals(roots[prev], root, StringComparison.OrdinalIgnoreCase))
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate) continue;

                if (string.Equals(active, root, StringComparison.OrdinalIgnoreCase))
                {
                    directory = active;
                    return ResolvedSaveScope.Shared;
                }
                string prefix = root + Path.DirectorySeparatorChar;
                if (active.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    directory = active;
                    return ResolvedSaveScope.Player;
                }
            }

            string vanilla = NormalizeDir(vanillaFolder);
            if (vanilla != null && string.Equals(active, vanilla, StringComparison.OrdinalIgnoreCase))
            {
                directory = active;
                return ResolvedSaveScope.NotActive;
            }

            return ResolvedSaveScope.Unsupported;
        }

        internal static string ResolveLiveMpFolder(
            string hardcodedMpSave,
            string sessionSaveFolder,
            string mpSaveFolder,
            bool isRunning,
            bool inDebugMap)
        {
            if (isRunning || inDebugMap)
            {
                if (!string.IsNullOrWhiteSpace(sessionSaveFolder)) return sessionSaveFolder;
                if (!string.IsNullOrWhiteSpace(mpSaveFolder)) return mpSaveFolder;
                return hardcodedMpSave;
            }

            string normalizedCurrent = NormalizeDir(hardcodedMpSave);
            string normalizedSession = NormalizeDir(sessionSaveFolder);
            string normalizedMp = NormalizeDir(mpSaveFolder);

            if (normalizedCurrent != null && (
                (normalizedSession != null && string.Equals(normalizedCurrent, normalizedSession, StringComparison.OrdinalIgnoreCase))
                || (normalizedMp != null && normalizedCurrent.StartsWith(normalizedMp + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))))
            {
                return hardcodedMpSave;
            }

            if (normalizedSession != null && !string.Equals(normalizedSession, normalizedCurrent, StringComparison.OrdinalIgnoreCase))
            {
                return sessionSaveFolder;
            }

            if (normalizedMp != null && !string.Equals(normalizedMp, normalizedCurrent, StringComparison.OrdinalIgnoreCase))
            {
                return mpSaveFolder;
            }

            return hardcodedMpSave;
        }

        internal static bool MergeHostPlayerDataIntoRoot(JObject rootSave, JObject hostPlayerSave)
        {
            if (rootSave == null) return false;
            var hostCcl = hostPlayerSave?["CUCoreLib"] as JObject;
            if (hostCcl == null) return false;

            var rootCcl = rootSave["CUCoreLib"] as JObject;
            bool created = rootCcl == null;
            if (created)
            {
                rootCcl = new JObject { ["version"] = hostCcl["version"] != null ? hostCcl["version"].DeepClone() : JToken.FromObject(1) };
            }

            bool changed = false;
            foreach (string key in new[] { "body", "limbs", "items" })
            {
                var source = hostCcl[key];
                if (source == null || !source.HasValues) continue;
                var existing = rootCcl[key];
                if (existing != null && existing.HasValues) continue;
                rootCcl[key] = source.DeepClone();
                changed = true;
            }

            if (created && changed) rootSave["CUCoreLib"] = rootCcl;
            return changed;
        }

        internal static bool MergeCapturedItemsIntoSnapshot(JObject save, JObject capturedItems)
        {
            if (save == null || capturedItems == null || !capturedItems.HasValues) return false;
            var ccl = save["CUCoreLib"] as JObject;
            if (ccl == null)
            {
                ccl = new JObject { ["version"] = 1 };
                save["CUCoreLib"] = ccl;
            }
            ccl["items"] = capturedItems.DeepClone();
            return true;
        }

        internal static JObject ExtractSnapshotItems(JObject save)
            => save?["CUCoreLib"]?["items"] as JObject;

        internal static JObject WrapCclPayload(JToken payload, int version)
        {
            return new JObject
            {
                ["version"] = Math.Max(0, version),
                ["payload"] = payload != null ? payload.DeepClone() : JValue.CreateNull()
            };
        }

        internal static bool MergeLoongNovaPayload(JObject saveRoot, JObject bodyEntries, JObject itemEntries, string keyPrefix)
        {
            if (saveRoot == null || string.IsNullOrEmpty(keyPrefix)) return false;

            var cu = saveRoot["CUCoreLib"] as JObject;
            bool createdCu = cu == null;
            if (createdCu)
            {
                cu = new JObject { ["version"] = 1 };
            }

            bool changed = false;

            // 1. Merge body providers owned by LoongNova (clear stale keyPrefix entries first).
            var cuBody = cu["body"] as JObject;
            if (cuBody != null)
            {
                changed |= RemovePrefixedProperties(cuBody, keyPrefix);
            }
            if (bodyEntries != null && bodyEntries.HasValues)
            {
                if (cuBody == null) { cuBody = new JObject(); cu["body"] = cuBody; }
                foreach (JProperty prop in bodyEntries.Properties())
                {
                    cuBody[prop.Name] = prop.Value.DeepClone();
                    changed = true;
                }
            }

            // 2. Merge item providers owned by LoongNova (clear stale keyPrefix entries on all items).
            var cuItems = cu["items"] as JObject;
            if (cuItems != null)
            {
                var emptyItemKeys = new System.Collections.Generic.List<string>();
                foreach (JProperty itemProp in cuItems.Properties())
                {
                    if (itemProp.Value is JObject providersObj)
                    {
                        if (RemovePrefixedProperties(providersObj, keyPrefix))
                            changed = true;
                        if (!providersObj.HasValues)
                            emptyItemKeys.Add(itemProp.Name);
                    }
                }
                for (int i = 0; i < emptyItemKeys.Count; i++)
                {
                    cuItems.Remove(emptyItemKeys[i]);
                    changed = true;
                }
            }
            if (itemEntries != null && itemEntries.HasValues)
            {
                if (cuItems == null) { cuItems = new JObject(); cu["items"] = cuItems; }
                foreach (JProperty itemProp in itemEntries.Properties())
                {
                    if (!(itemProp.Value is JObject srcProviders) || !srcProviders.HasValues) continue;
                    var destProviders = cuItems[itemProp.Name] as JObject;
                    if (destProviders == null)
                    {
                        destProviders = new JObject();
                        cuItems[itemProp.Name] = destProviders;
                    }
                    foreach (JProperty provProp in srcProviders.Properties())
                    {
                        destProviders[provProp.Name] = provProp.Value.DeepClone();
                        changed = true;
                    }
                }
            }

            if (createdCu && changed)
                saveRoot["CUCoreLib"] = cu;

            return changed;
        }

        private static bool RemovePrefixedProperties(JObject obj, string prefix)
        {
            if (obj == null || string.IsNullOrEmpty(prefix)) return false;
            var toRemove = new System.Collections.Generic.List<string>();
            foreach (JProperty prop in obj.Properties())
            {
                if (prop.Name.StartsWith(prefix, StringComparison.Ordinal))
                    toRemove.Add(prop.Name);
            }
            for (int i = 0; i < toRemove.Count; i++)
                obj.Remove(toRemove[i]);
            return toRemove.Count > 0;
        }
    }
}
