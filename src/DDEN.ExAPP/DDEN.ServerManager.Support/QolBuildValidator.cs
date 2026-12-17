using System;
using System.Linq;
using System.Reflection;

namespace DDEN.ServerManager.Support
{
    internal static class QolBuildValidator
    {
        private const BindingFlags StaticAll = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static bool ReviewedQolBuild(string mvid) =>
            mvid == "00541570-251e-48b6-bb5f-335d505c5a9a"
            || mvid == "5ea3cb5d-6f49-4b39-b234-4693418f5c9d"
            || mvid == "2c1a215f-b7a0-42d0-b040-f77ebc2d5009"
            || mvid == "cdd4d449-8def-4098-974a-35953750d71e"
            || mvid == "bef8c37b-48f1-494a-8f26-516a2ac0d0a1";

        internal static string ReviewedQolName(string mvid) =>
            mvid == "bef8c37b-48f1-494a-8f26-516a2ac0d0a1" ? "QoL 1.1.9"
            : mvid == "cdd4d449-8def-4098-974a-35953750d71e" ? "QoL 1.1.8"
            : mvid == "2c1a215f-b7a0-42d0-b040-f77ebc2d5009" ? "QoL 1.1.7"
            : mvid == "5ea3cb5d-6f49-4b39-b234-4693418f5c9d" ? "QoL 1.1.6"
            : mvid == "00541570-251e-48b6-bb5f-335d505c5a9a" ? "QoL 1.1.5"
            : null;

        internal static bool VerifyContracts(Assembly qolAssembly, out string missing)
        {
            missing = null;
            if (qolAssembly == null) { missing = "assembly"; return false; }

            bool HasMethod(Type type, string name, int paramCount, Func<ParameterInfo[], bool> check = null)
            {
                if (type == null) return false;
                return type.GetMethods(StaticAll).Any(m =>
                {
                    if (m.Name != name) return false;
                    var ps = m.GetParameters();
                    return ps.Length == paramCount && (check == null || check(ps));
                });
            }

            bool HasMember(Type type, string name) =>
                type != null && (type.GetField(name, StaticAll) != null || type.GetProperty(name, StaticAll) != null);

            Type FindType(string fullName) => qolAssembly.GetType(fullName, throwOnError: false);

            var menu = FindType("QoL_Unknown.SaveSaveMenuPatcher");
            var bundle = FindType("QoL_Unknown.MultiplayerSaveBundle");
            var compat = FindType("QoL_Unknown.MultiplayerCompat");
            var timer = FindType("QoL_Unknown.TimerMenuPatcher");
            var mods = FindType("QoL_Unknown.ModManagementSettings");
            var seed = FindType("QoL_Unknown.SeedManager");
            var savePatcher = FindType("QoL_Unknown.SaveSystemPatcher");

            var required = new (string Name, bool Ok)[]
            {
                ("QoL_Unknown.SaveSaveMenuPatcher.RefreshSlots()", HasMethod(menu, "RefreshSlots", 0)),
                ("QoL_Unknown.SaveSaveMenuPatcher.DoSaveCore(string,int)", HasMethod(menu, "DoSaveCore", 2, ps => ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(int))),
                ("QoL_Unknown.SaveSaveMenuPatcher.DoLoadCore(string,int)", HasMethod(menu, "DoLoadCore", 2, ps => ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(int))),
                ("QoL_Unknown.SaveSaveMenuPatcher.SaveFolder", HasMember(menu, "SaveFolder")),
                ("QoL_Unknown.MultiplayerSaveBundle.StageSingleplayerSlotAsHostBundle(3)", HasMethod(bundle, "StageSingleplayerSlotAsHostBundle", 3)),
                ("QoL_Unknown.MultiplayerCompat.TryGetExpectedHostPersistentPlayerId()", HasMethod(compat, "TryGetExpectedHostPersistentPlayerId", 0)),
                ("QoL_Unknown.MultiplayerCompat.TeleportClientsToHostAfterDelay(float)", HasMethod(compat, "TeleportClientsToHostAfterDelay", 1, ps => ps[0].ParameterType == typeof(float))),
                ("QoL_Unknown.MultiplayerCompat.TryTeleportClientsToHost()", HasMethod(compat, "TryTeleportClientsToHost", 0)),
                ("QoL_Unknown.MultiplayerCompat.TryCaptureHostWorldgenState(out string)", HasMethod(compat, "TryCaptureHostWorldgenState", 1, ps => ps[0].IsOut || ps[0].ParameterType.IsByRef)),
                ("QoL_Unknown.TimerMenuPatcher.GetIGT()", HasMethod(timer, "GetIGT", 0)),
                ("QoL_Unknown.TimerMenuPatcher.GetRTA()", HasMethod(timer, "GetRTA", 0)),
                ("QoL_Unknown.ModManagementSettings.CaptureLoadedMods()", HasMethod(mods, "CaptureLoadedMods", 0)),
                ("QoL_Unknown.SeedManager.InputString", HasMember(seed, "InputString")),
                ("QoL_Unknown.SeedManager.CurrentSeed", HasMember(seed, "CurrentSeed")),
                ("QoL_Unknown.SeedManager.SeedFormatVersion", HasMember(seed, "SeedFormatVersion")),
                ("QoL_Unknown.SaveSystemPatcher.LoadedFromMenu", HasMember(savePatcher, "LoadedFromMenu")),
            };

            string[] missingList = required.Where(x => !x.Ok).Select(x => x.Name).ToArray();
            if (missingList.Length > 0)
            {
                missing = string.Join(", ", missingList);
                return false;
            }
            return true;
        }

        internal static bool TryAccept(Assembly qolAssembly, out string label, out bool contractFallback, out string reason)
        {
            label = null;
            contractFallback = false;
            reason = null;

            if (qolAssembly == null)
            {
                reason = "未安装 QoL，多存档适配未启用";
                return false;
            }

            string mvid = qolAssembly.ManifestModule.ModuleVersionId.ToString("D");
            Version version = qolAssembly.GetName().Version;

            if (!VerifyContracts(qolAssembly, out string missing))
            {
                reason = "QoL 反射契约缺失：" + missing;
                return false;
            }

            if (ReviewedQolBuild(mvid))
            {
                label = ReviewedQolName(mvid);
                return true;
            }

            if (version != null && version.Major == 1 && version.Minor == 1)
            {
                label = $"QoL {version} (15/15 契约兼容)";
                contractFallback = true;
                return true;
            }

            reason = $"QoL 构建未核对（{version} · {mvid}），保留原存档逻辑。";
            return false;
        }
    }
}
