// SPDX-License-Identifier: MPL-2.0
using CUCharacterLib;
using CUCoreLib.Helpers;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace WhiteDragon;

internal sealed class Dragon : CharacterBodyAbility
{
    internal const string Timer = "flameReadyAt";
    private const string Fuel = "dragonBreath", TierKey = "flameTier";
    private float pending, elapsed;
    private int ceiling;
    private float ceilingXp;
    private float sickness, weight;

    internal static void Register(int baseSeconds)
    {
        CharacterStates.Declare(Plugin.Id, Timer);
        CharacterStates.Declare(Plugin.Id, Fuel);
        CharacterStates.Declare(Plugin.Id, TierKey);
        CharacterAuthority.RegisterHandler(Plugin.Id, "summon", Summon);
        // The library takes a fixed duration per row. Only show the tier used at cast time.
        for (int i = 0; i <= Growth.Tier(Growth.MaxInt); ++i)
        {
            int tier = i;
            CharacterSkills.RegisterCooldownBar(Plugin.Id, "summon" + tier, Growth.Cooldown(baseSeconds, tier),
                Remaining, DragonText.FlameName, body => ((int?)CharacterStates.Get(body, TierKey) ?? 0) == tier);
        }
    }

    internal static float Reserve(Body body) =>
        Growth.Reserve((float?)CharacterStates.Get(body, Fuel) ?? Growth.Capacity);

    internal static int Intelligence(Body body) =>
        body && CharacterRuntime.Is(body, Plugin.Id) ? body.skills?.INT ?? 0 : 0;

    public override void OnIntake(Body body, CharacterIntake intake)
    {
        if (intake.IsDrink || intake.FoodType != 1 || !(intake.Nutrition > 0)) return;
        float amount = Growth.Meat(intake.Nutrition);
        CharacterStates.Set(body, Fuel, Growth.Reserve(Reserve(body) + amount));
        body.happiness += amount * .15f;
    }

    private float originalSleepSpeed;

    public override void OnAttached(Body body)
    {
        originalSleepSpeed = body.sleepCycleSpeed;
        OnStateRestored(body);
    }

    public override void OnDetached(Body body)
    {
        if (body && body.sleepCycleSpeed == 1f) body.sleepCycleSpeed = originalSleepSpeed;
    }

    public override void OnStateRestored(Body body)
    {
        // Keep Milky's rough-ground protection and the world's sleep speed setting.
        body.sleepCycleSpeed = 1f;
        pending = elapsed = 0;
        ceiling = Mathf.Max(Growth.MaxInt, body.skills?.INT ?? 0);
        ceilingXp = Mathf.Max(Skills.GetExperienceForLevel(ceiling), body.skills?.expINT ?? 0f);
        sickness = body.sicknessAmount;
        weight = body.weightOffset;
        body.dirtyness = 0;
    }

    public override void BeforeBodyUpdate(Body body, CharacterUpdateContext context) => Regulate(body, context);
    public override void AfterBodyUpdate(Body body, CharacterUpdateContext context)
    {
        Regulate(body, context);
        if (!context.IsAuthority || context.DeltaTime <= 0) return;
        // Accumulate simulation time locally; publish at most one regeneration update per second.
        elapsed += context.DeltaTime;
        pending += Growth.Regen(context.DeltaTime, body.sleeping);
        if (elapsed < 1f) return;
        float current = Reserve(body);
        if (current < Growth.Capacity)
            CharacterStates.Set(body, Fuel, Growth.Reserve(current + pending));
        pending = elapsed = 0;
    }

    private void Regulate(Body body, CharacterUpdateContext context)
    {
        body.dirtyness = 0;
        // Preserve old characters above the new cap, including their existing level.
        var skills = body.skills;
        if (skills != null && skills.INT >= ceiling)
        {
            if (skills.INT > ceiling)
            {
                skills.INT = ceiling;
                skills.UpdateExpBoundaries();
            }
            skills.expINT = Mathf.Min(skills.expINT, ceilingXp);
        }
        if (!context.IsAuthority) return;
        // Keep decreases and changes back toward normal weight at full speed.
        sickness = body.sicknessAmount = Stomach.Sickness(sickness, body.sicknessAmount);
        weight = body.weightOffset = Stomach.Weight(weight, body.weightOffset);
    }

