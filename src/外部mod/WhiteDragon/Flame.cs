// SPDX-License-Identifier: MPL-2.0
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using CUCoreLib.Data;
using CUCharacterLib;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace WhiteDragon;

public sealed class Flame : MonoBehaviour
{
    internal const string Id = "whitedragonfire";
    private static Sprite[] frames;
    private static Sprite icon;
    private static Heater source;
    private static CampfireAnimation fire;
    private Item item;
    private SpriteRenderer visual;
    private Light2D flameLight;
    private InventorySlot grip;
    private bool aiming;

    internal static void Register()
    {
        frames = Resources.LoadAll<Sprite>("Sprites/campfireLoop");
        var camp = Resources.Load<GameObject>("campfire");
        if (camp)
        {
            source = camp.GetComponentInChildren<Heater>(true);
            fire = camp.GetComponentInChildren<CampfireAnimation>(true);
            if (fire && fire.gameObject == camp) fire = null;
            if (frames.Length == 0 && camp.TryGetComponent<SpriteRenderer>(out var renderer) && renderer.sprite)
                frames = new[] { renderer.sprite };
        }
        if (frames.Length == 0)
        {
            Debug.LogError("[WhiteDragon] Missing campfire sprites. Dragonfire disabled.");
            return;
        }
        if (!source) Debug.LogWarning("[WhiteDragon] Missing campfire Heater. Using fallback heat settings.");
        var info = new CustomItemInfo
        {
            fullName = DragonText.FlameName.Resolve(),
            description = DragonText.FlameDescription.Resolve(),
            category = "custom", tags = "cangetwet", weight = .5f,
            SpawnFrequency = 0, untradeable = true, onlyHoldInHands = true,
            decayMinutes = 15f, destroyAtZeroCondition = true, rec = new Recognition(3),
            qualities = new List<CraftingQuality> { new CraftingQuality("heatsource", 20f) },
            usable = true, usableWithLMB = true, autoAttack = true, useAction = Fire
        };
        info.AddSpawnComponent<Flame>();
        DragonShot.Register();
        icon = LoadIcon(frames[0]);
        ItemRegistry.Register(Id, info, icon);
    }

