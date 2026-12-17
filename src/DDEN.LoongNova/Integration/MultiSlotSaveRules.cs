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
    }
}
