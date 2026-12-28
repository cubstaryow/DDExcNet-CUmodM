using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>Embedded Shrapnel Overhaul 1.0.2 — independent rewrite with a fresh identity.</summary>
    [BepInPlugin(ModGuid, ModTitle, ModVersion)]
    [BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class ShardOverhaulPlugin : BaseUnityPlugin
    {
        public const string ModGuid = "local.laisiruiwa.embeddedshrapneloverhaul";
        public const string ModTitle = "Embedded Shrapnel Overhaul";
        public const string ModVersion = "1.0.2";

        internal static ShardOverhaulPlugin Instance;
        internal static bool VerboseLog;
        private ConfigEntry<bool> _verbose;

        internal static Sprite MetalShardSprite { get; private set; }
        internal static Sprite GlassShardSprite { get; private set; }
        internal static Sprite StalactiteShardSprite { get; private set; }

        internal static void LogInfo(string line) { if (Instance != null) Instance.Logger.LogInfo(line); }
        internal static void LogWarn(string line) { if (Instance != null) Instance.Logger.LogWarning(line); }
        internal static void LogError(string line) { if (Instance != null) Instance.Logger.LogError(line); }

        private void Awake()
        {
            Instance = this;
            _verbose = Config.Bind("General", "DebugLog", true, "Write shard injections, host pushes and guest snapshots to the log.");
            VerboseLog = _verbose.Value;

            MetalShardSprite = EmbeddedImage.Decode("eso.metal.png", "ESO Metal Splinter");
            GlassShardSprite = EmbeddedImage.Decode("eso.glass.png", "ESO Glass Splinter");
            StalactiteShardSprite = EmbeddedImage.Decode("eso.stalactite.png", "ESO Stalactite Splinter");

            var patchSet = new Harmony(ModGuid);
            try
            {
                patchSet.PatchAll(typeof(ShardOverhaulPlugin).Assembly);
                foreach (MethodBase hooked in patchSet.GetPatchedMethods())
                {
                    Logger.LogInfo("[ESO] hooked: " + (hooked.DeclaringType != null ? hooked.DeclaringType.Name : "?") + "." + hooked.Name);
                }
            }
            catch (Exception error)
            {
                Logger.LogError("[ESO] game hook pass failed: " + error);
            }

            try
            {
                TogetherBinding.Install(patchSet);
            }
            catch (Exception error)
            {
                Logger.LogError("[ESO] Together binding failed: " + error);
            }

            Logger.LogInfo("[ESO] " + ModVersion + " ready; guid=" + ModGuid);
        }

        private void Update()
        {
            TogetherBinding.Maintain();
            ShardHub.Pump();
        }
    }
}