    private static Sprite LoadIcon(Sprite fallback)
    {
        using var stream = typeof(Flame).Assembly.GetManifestResourceStream("WhiteDragon.Dragonfire.png");
        if (stream == null) return fallback;
        using var reader = new BinaryReader(stream);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
        if (!texture.LoadImage(reader.ReadBytes((int)stream.Length)))
        {
            Destroy(texture);
            return fallback;
        }
        texture.filterMode = FilterMode.Trilinear;
        texture.wrapMode = TextureWrapMode.Clamp;
        float height = .6f * fallback.rect.height / fallback.pixelsPerUnit;
        var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(.5f, .5f), texture.height / height);
        sprite.name = Id;
        return sprite;
    }

    private void Start()
    {
        item = GetComponent<Item>();
        visual = GetComponent<SpriteRenderer>();
        OnTransformParentChanged();
        // Inherit the installed game's temperature and contact cooking settings, without
        // the campfire behaviour which forcibly drops both hand slots.
        var heat = gameObject.AddComponent<Heater>();
        heat.maxDistance = source ? source.maxDistance : 5f;
        heat.desiredTemp = source ? source.desiredTemp : 37f;
        heat.tempLerpStrength = source ? source.tempLerpStrength : .05f;
        heat.cooker = !source || source.cooker;
        // Together installs this automatically only for the literal item id "campfire".
        if (CharacterRuntime.IsMultiplayerActive && CharacterRuntime.IsAuthoritative())
        {
            var rewrite = System.Type.GetType("Together.HeaterMultiplayerRewrite, CasualtiesMP");
            if (rewrite != null && !GetComponent(rewrite)) gameObject.AddComponent(rewrite);
        }
        if (fire)
        {
            var glow = Instantiate(fire, transform, false);
            glow.upwardsParentOffset = 0;
            glow.relativePos = Vector3.zero;
            flameLight = glow.GetComponent<Light2D>();
            if (flameLight) flameLight.color = new Color(.36f, .86f, 1f);
            // CampfireAnimation still drives its light even when the orange sprite is hidden.
            if (icon != frames[0] && glow.TryGetComponent<SpriteRenderer>(out var flames))
                flames.enabled = false;
            if (glow.TryGetComponent<Heater>(out var duplicate)) Destroy(duplicate);
        }
    }

    private void OnTransformParentChanged()
    {
        grip = transform.parent ? transform.parent.GetComponent<InventorySlot>() : null;
        if (!aiming) return;
        aiming = false;
        visual.flipX = false;
        if (!transform.parent) transform.rotation = Quaternion.identity;
    }

    private static Vector2 Aim(Body body, Transform flame) =>
        (Vector2)(body.targetLookPos - flame.position);

    private void LateUpdate()
    {
        // Match the native flicker without compounding intensity across frames.
        if (flameLight) flameLight.intensity = 1.15f * Growth.Light(HolderLevel(item)) *
            (1f + Mathf.PerlinNoise1D(Time.time * 5f));
        // Aim after the arm animation has moved the hand. The dragon artwork faces left.
        var body = grip && grip.isHand ? grip.body : null;
        bool active = body && body.GetItem(body.handSlot) == item && !body.forceNoMovement;
        var direction = active ? Aim(body, transform) : Vector2.zero;
        if (direction.sqrMagnitude < .001f)
        {
            if (aiming)
            {
                transform.localEulerAngles = Vector3.forward * item.Stats.slotRotation;
                visual.flipX = false;
                aiming = false;
            }
            return;
        }
        aiming = true;
        visual.flipX = true;
        var forward = body.isRight ? Vector2.right : Vector2.left;
        transform.eulerAngles = Vector3.forward * Vector2.SignedAngle(forward, direction);
    }

    internal static int HolderLevel(Item held)
    {
        var parent = held.transform.parent;
        return parent && parent.TryGetComponent<InventorySlot>(out var slot) && slot.isHand
            ? Dragon.Intelligence(slot.body) : 0;
    }

    private static void Fire(Body body, Item held)
    {
        // Together forwards ordinary item use to the host and relays it to other peers.
        if (!CharacterRuntime.IsAuthoritative() || !body.alive || !body.conscious || body.attackCooldown > 0 ||
            !body.HoldingItem(body.handSlot) || body.GetItem(body.handSlot) != held) return;
        float cost = Growth.Shot(Dragon.Intelligence(body));
        if (held.condition < cost) return;
        Vector2 origin = held.transform.position;
        Vector2 direction = Aim(body, held.transform);
        if (direction.sqrMagnitude < .001f) return;
        body.attackCooldown = .45f;
        held.SetCondition(Mathf.Max(0f, held.condition - cost));
        new DragonShot
        {
            pos = origin, dir = direction.normalized, ignoreTrans = held.transform,
            ignoreBody = true, doTinnitus = false,
            animalDamage = 120f, structureDamage = 120f
        }.Shoot();
    }
}

[HarmonyPatch]
internal static class WetFlame
{
    // Use the same wet factor in simulation and the inventory's time estimate.
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(Item), nameof(Item.HandleDecay));
        yield return AccessTools.Method(typeof(Item), nameof(Item.TimeUntilDecayed));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var code in instructions)
        {
            yield return code;
            if (code.opcode != OpCodes.Ldfld || !Equals(code.operand, AccessTools.Field(typeof(Item), nameof(Item.decayMultiplier)))) continue;
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(WetFlame), nameof(Factor)));
        }
    }

    private static float Factor(float vanilla, Item item)
    {
        if (item.id != Flame.Id) return vanilla;
        // The game subsequently applies its own 6x wet multiplier.
        return vanilla * Growth.Decay(Flame.HolderLevel(item)) * (item.isWet ? 10f / 6f : 1f);
    }
}

// HandleVisuals computes gunangle for every held item. The gun tag itself requires a GunScript.
[HarmonyPatch(typeof(Body), "HandleVisuals")]
internal static class FlameGrip
{
    private static void Postfix(Body __instance)
    {
        var held = __instance.GetItem(__instance.handSlot);
        if (held && held.id == Flame.Id)
            __instance.armsAnimator.SetBool("gun", true);
    }
}
