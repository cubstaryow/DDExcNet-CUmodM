using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// Magazine Merge 兼容：把自动装填子弹带拖到霰弹枪上，一次性把带内 12 号霰弹压进枪。
    /// 单机/主机直接执行；客机不处理（由主机结果同步）。
    /// </summary>
    [HarmonyPatch(typeof(Body), nameof(Body.CanCombine))]
    internal static class BeltShotgunCanCombinePatch
    {
        private static bool Prefix(Item it1, Item it2, ref bool __result)
        {
            if (!Plugin.IsOn || !BeltShotgunRules.IsPair(it1, it2)) return true;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.CombineItems))]
    internal static class BeltShotgunCombinePatch
    {
        // 优先级低于 Magazine Merge 的 int.MaxValue，但高于 Together 的默认值，避免它把组合判成普通合并。
        [HarmonyPriority(800)]
        private static bool Prefix(Body __instance, Item it1, Item it2)
        {
            if (!BeltShotgunRules.IsPair(it1, it2)) return true;
            if (!Plugin.IsOn) return true;

            if (DsLootRules.IsRemoteClient())
            {
                // 客机：请求主机执行，成功则吞掉本次拖拽，避免原版把两件物品做耐久合并。
                Item beltItem = BeltShotgunRules.IsBelt(it1) ? it1 : it2;
                Item gunItem = beltItem == it1 ? it2 : it1;
                return !BeltShotgunNetwork.RequestLoad(beltItem, gunItem);
            }

            BeltShotgunRules.LoadFromBelt(it1, it2);
            return false;
        }
    }

    internal static class BeltShotgunRules
    {
        /// <summary>返回 true 表示「我们的子弹带」与「霰弹枪」这一对（顺序任意）。</summary>
        internal static bool IsPair(Item it1, Item it2)
        {
            return (IsBelt(it1) && IsShotgun(it2)) || (IsBelt(it2) && IsShotgun(it1));
        }

        internal static bool IsBelt(Item item)
        {
            return item != null && item.id == Plugin.AutoBeltItemId && item.GetComponent<Container>() != null;
        }

        private static bool IsShotgun(Item item)
        {
            if (item == null) return false;
            GunScript gun = item.GetComponent<GunScript>();
            return gun != null && gun.ammoType == GunScript.AmmoType.Shotgun;
        }

        /// <summary>把带内 12 号霰弹逐发压进枪，直到枪满或子弹用尽。</summary>
        internal static void LoadFromBelt(Item it1, Item it2)
        {
            Item beltItem = IsBelt(it1) ? it1 : it2;
            Item gunItem = beltItem == it1 ? it2 : it1;
            if (beltItem == null || gunItem == null) return;

            Container belt = beltItem.GetComponent<Container>();
            GunScript gun = gunItem.GetComponent<GunScript>();
            if (belt == null || gun == null) return;

            // 先收集再处理：LoadMag 会销毁子弹对象，过程中不能继续遍历子物体。
            var rounds = new List<Item>();
            Transform root = belt.transform;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child == null) continue;
                Item round = child.GetComponent<Item>();
                if (round == null || round.id != "12gauge") continue;
                rounds.Add(round);
            }
            if (rounds.Count == 0) return;

            int loaded = 0;
            for (int i = 0; i < rounds.Count; i++)
            {
                if (gun.roundsInMag >= gun.magCapacity) break;
                Item round = rounds[i];
                if (round == null) continue;
                AmmoScript ammo = round.GetComponent<AmmoScript>();
                if (ammo == null || ammo.ammoType != gun.ammoType) continue;
                if (ammo.itemType != AmmoScript.AmmoItemType.Round) continue;

                belt.UnloadItem(round);          // 先从带子取出，避免销毁后容器残留
                gun.LoadMag(ammo);               // 内部会 Destroy 该子弹
                // LoadMag 在枪满/弹药不匹配时可能不消耗子弹；若对象仍存在且还在带内，下一轮会重复处理。
                if (round != null && round.transform.IsChildOf(belt.transform)) continue;
                loaded++;
            }

            if (loaded > 0)
            {
                Sound.Play("gunloadshell", gunItem.transform.position);
                if (Plugin.DebugLog != null && Plugin.DebugLog.Value)
                    Plugin.LogInfo("[DS Tool Extension] belt loaded " + loaded + " shell(s) into shotgun.");
            }
        }
    }
}