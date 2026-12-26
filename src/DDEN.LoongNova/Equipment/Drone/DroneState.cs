using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    public enum DroneMode
    {
        Pickup = 0,
        Sentry = 1,
        Hover = 2,
        Off = 3,
        Light = 4
    }

    public sealed class DroneModuleContext
    {
        public Item Device { get; }
        public Body Owner { get; }
        public Vector2 DronePosition { get; }
        public DroneMode Mode { get; }
        public bool HasPower { get; }
        public float DeltaTime { get; }

        public DroneModuleContext(
            Item device,
            Body owner,
            Vector2 dronePosition,
            DroneMode mode,
            bool hasPower,
            float deltaTime)
        {
            Device = device;
            Owner = owner;
            DronePosition = dronePosition;
            Mode = mode;
            HasPower = hasPower;
            DeltaTime = deltaTime;
        }
    }

    public interface IDroneCombatModule
    {
        bool IsEnabled { get; }
        void Tick(DroneModuleContext context);
    }

    public interface IDroneTrapDisarmModule
    {
        bool IsEnabled { get; }
        void Tick(DroneModuleContext context);
    }

    public static class DroneCatalog
    {
        public const string Id = "dden.loongnova.utility-drone";
        public const string WearLimb = "DownArmF";
        public const string WearSlotId = "armdrone";
        public const float PickupRadius = 10f;
        public const float MaxTetherRadius = 46f;
        public const float Capacity = 18f;
        public const float MaxWeightPerItem = 8f;
        public const float PoweredEncumbranceMult = 0f;
        public const float UnpoweredEncumbranceMult = 0.5f;
        public const float DropIgnoreSeconds = 5f;
        public const float MaxPickupItemSpeed = 6f;
        public const double IdleDrainPerSecond = 0.2;
        public const double WorkDrainPerSecond = 0.5;
        public const double HoverDrainPerSecond = 0.1;
        public const double SentryDrainPerSecond = 0.4;
        public const double LightDrainPerSecond = 0.2;
        public const float SentryRadius = 10f;
        public const float SentryPursuitTriggerRadius = 15f;
        public const float SentryScanRadius = 20f;
        public const float SentryEngageDistance = 5.5f;
        public const float LightFollowRadius = 36f;
        public const float DefaultLightIntensity = 0.85f;
        public const float DefaultLightInnerRadius = 3.0f;
        public const float DefaultLightOuterRadius = 14.25f;
        public const float DefaultLightFalloff = 0.55f;
        public const float BoostLightIntensity = 1.3f;
        public const float BoostLightInnerRadius = 4.8f;
        public const float BoostLightOuterRadius = 21.0f;
        public const float BoostLightFalloff = 0.42f;
        public const float SentryDamage = 100f;
        public const float SentryAttackSpeed = 0.5f;
        public const float SentryCooldownSeconds = 1f / SentryAttackSpeed;
        public const float FlightSpeed = 27f;
        public const float RecallSpeed = 36f;
        public const float RecallArriveDistance = 0.45f;
        public const float RecallTimeoutSeconds = 1.5f;
        public const float WorldSize = 1.25f;
        public const float DockedScale = 0.6f;
        public const float DockedOffsetY = 0.25f;
        public const float PickupDistance = 0.85f;
        public const float HoverOffsetX = 1.65f;
        public const float HoverOffsetY = 1.35f;

        public static float EncumbranceMultiplier(bool powered) =>
            powered ? PoweredEncumbranceMult : UnpoweredEncumbranceMult;
    }

    public static class DroneFlightMotion
    {
        public const float MaxFlightSpeed = 39f;
        public const float MaxRecallSpeed = 42f;

        public static float DesiredSpeed(float distance, bool isWorking, bool isRecalling)
        {
            if (distance <= 0.01f) return 0f;

            if (isRecalling)
            {
                float r = distance < 0.8f
                    ? 4.0f + (distance / 0.8f) * 6.0f
                    : 10.0f + Math.Min(distance - 0.8f, 16f) * 2.0f;
                return Math.Min(r, MaxRecallSpeed);
            }

            float speed;
            if (distance < 0.35f)
                speed = (distance / 0.35f) * 2.4f;
            else if (distance < 2.5f)
                speed = 2.4f + ((distance - 0.35f) / 2.15f) * 7.6f;
            else if (distance < 7.0f)
                speed = 10.0f + ((distance - 2.5f) / 4.5f) * 14.0f;
            else
                speed = 24.0f + Math.Min(distance - 7.0f, 12f) * 1.25f;

            if (isWorking)
            {
                float boosted = speed * 1.25f;
                speed = distance > 0.3f ? Math.Max(boosted, 6.0f) : boosted;
            }

            return Math.Min(speed, MaxFlightSpeed);
        }

        public static Vector2 StepVelocity(
            Vector2 currentVelocity,
            Vector2 currentPos,
            Vector2 targetPos,
            float totalRemainingDistance,
            float dt,
            bool isWorking,
            bool isRecalling)
        {
            float dx = targetPos.x - currentPos.x;
            float dy = targetPos.y - currentPos.y;
            float stepDist = (float)Math.Sqrt(dx * dx + dy * dy);
            float effectiveDist = Math.Max(stepDist, totalRemainingDistance);

            float dirX = stepDist > 0.0001f ? dx / stepDist : 0f;
            float dirY = stepDist > 0.0001f ? dy / stepDist : 0f;
            float targetSpeed = DesiredSpeed(effectiveDist, isWorking, isRecalling);

            float targetVx = dirX * targetSpeed;
            float targetVy = dirY * targetSpeed;
            float responsiveness = isRecalling ? 16.0f : (isWorking ? 17.0f : 10.0f);
            float blend = dt > 0f ? (float)(1.0 - Math.Exp(-responsiveness * dt)) : 0f;

            return new Vector2(
                currentVelocity.x + (targetVx - currentVelocity.x) * blend,
                currentVelocity.y + (targetVy - currentVelocity.y) * blend);
        }

        public static float BankAngleDegrees(float velocityX)
        {
            float angle = -velocityX * 1.15f;
            if (angle > 15f) return 15f;
            if (angle < -15f) return -15f;
            return angle;
        }
    }

    public enum DroneVisualPhase
    {
        Docked = 0,
        Active = 1,
        Recalling = 2
    }

    public static class DroneVisualRules
    {
        public static DroneVisualPhase NextPhase(
            DroneVisualPhase current,
            bool isWorn,
            bool isActive,
            bool arrivedAtOwner,
            bool recallTimedOut)
        {
            if (!isWorn) return DroneVisualPhase.Docked;
            if (isActive) return DroneVisualPhase.Active;
            if (current == DroneVisualPhase.Docked) return DroneVisualPhase.Docked;
            if (current == DroneVisualPhase.Active) return DroneVisualPhase.Recalling;
            return (arrivedAtOwner || recallTimedOut) ? DroneVisualPhase.Docked : DroneVisualPhase.Recalling;
        }

        public static bool ShowDockedOnArm(bool isWorn, DroneVisualPhase phase) =>
            isWorn && phase == DroneVisualPhase.Docked;
    }

    public sealed class DronePowerState
    {
        private static readonly DroneMode[] ModeCycle =
        {
            DroneMode.Hover,
            DroneMode.Pickup,
            DroneMode.Sentry,
            DroneMode.Light,
            DroneMode.Off
        };

        public bool Loaded { get; private set; }
        public double Energy { get; private set; }
        public bool Favourite { get; private set; }
        public DroneMode Mode { get; private set; } = DroneMode.Hover;
        public int Revision { get; private set; }

        public bool HasPower => Loaded && Energy > 0.05;
        public bool IsDeployedActive => Mode != DroneMode.Off && HasPower;
        public bool IsPickupActive => Mode == DroneMode.Pickup && HasPower;
        public bool IsSentryActive => Mode == DroneMode.Sentry && HasPower;
        public bool IsLightActive => Mode == DroneMode.Light && HasPower;

        public static int CycleIndex(DroneMode mode)
        {
            for (int i = 0; i < ModeCycle.Length; i++)
            {
                if (ModeCycle[i] == mode)
                    return i;
            }
            return 0;
        }

        public void SetEnergy(bool loaded, float energy, bool favourite = false)
        {
            double clamped = loaded ? Math.Max(0.0, Math.Min(EnergyState.Capacity, energy)) : 0.0;
            if (Loaded == loaded && Math.Abs(Energy - clamped) < 0.001 && Favourite == favourite)
                return;
            Loaded = loaded;
            Energy = clamped;
            Favourite = loaded && favourite;
            Revision++;
        }

        public void SetMode(DroneMode mode)
        {
            int val = (int)mode;
            DroneMode normalized = (val >= 0 && val <= 4) ? mode : DroneMode.Hover;
            if (Mode == normalized) return;
            Mode = normalized;
            Revision++;
        }

        public DroneMode CycleMode()
        {
            int idx = CycleIndex(Mode);
            DroneMode next = ModeCycle[(idx + 1) % ModeCycle.Length];
            SetMode(next);
            return next;
        }

        public double DrainRate(bool isWorking)
        {
            switch (Mode)
            {
                case DroneMode.Pickup:
                    return isWorking ? DroneCatalog.WorkDrainPerSecond : DroneCatalog.IdleDrainPerSecond;
                case DroneMode.Sentry:
                    return DroneCatalog.SentryDrainPerSecond;
                case DroneMode.Light:
                    return DroneCatalog.LightDrainPerSecond;
                case DroneMode.Hover:
                    return DroneCatalog.HoverDrainPerSecond;
                default:
                    return 0.0;
            }
        }

        public bool Drain(double amount)
        {
            if (!HasPower || amount <= 0.0) return false;
            double next = Math.Max(0.0, Energy - amount);
            if (Math.Abs(next - Energy) < 0.0001) return false;
            Energy = next;
            Revision++;
            return true;
        }

        public JObject Capture()
        {
            return new JObject
            {
                ["loaded"] = Loaded,
                ["energy"] = Math.Round(Energy, 3),
                ["fav"] = Favourite,
                ["mode"] = (int)Mode,
                ["rev"] = Revision
            };
        }

        public bool Restore(JToken token)
        {
            if (!(token is JObject obj)) return false;
            bool loaded = obj.Value<bool?>("loaded") ?? false;
            double energy = obj.Value<double?>("energy") ?? 0.0;
            bool fav = obj.Value<bool?>("fav") ?? false;
            int modeVal = obj.Value<int?>("mode") ?? (int)DroneMode.Hover;
            int rev = obj.Value<int?>("rev") ?? (Revision + 1);
            Loaded = loaded;
            Energy = loaded ? Math.Max(0.0, Math.Min(EnergyState.Capacity, energy)) : 0.0;
            Favourite = loaded && fav;
            Mode = (modeVal >= 0 && modeVal <= 4) ? (DroneMode)modeVal : DroneMode.Hover;
            Revision = rev;
            return true;
        }
    }

    public static class DroneScrapMerger
    {
        public static bool IsAutoMergeScrap(string itemId) =>
            itemId == "scrapmetal" || itemId == "woodscraps";

        public static float ComputeTransfer(float existingCondition, float incomingCondition)
        {
            if (existingCondition <= 0f || incomingCondition <= 0f || existingCondition >= 0.999f)
                return 0f;
            return Math.Max(0f, Math.Min(1f - existingCondition, incomingCondition));
        }
    }

    public static class DroneSentryRules
    {
        public static bool IsInRange(float ownerDist, float droneDist) =>
            ownerDist <= DroneCatalog.SentryRadius || droneDist <= DroneCatalog.SentryRadius;

        public static bool CanScan(float ownerDist) =>
            ownerDist <= DroneCatalog.SentryScanRadius;

        public static bool CanTriggerPursuit(float ownerDist, float droneDist, bool inSight) =>
            inSight && (ownerDist <= DroneCatalog.SentryPursuitTriggerRadius || droneDist <= DroneCatalog.SentryPursuitTriggerRadius);

        public static bool CanContinuePursuit(float ownerDist) =>
            ownerDist <= DroneCatalog.SentryScanRadius;

        public static Vector2 ComputeLightTarget(Vector2 ownerPos, Vector2 pointerPos, float maxRadius)
        {
            if (float.IsNaN(pointerPos.x) || float.IsInfinity(pointerPos.x) ||
                float.IsNaN(pointerPos.y) || float.IsInfinity(pointerPos.y) ||
                maxRadius <= 0f)
                return ownerPos;

            float dx = pointerPos.x - ownerPos.x;
            float dy = pointerPos.y - ownerPos.y;
            float distSq = dx * dx + dy * dy;
            if (float.IsNaN(distSq) || float.IsInfinity(distSq))
                return ownerPos;

            if (distSq <= maxRadius * maxRadius)
                return pointerPos;

            float dist = (float)Math.Sqrt(distSq);
            if (dist <= 0.0001f) return ownerPos;
            float scale = maxRadius / dist;
            return new Vector2(ownerPos.x + dx * scale, ownerPos.y + dy * scale);
        }
    }

    public static class DronePickupRules
    {
        public static bool IsEligibleCandidate(
            bool isValid,
            bool isEquippedOrHeld,
            bool isInContainer,
            bool isNonEmptyContainer,
            bool hasNoAutoPickupTag,
            bool isWithinPickupRadius,
            float itemSpeed,
            bool isInDropCooldown,
            bool canContainerHold)
        {
            if (!isValid || isEquippedOrHeld || isInContainer || isNonEmptyContainer || hasNoAutoPickupTag)
                return false;
            if (!isWithinPickupRadius || isInDropCooldown || !canContainerHold)
                return false;
            if (itemSpeed > DroneCatalog.MaxPickupItemSpeed)
                return false;
            return true;
        }

        public static bool ShouldIgnoreForDrop(double nowSeconds, double droppedUntilSeconds)
        {
            return nowSeconds < droppedUntilSeconds;
        }
    }
}
