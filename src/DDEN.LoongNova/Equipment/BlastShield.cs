using System;
using HarmonyLib;
using UnityEngine;

namespace DDEN.LoongNova
{
    [HarmonyPatch(typeof(Body), "HandleVisuals")]
    internal sealed class BlastShield : MonoBehaviour
    {
        [ThreadStatic] private static Body _striker;
        internal static Body StrikingBody => _striker;
        private Item _item;
        private SpriteRenderer _renderer;
        private SpriteRenderer _back;
        internal readonly ShieldArmPose ArmPose = new ShieldArmPose();
        private void Awake() { _item = GetComponent<Item>(); _renderer = GetComponent<SpriteRenderer>(); }
        private void LateUpdate()
        {
            if (!_item || !_renderer) return;
            var body = GetComponentInParent<Body>();
            int slot = -1;
            if (body && body.slots != null)
                for (int i = 0; i < body.slots.Length; i++)
                    if (body.HoldingItem(i) && body.GetItem(i) == _item) { slot = i; break; }
            var desired = slot < 0 ? Registration.ShieldItemSprite : Guarding(body, slot) ? Registration.ShieldGuardSprite : Registration.ShieldHeldSprite;
            if (_renderer.sprite != desired) _renderer.sprite = desired;
            if (slot < 0) _renderer.flipX = false;
            if (slot < 0 || body.slots[slot].isHand) HideBack();
        }
        internal void AttachBack(Transform torso, SpriteRenderer source, float side)
        {
            if (!source) return;
            // Keep the native item under its inventory slot: Body.GetItem reads that exact child.
            // Only the presentation is directly parented to the actual torso, like worn equipment.
            if (!_back) _back = new GameObject("LoongNova Shield Back").AddComponent<SpriteRenderer>();
            if (_back.transform.parent != torso) _back.transform.SetParent(torso, false);
            var scale = torso.lossyScale;
            float sx = Mathf.Abs(scale.x) > 0.001f ? scale.x : 1;
            float sy = Mathf.Abs(scale.y) > 0.001f ? scale.y : 1;
            _back.transform.localPosition = new Vector3(-side * 0.95f / sx, -0.35f / sy, 0);
            _back.transform.localEulerAngles = Vector3.zero;
            _back.transform.localScale = new Vector3(1 / Mathf.Abs(sx), 1 / Mathf.Abs(sy), 1);
            _back.sprite = Registration.ShieldHeldSprite;
            _back.sharedMaterial = source.sharedMaterial; _back.color = source.color;
            _back.sortingLayerID = source.sortingLayerID; _back.sortingOrder = source.sortingOrder;
            _back.flipX = true; _back.enabled = true; source.enabled = false;
        }
        internal void HideBack()
        {
            if (_back) _back.enabled = false;
            if (_renderer) _renderer.enabled = true;
        }
        private void OnDestroy() { if (_back) Destroy(_back.gameObject); }
        internal static bool Guarding(Body body, int slot)
            => Aiming(body, slot) && ShieldResources.Powered(body.GetItem(slot));
        internal static bool Aiming(Body body, int slot)
            => body && body.conscious && body.slots != null && slot >= 0 && slot < body.slots.Length
                && body.slots[slot].isHand && (slot == 0 || slot == 1 && body.crouching)
                && body.HoldingItem(slot);
        internal static Vector2 Facing(Body body)
        {
            float side = body.isRight ? 1 : -1;
            Vector2 aim = body.targetLookPos - body.transform.position;
            float angle = Mathf.Clamp(Mathf.Atan2(aim.y, Mathf.Abs(aim.x)) * Mathf.Rad2Deg, -25, 25) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle) * side, Mathf.Sin(angle));
        }
        internal static bool Blocks(Body body, Vector2 source) => Protects(body, source, true, true);
        internal static bool Protects(Body body, Vector2 source, bool physical, bool spend, bool radiation = false)
        {
            if (!body || body.slots == null) return false;
            if (ShieldFeedback.Receipt(body, out int receipt)) return receipt == 2 || receipt == 1 && physical;
            Vector2 delta = source - (Vector2)body.transform.position;
            if (delta.sqrMagnitude < 0.01f) return false;
            for (int i = 0; i < body.slots.Length; i++)
            {
                if (!body.HoldingItem(i)) continue;
                var item = body.GetItem(i);
                if (!item || item.id != Registration.ShieldId || item.condition <= 0) continue;
                bool powered = Guarding(body, i);
                if (!powered && !physical) continue;
                // 守护模式：360° 全向防御，不再按朝向筛掉背面来袭；
                // 无电（普通模式）仍只挡盾面朝向的那一侧。
                if (!powered)
                {
                    float side = body.isRight ? 1 : -1;
                    Vector2 direction = Aiming(body, i) ? Facing(body) : body.slots[i].isHand ? new Vector2(side, 0) : ShieldPose.BackFacing(body);
                    if (Vector2.Dot(direction, delta.normalized) < -0.00001f) continue;
                }
                if (spend)
                {
                    ShieldFeedback.Record(body, powered ? 2 : 1);
                    ShieldResources.Spend(item, powered, radiation);
                }
                return true;
            }
            return false;
        }
        internal static void Strike(Body body, Item item)
        {
            if (!body || !item || !body.conscious || body.attackCooldown > 0 || item.condition <= 0) return;
            var previous = _striker;
            _striker = body;
            try { body.Attack(new AttackInfo
            {
                damage = 35, structuralDamage = 10, distance = 3.2f, knockBack = 100,
                cooldown = 1f, attackCooldownMult = 1f/3.5f, staminaUse = 2,
                doAttackAnim = true, physicalSwing = true, rotateAmount = 0,
                swingSounds = new[] { "BSSwing1" }, volume = 0.45f
            }, body.handSlot); }
            finally { _striker = previous; }
        }
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        internal static void Pose(Body __instance) => ShieldPose.Apply(__instance);
        [HarmonyPrefix, HarmonyPriority(Priority.Last)]
        internal static void PreparePose(Body __instance, out ShieldArmFrame __state) => __state = ShieldPose.Prepare(__instance);
        [HarmonyFinalizer]
        internal static void RestorePose(ShieldArmFrame __state) => __state.Restore();
    }
}
