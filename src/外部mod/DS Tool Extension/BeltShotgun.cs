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
                // 客机：请求主机执行。请求没发出去也不能放行原版——CanCombine 补丁已放行，
                // 放回去会让枪与子弹带走通用“耐久合并”分支；无论成败都吞掉本次拖拽。
                Item beltItem = BeltShotgunRules.IsBelt(it1) ? it1 : it2;
                Item gunItem = beltItem == it1 ? it2 : it1;
                if (!BeltShotgunNetwork.RequestLoad(beltItem, gunItem) && Plugin.IsDebug)
                    Plugin.LogInfo("[DS Tool Extension] belt-loadgun request not sent (invalid or unreachable pair).");
                return false;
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
            return gun != null && gun.ammoType == GunScript.AmmoType.Shotgun
                && gun.feedType == GunScript.FeedType.Direct;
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
                if (rounds.Count == 0) break;
                // 与 GunScript.LoadMag 的可装条件一致：弹匣未满，或已上膛且膛内为空时还能先装一发进膛。
                bool canChamber = gun.racked && gun.roundInChamber == GunScript.RoundInChamber.None;
                if (gun.roundsInMag >= gun.magCapacity && !canChamber) break;

                Item round = rounds[i];
                if (round == null) continue;
                AmmoScript ammo = round.GetComponent<AmmoScript>();
                if (ammo == null || ammo.ammoType != gun.ammoType) continue;
                if (ammo.itemType != AmmoScript.AmmoItemType.Round) continue;

                int beforeRounds = gun.roundsInMag;
                GunScript.RoundInChamber beforeChamber = gun.roundInChamber;
                belt.UnloadItem(round);          // 先从带子取出，避免销毁后容器残留
                gun.LoadMag(ammo);               // 内部会 Destroy 该子弹并播枪的装填音效
                // LoadMag 的 Destroy 延迟到帧末，用弹匣/膛室状态是否变化判断是否真的装入；
                // 没装入的放回带子，不能让它白白掉到地上还算进 loaded。
                if (gun.roundsInMag > beforeRounds || gun.roundInChamber != beforeChamber)
                {
                    loaded++;
                    continue;
                }

                try
                {
                    round.transform.position = belt.transform.position;
                    belt.LoadItem(round);
                }
                catch { }
            }

            if (loaded > 0 && Plugin.DebugLog != null && Plugin.DebugLog.Value)
                Plugin.LogInfo("[DS Tool Extension] belt loaded " + loaded + " shell(s) into shotgun.");
        }

    }
}