using System;
using BepInEx.Configuration;
using CUCoreLib.Registries;
using DDEN.Shared;
using HarmonyLib;

namespace DDEN.LoongNova
{
    // A separate patch owner lets the prototype fail closed without disabling the arsenal.
    internal static class ExoFeature
    {
        private static Harmony _patches;
        private static ConfigEntry<bool> _enabled;
        internal static bool Available { get; private set; }
        internal static bool Faulted { get; private set; }
        internal static bool Healthy => !Faulted && (!Available || ExoClawWear.Ready);

        internal static void Initialize(ConfigFile config)
        {
            try
            {
                _enabled = config.Bind("Nova", "PoweredExoskeletonAssistance", true,
                    "动力外骨骼助力（多人由主机决定）。关闭后保留装备、护甲和电量，停止助力及耗电。 / Powered exoskeleton assistance (host-controlled in multiplayer). Disable to retain armour and stored energy without assistance or drain.");
                ExoRegistration.Register();
                MultiSlotSaveCompat.RegisterItemProvider(LoongNovaPlugin.Guid + ".exoskeleton.v1", new ExoSaveProvider());
                ExoNetwork.Initialize(() => Available && _enabled.Value);
                _patches = new Harmony(LoongNovaPlugin.Guid + ".exoskeleton");
                _patches.PatchAll(typeof(ExoPatches));
                _patches.PatchAll(typeof(ExoVisualFit));
                ExoClawWear.Install();
                DdenLocalization.Changed += ExoRegistration.RefreshText;
                Available = true;
            }
            catch (Exception error)
            {
                _patches?.UnpatchSelf();
                Fail(error);
            }
        }

        internal static void Tick()
        {
            if (!Available) return;
            try { ExoNetwork.Tick(); }
            catch (Exception error) { Fail(error); }
        }
        internal static void Fail(Exception error)
        {
            Available = false;
            if (Faulted) return;
            Faulted = true;
            ExoClawWear.Stop();
            ExoNetwork.Shutdown();
            LoongNovaPlugin.Log.Exception(error, "Exoskeleton assistance disabled; native armour retained");
        }
        internal static string FailureNote => Faulted
            ? DdenLocalization.Language == DdenLanguage.English ? "Exoskeleton assistance unavailable. See log." : "动力外骨骼助力已停用，原因见日志。"
            : DdenLocalization.Language == DdenLanguage.English ? "Exoskeleton claw protection unavailable; native claw wear retained."
                : "外骨骼爪部磨损防护不可用，保留原版爪磨损。";
        internal static void Stop()
        {
            Available = false;
            DdenLocalization.Changed -= ExoRegistration.RefreshText;
            ExoNetwork.Shutdown();
            _patches?.UnpatchSelf();
            ExoClawWear.Stop();
            ExoVisualFit.Dispose();
        }
    }
}
