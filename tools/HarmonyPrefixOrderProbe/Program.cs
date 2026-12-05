using System;
using HarmonyLib;

// 实验：同一个方法上挂两个 prefix，高优先级那个 return false（跳过原方法）后，
// 低优先级 prefix 是否仍会执行。这决定我们与 Together 自带 FixLiquidWalk 是否双写。
internal static class Program
{
    internal static class Target
    {
        internal static int Adds;
        internal static int Result;
        internal static int Add(int amount)
        {
            Adds++;              // 原方法体「加一次」
            Result = amount;
            return amount;
        }
    }

    [HarmonyPatch(typeof(Target), nameof(Target.Add))]
    private static class HighPrefix
    {
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool Prefix(int amount, ref int __result)
        {
            Console.WriteLine("high prefix ran");
            Target.Adds++;       // 高优先级自己「加一次」
            __result = amount;
            return false;        // 跳过原方法
        }
    }

    [HarmonyPatch(typeof(Target), nameof(Target.Add))]
    private static class LowPrefix
    {
        [HarmonyPrefix, HarmonyPriority(Priority.Normal)]
        private static bool Prefix(int amount, ref int __result)
        {
            Console.WriteLine("low prefix ran");
            Target.Adds++;       // 低优先级也「加一次」
            __result = amount;
            return false;
        }
    }

    private static int Main()
    {
        var harmony = new Harmony("probe.prefix.order");
        harmony.PatchAll(typeof(HighPrefix));
        harmony.PatchAll(typeof(LowPrefix));
        Target.Add(100);
        Console.WriteLine($"adds={Target.Adds} (1 = 只有高优先级生效, 2 = 双写)");
        return 0;
    }
}
