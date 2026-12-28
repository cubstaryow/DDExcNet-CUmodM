// SPDX-License-Identifier: MPL-2.0
using System;

namespace WhiteDragon;

internal static class Growth
{
    internal const int MaxInt = 22;
    internal const float Capacity = 100f, Cost = 30f;

    internal static int Tier(int intelligence) => Math.Max(0, Math.Min(MaxInt, intelligence) - 19);
    internal static float Cooldown(float seconds, int tier) => seconds * (10 - tier) / 10f;
    internal static float Decay(int intelligence) => intelligence >= 12 ? .9f : 1f;
    internal static float Shot(int intelligence) => intelligence >= 15 ? .009f : .01f;
    internal static float Light(int intelligence) => intelligence >= 18 ? 1.15f : 1f;
    internal static float Regen(float seconds, bool asleep) => seconds * (asleep ? .3f : .1f);
    internal static float Meat(float nutrition) => Math.Min(15f, Math.Max(0f, nutrition));
    internal static float Cocoa(float penalty) => Math.Max(0f, penalty) * .1f;
    internal static float Reserve(float amount) => float.IsNaN(amount) ? 0 : Math.Min(Capacity, Math.Max(0, amount));
}
