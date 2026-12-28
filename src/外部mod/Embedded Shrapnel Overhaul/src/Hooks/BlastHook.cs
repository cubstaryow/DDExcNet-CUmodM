using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>
    /// WorldGeneration.CreateExplosion. A batch baseline detects which limbs had their count raised
    /// by this explosion; the old count is put back and an explosion rule is rolled. The call stack
    /// classifies mine / dynamite / damaged turret / anything else, and the cause is cached per
    /// ExplosionParams for Together's boom claim bridge (FIFO of 256 entries).
    /// </summary>
    [HarmonyPatch(typeof(WorldGeneration), nameof(WorldGeneration.CreateExplosion))]
    internal static class BlastHook
    {
        private const int CauseCacheSize = 256;
        private static readonly LimbBaseline Baseline = new LimbBaseline();
        private static readonly Dictionary<ExplosionParams, DamageCause> CauseLookup =
            new Dictionary<ExplosionParams, DamageCause>();
        private static readonly Queue<ExplosionParams> CauseOrder = new Queue<ExplosionParams>();
        private static readonly List<Limb> ScanBuffer = new List<Limb>();

        internal static DamageCause CauseOf(ExplosionParams param)
        {
            if (param == null) return DamageCause.OtherBlast;
            DamageCause cause;
            return CauseLookup.TryGetValue(param, out cause) ? cause : DamageCause.OtherBlast;
        }

        private static void CacheCause(ExplosionParams param, DamageCause cause)
        {
            if (param == null) return;
            if (!CauseLookup.ContainsKey(param))
            {
                CauseOrder.Enqueue(param);
                while (CauseOrder.Count > CauseCacheSize)
                {
                    ExplosionParams old = CauseOrder.Dequeue();
                    if (old != null) CauseLookup.Remove(old);
                }
            }
            CauseLookup[param] = cause;
        }

        [HarmonyPrefix]
        private static bool Before(ExplosionParams param)
        {
            Baseline.Clear();
            bool classify = !ShardHub.InSession || ShardHub.ActiveHost;
            if (param != null && classify) CacheCause(param, ReadCallStack());

            LimbScan.Fill(ScanBuffer);
            Baseline.Capture(ScanBuffer);
            return true;
        }

        [HarmonyPostfix]
        private static void After(ExplosionParams param)
        {
            if (Baseline.IsEmpty) return;
            DamageCause cause = CauseOf(param);
            List<Limb> hit = Baseline.RestoreGrown();
            for (int i = 0; i < hit.Count; i++) ShardHub.Inject(hit[i], cause);
        }

        private static DamageCause ReadCallStack()
        {
            var trace = new StackTrace();
            for (int i = 0; i < trace.FrameCount; i++)
            {
                StackFrame frame = trace.GetFrame(i);
                if (frame == null) continue;
                DamageCause cause = ClassifyFrame(frame.GetMethod());
                if (cause != DamageCause.None) return cause;
            }
            return DamageCause.OtherBlast;
        }

        private static DamageCause ClassifyFrame(MethodBase method)
        {
            if (method == null) return DamageCause.None;
            string owner = method.DeclaringType != null ? method.DeclaringType.Name : string.Empty;
            string member = method.Name;
            if (owner == "TrapClaim" && member == "ConsumeMine") return DamageCause.MineBlast;
            if (owner == "MineScript" && (member == "Update" || member == "OnDestroy")) return DamageCause.MineBlast;
            if (owner == "CustomItemBehaviour" && member == "DynamiteExplode") return DamageCause.DynamiteBlast;
            if (owner == "TurretScript" && member == "Update") return DamageCause.TurretBlast;
            return DamageCause.None;
        }

        internal static void Undo()
        {
            Baseline.RestoreAll();
        }
    }
}