    public override void TickLocal(Body body, float deltaTime)
    {
        if (deltaTime > 0 && !PauseHandler.paused && body.conscious &&
            !(ConsoleScript.instance && ConsoleScript.instance.active) && Plugin.Key.Value.IsDown() &&
            CharacterRuntime.TryGetInstanceId(body, out var instance))
            CharacterAuthority.Request(Plugin.Id, "summon", new JObject { ["instance"] = instance }, reply =>
            {
                if ((string)reply?["reason"] == "breath" && PlayerCamera.main)
                    PlayerCamera.main.DoAlert(DragonText.Exhausted.Resolve());
            });
    }

    private static float RunTime => SaveSystem.savedRunTime + WorldGeneration.world.realTimeElapsed;

    internal static float Remaining(Body body)
    {
        if (!WorldGeneration.world) return 0f;
        float readyAt = (float?)CharacterStates.Get(body, Timer) ?? 0f;
        return Mathf.Max(0f, readyAt - RunTime);
    }

    internal static JObject Summon(Body body, JObject request)
    {
        if (!body.alive || !body.conscious || body.sleeping || !WorldGeneration.world ||
            !CharacterRuntime.IsBodySyncReady(body) || !CharacterRuntime.TryGetInstanceId(body, out var instance) ||
            (string)request?["instance"] != instance) return CharacterAuthority.Fail("inactive");
        if (Remaining(body) > 0f) return CharacterAuthority.Fail("cooldown");
        float available = Reserve(body);
        if (available < Growth.Cost) return CharacterAuthority.Fail("breath");
        int tier = Growth.Tier(Intelligence(body));
        var obj = CustomInstantiate.InstantiateReturn(Flame.Id, body.transform.position, Quaternion.identity, 1f);
        if (!obj || !obj.TryGetComponent<Item>(out var item)) return CharacterAuthority.Fail("spawn");
        CharacterStates.Set(body, TierKey, tier);
        CharacterStates.Set(body, Timer, RunTime + Growth.Cooldown(Plugin.Cooldown.Value, tier));
        CharacterStates.Set(body, Fuel, available - Growth.Cost);
        int hand = body.handSlot == 1 ? 1 : 0;
        body.PickUpItem(item, hand);
        if (!body.HoldingItem(item)) body.PickUpItem(item, 1 - hand);
        return CharacterAuthority.Ok();
    }
}

[HarmonyPatch(typeof(Body), nameof(Body.Eat), typeof(float), typeof(float), typeof(int))]
internal static class Diet
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(Body __instance, ref float hungerAmount, ref int foodType)
    {
        if (!CharacterRuntime.Is(__instance, Plugin.Id)) return;
        // Let the library record the original food type first. For this Eat call only,
        // bypass Milky's half nutrition and extra sickness without changing charType.
        if (foodType == 1)
            foodType = 0;
        else if (hungerAmount > 0)
            hungerAmount *= .6f;
    }
}

[HarmonyPatch(typeof(Body), nameof(Body.Attack))]
internal static class WeakMelee
{
    // The game scales AttackInfo in place. Never write the racial penalty into a shared tool.
    private static readonly System.Reflection.MethodInfo Clone = AccessTools.Method(typeof(object), "MemberwiseClone");

    private static void Prefix(Body __instance, ref AttackInfo atk)
    {
        if (atk == null || !atk.physicalSwing || !CharacterRuntime.Is(__instance, Plugin.Id)) return;
        atk = (AttackInfo)Clone.Invoke(atk, null);
        atk.damage *= .75f;
        atk.structuralDamage *= .75f;
    }
}
