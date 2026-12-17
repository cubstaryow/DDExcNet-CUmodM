using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace DDEN.ServerManager.Support
{
    internal static class QolDedicatedHooks
    {
        internal static Func<bool> Active;
        internal static Func<bool> UseSlotLayout;
        internal static Func<string> SaveRoot;
        internal static Func<ulong> OwnerId;
        internal static Action<string, string> WriteDedicatedSlot;
        internal static Action<string> Report;
        private static MethodInfo _refresh;
        [ThreadStatic] private static SaveScope _scope;
        [ThreadStatic] private static int _importDepth;
        private sealed class SaveScope { internal SlotTransaction Slot; }
        internal static void Install(Harmony harmony, Type menu, Type bundle, Type compat)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo Find(Type type, string name) => type.GetMethod(name, flags) ?? throw new MissingMethodException(type.FullName, name);
            _refresh = Find(menu, "RefreshSlots");
            void Patch(MethodInfo method, string prefix, string finalizer = null) => harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(QolDedicatedHooks), prefix),
                finalizer: finalizer == null ? null : new HarmonyMethod(typeof(QolDedicatedHooks), finalizer));
            Patch(Find(menu, "DoSaveCore"), nameof(Save), nameof(Saved));
            Patch(Find(menu, "DoLoadCore"), nameof(Load));
            Patch(Find(bundle, "StageSingleplayerSlotAsHostBundle"), nameof(Import), nameof(Imported));
            Patch(Find(compat, "TryGetExpectedHostPersistentPlayerId"), nameof(ImportIdentity));
            // A dedicated host's dummy body lives outside the map. QoL's delayed
            // regroup must not teleport real players to that body after loading.
            Patch(Find(compat, "TeleportClientsToHostAfterDelay"), nameof(Regroup));
            Patch(Find(compat, "TryTeleportClientsToHost"), nameof(Regroup));
        }
        private static bool Regroup()
        {
            if (!Enabled) return true;
            Report?.Invoke(DDEN.ExAPP.ExText.Get("已跳过 QoL 读档后传送到主机：专服无可游玩主机角色，保留 MP 玩家出生位置。"));
            return false;
        }
        private static bool Enabled => Active?.Invoke() == true;
        private static bool Save(string __0, out SaveScope __state)
        {
            __state = null;
            if (!Enabled) return true;
            if (_scope != null) throw new InvalidOperationException(DDEN.ExAPP.ExText.Get("专服存档正在保存，请稍后重试。"));
            SlotTransaction.SlotName(__0); SlotTransaction.GuardRecovery(SaveRoot());
            __state = new SaveScope { Slot = new SlotTransaction(SaveRoot(), __0) }; _scope = __state;
            WriteDedicatedSlot(__state.Slot.Stage, __0);
            return false; // Dedicated checkpoint path, not QoL's local-player save path.
        }
        private static Exception Saved(Exception __exception, SaveScope __state)
        {
            if (__state == null) return __exception;
            _scope = null;
            try
            {
                if (__exception == null)
                {
                    __state.Slot.Commit();
                    Report?.Invoke(DDEN.ExAPP.ExText.Get("专服 QoL 槽位保存完成，旧槽位已保留在 dden-slot-history。"));
                    try { _refresh.Invoke(null, null); }
                    catch (Exception error) { Report?.Invoke(DDEN.ExAPP.ExText.Get("保存已完成，QoL 槽位列表刷新失败：") + error.GetBaseException().Message); }
                }
            }
            catch (Exception error) { return __exception ?? error; }
            return __exception;
        }
        private static void Load(string __0)
        {
            if (!Enabled) return;
            SlotTransaction.SlotName(__0); string root = SaveRoot(); SlotTransaction.GuardRecovery(root);
            string file = Path.Combine(root, __0), meta = file + ".meta";
            SlotTransaction.CheckPath(file); SlotTransaction.CheckPath(meta);
            if (!File.Exists(file)) return; // QoL's original empty-slot message.
            string kind = File.Exists(meta) ? (string)JObject.Parse(File.ReadAllText(meta))["SaveKind"] : null;
            if (kind == "MultiplayerClientInventory") throw new IOException(DDEN.ExAPP.ExText.Get("客机背包快照不能作为专服世界存档加载。"));
            if (kind == "MultiplayerHostBundle")
            {
                string bundle = Path.Combine(root, Path.GetFileNameWithoutExtension(__0) + ".mp");
                SlotTransaction.CheckPath(bundle);
                if (!File.Exists(Path.Combine(bundle, "save.sv")) || !SlotTransaction.HasBundleHeader(bundle))
                    throw new IOException(DDEN.ExAPP.ExText.Get("多人存档缺少同名 .mp 目录或必要文件，请完整导入该槽位。"));
                SlotTransaction.CheckTree(bundle);
            }
            else if (kind == null || kind == "" || kind == "Singleplayer") RequireOwner();
            else throw new IOException(DDEN.ExAPP.ExText.Get("无法识别此存档类型，未修改专服存档。"));
        }
        private static ulong RequireOwner()
        {
            ulong id = OwnerId();
            if (id == 0) throw new IOException(DDEN.ExAPP.ExText.Get("请先由游玩端连接 Steam 转接，或在专服修复配置中指定 OwnerSteamId，再导入单机档。"));
            return id;
        }
        private static void Import(out bool __state)
        {
            __state = false;
            if (!Enabled) return;
            RequireOwner(); _importDepth++; __state = true;
        }
        private static Exception Imported(Exception __exception, bool __state)
        { if (__state) _importDepth--; return __exception; }
        private static bool ImportIdentity(ref string __result)
        {
            if (_importDepth == 0) return true;
            string owner = RequireOwner().ToString(System.Globalization.CultureInfo.InvariantCulture);
            __result = UseSlotLayout?.Invoke() == true ? owner : "STEAM_" + owner;
            return false;
        }
    }
}
