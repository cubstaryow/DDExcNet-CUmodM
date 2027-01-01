using System;
using System.Collections.Generic;

namespace EmbeddedShrapnelOverhaul
{
    internal static class LimbScan
    {
        /// <summary>Fills output with every limb of every known player, plus the local camera body.</summary>
        internal static void Fill(List<Limb> output)
        {
            if (output == null) return;
            output.Clear();
            var seen = new HashSet<Limb>();

            if (ShardHub.TransportAvailable)
            {
                try
                {
                    TogetherGateway.AppendPlayerLimbs(output, seen);
                }
                catch (Exception error)
                {
                    if (ShardOverhaulPlugin.VerboseLog) ShardOverhaulPlugin.LogWarn("[ESO] player limb scan failed: " + error.Message);
                }
            }

            try
            {
                Body local = PlayerCamera.main != null ? PlayerCamera.main.body : null;
                if (local != null && local.limbs != null)
                {
                    foreach (Limb limb in local.limbs)
                    {
                        if (limb != null && seen.Add(limb)) output.Add(limb);
                    }
                }
            }
            catch (Exception error)
            {
                if (ShardOverhaulPlugin.VerboseLog) ShardOverhaulPlugin.LogWarn("[ESO] local limb scan failed: " + error.Message);
            }
        }
    }

    /// <summary>Runs every frame: restores limbs left at the -1 sentinel by a hook whose postfix never ran.</summary>
    internal static class PendingRestore
    {
        internal static void RecoverAll()
        {
            GlassFootstepHook.Undo();
            BulbBurstHook.Undo();
            GunHitHook.Undo();
            NeedleHook.Undo();
            BlastHook.Undo();
            IcicleHook.Undo();
            TogetherBinding.RecoverBridges();
        }
    }
}
