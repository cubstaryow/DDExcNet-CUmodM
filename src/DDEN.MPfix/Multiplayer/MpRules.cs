using System;
using DDEN.Shared;

namespace DDEN.MPfix
{
    internal static class MpRules
    {
        /// <summary>主机的“无芯片”裁决源：世界中看世界，主菜单看 runSettings。</summary>
        public static bool HostUnchipped()
        {
            WorldGeneration world = WorldGeneration.world;
            if (world != null && world.worldExists)
            {
                return world.unchippedMode;
            }
            return RunSettingUnchipped();
        }

        public static bool RunSettingUnchipped()
        {
            try
            {
                var dict = WorldGeneration.runSettings;
                if (dict != null && dict.TryGetValue("unchipped", out object v) && v is bool b) return b;

                if (!Mp.TogetherReady) return false;
                Type mpWorld = Reflect.Type("Together.WorldMP");
                if (mpWorld != null)
                {
                    object settings = Reflect.GetStatic(mpWorld, "runSettings");
                    if (settings is System.Collections.Generic.IDictionary<string, object> d
                        && d.TryGetValue("unchipped", out object v2) && v2 is bool b2)
                    {
                        return b2;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Debug("MpRules.RunSettingUnchipped: " + ex.Message);
            }
            return false;
        }

        /// <summary>Together 的规则里是否允许每个玩家各自决定芯片状态。</summary>
        public static bool UnchippedIsIndividual
        {
            get
            {
                if (!Mp.TogetherReady) return false;
                object rules = Reflect.GetStatic(Reflect.Type("Together.Multiplayer"), "rules");
                if (rules == null) return false;
                object v = Reflect.GetInstance(rules, "UnchippedIsIndividual");
                return v is bool b && b;
            }
            set
            {
                if (!Mp.TogetherReady) return;
                Type mp = Reflect.Type("Together.Multiplayer");
                if (mp == null) return;
                Reflect.MutateStructMember(mp.FullName, "rules", boxed =>
                {
                    Reflect.TrySetInstance(boxed, "UnchippedIsIndividual", value);
                });
            }
        }

        public static string PeerName()
        {
            try
            {
                if (!Mp.TogetherReady) return null;
                object local = Reflect.GetStatic(Reflect.Type("Together.ScavPlayer"), "LocalPlayer");
                object name = Reflect.GetInstance(local, "playerName");
                return name as string;
            }
            catch
            {
                return null;
            }
        }
    }
}
