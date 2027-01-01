using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DDEN.Shared;

namespace DDEN.SaveEditor
{
    internal static class PlayerSaves
    {
        internal static void Append(List<TargetRow> targets, string full)
        {
            foreach (string playerSave in ListMpPlayerSaves(full))
            {
                string slotName = System.IO.Path.GetFileNameWithoutExtension(full);
                string fileName = System.IO.Path.GetFileName(playerSave);
                string parentDir = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(playerSave));
                bool inBundleRoot = string.Equals(parentDir, slotName + ".mp", StringComparison.OrdinalIgnoreCase);
                bool isWorld = inBundleRoot && string.Equals(fileName, "save.sv", StringComparison.OrdinalIgnoreCase);
                string playerKey = inBundleRoot ? System.IO.Path.GetFileNameWithoutExtension(fileName) : parentDir;

                targets.Add(new TargetRow
                {
                    Path = playerSave,
                    Label = isWorld ? slotName + ".mp · 世界存档" : slotName + ".mp · " + ShortenPlayer(playerKey),
                    IsMain = false,
                    IsCurrent = false,
                    Kind = isWorld ? "多人世界" : "多人玩家快照"
                });
            }
        }

        private static string ShortenPlayer(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return "?";
            string name = dir.Replace("STEAM_", string.Empty);
            return name.Length <= 5 ? name : "…" + name.Substring(name.Length - 5);
        }

        /// <summary>多人槽位的伴随目录：slot_1.sv → slot_1.mp（内含每人 save.sv）。</summary>
        public static string GetMpBundleDir(string savePath)
        {
            if (string.IsNullOrEmpty(savePath)) return null;
            string dir = Path.Combine(Path.GetDirectoryName(savePath) ?? string.Empty,
                                      Path.GetFileNameWithoutExtension(savePath) + ".mp");
            return Directory.Exists(dir) ? dir : null;
        }

        /// <summary>列出多人 bundle 里的“每人一份”存档。</summary>
        public static List<string> ListMpPlayerSaves(string savePath)
        {
            var result = new List<string>();
            string bundle = GetMpBundleDir(savePath);
            if (bundle == null) return result;
            try
            {
                foreach (string playerDir in Directory.GetDirectories(bundle))
                {
                    string candidate = Path.Combine(playerDir, "save.sv");
                    if (File.Exists(candidate)) result.Add(candidate);
                }
                foreach (string flatSave in Directory.GetFiles(bundle, "*.sv").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    if (!string.Equals(Path.GetFileName(flatSave), "save.sv", StringComparison.OrdinalIgnoreCase)
                        && !result.Contains(flatSave))
                    {
                        result.Add(flatSave);
                    }
                }
                string worldSave = Path.Combine(bundle, "save.sv");
                if (File.Exists(worldSave)) result.Insert(0, worldSave);
            }
            catch (Exception ex)
            {
                Log.Warn($"枚举多人 bundle 失败：{ex.Message}");
            }
            return result;
        }
    }
}
