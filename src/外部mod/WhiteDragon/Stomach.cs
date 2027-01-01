// SPDX-License-Identifier: MPL-2.0
using System;

namespace WhiteDragon;

internal static class Stomach
{
    internal static float Sickness(float previous, float next) =>
        next > previous ? (previous + next) * .5f : next;

    internal static float Weight(float previous, float next)
    {
        // If a meal crosses the normal weight, damp only the overshoot.
        float baseline = next * previous < 0 ? 0 : previous;
        return Math.Abs(next) > Math.Abs(baseline) ? (next + baseline) * .5f : next;
    }
}
