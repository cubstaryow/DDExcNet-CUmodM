using System;
using System.Collections.Generic;
using System.IO;

namespace DDEN.SaveEditor
{
    internal sealed partial class SaveDocument
    {
        // ===== 目标枚举（QoL 多存档位 + 多人 bundle）=====
        public static List<TargetRow> BuildTargets()
        {
            var targets = new List<TargetRow>();
            string folder = Qol.SaveFolder;
            List<string> slots = Qol.Slots();

            foreach (string slot in slots)
            {
                if (string.IsNullOrEmpty(slot)) continue;
                string full = System.IO.Path.Combine(folder, slot);
                if (!File.Exists(full)) continue;

                targets.Add(new TargetRow
                {
                    Path = full,
                    Label = slot,
                    IsMain = true,
                    IsCurrent = Qol.IsCurrentSlot(slot),
                    Kind = "存档位"
                });

                PlayerSaves.Append(targets, full);
            }

            return targets;
        }
    }
}
