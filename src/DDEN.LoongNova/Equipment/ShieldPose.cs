using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class ShieldPose
    {
        internal static ShieldArmFrame Prepare(Body body)
        {
            var frame = new ShieldArmFrame();
            if (!body || body.slots == null || !body.standing || !body.conscious) return frame;
            try
            {
                for (int slot = 0; slot < body.slots.Length; slot++)
                {
                    if (!body.slots[slot].isHand || !body.HoldingItem(slot)) continue;
                    var item = body.GetItem(slot);
                    if (!item || item.id != Registration.ShieldId) continue;
                    var shield = item.GetComponent<BlastShield>();
                    if (!shield || !shield.ArmPose.Prepare(body, slot)) continue;
                    if (frame.First == null) frame.First = shield.ArmPose; else frame.Second = shield.ArmPose;
                }
                return frame;
            }
            catch { frame.Restore(); throw; }
        }
        internal static void Apply(Body body)
        {
            if (!body || body.slots == null || body.limbs == null || body.limbs.Length < 2) return;
            float side = body.isRight ? 1 : -1;
            var torso = body.limbs[1].transform;
            for (int i = 0; i < body.slots.Length; i++)
            {
                if (!body.HoldingItem(i)) continue;
                var item = body.GetItem(i);
                if (!item || item.id != Registration.ShieldId) continue;
                bool hand = body.slots[i].isHand;
                bool guard = hand && BlastShield.Guarding(body, i);
                var renderer = item.GetComponent<SpriteRenderer>();
                if (renderer) { renderer.sprite = guard ? Registration.ShieldGuardSprite : Registration.ShieldHeldSprite; renderer.flipX = !hand; }
                // The native parent hierarchy scales held equipment with character height/arm thickness.
                // Keep the same world-space dimensions as the ground sprite, retaining the facing sign.
                var scale = item.transform.localScale;
                var world = item.transform.lossyScale;
                if (Mathf.Abs(world.x) > 0.001f && Mathf.Abs(world.y) > 0.001f)
                    item.transform.localScale = new Vector3(scale.x / Mathf.Abs(world.x), scale.y / Mathf.Abs(world.y), scale.z);
                if (!hand)
                {
                    item.GetComponent<BlastShield>()?.AttachBack(torso, renderer, side);
                    continue;
                }
                item.GetComponent<BlastShield>()?.HideBack();
                Vector2 facing = guard ? BlastShield.Facing(body) : new Vector2(side, 0);
                // Follow the gently corrected hand; never rotate actual physical limbs here.
                var heldShield = item.GetComponent<BlastShield>();
                float tilt = body.standing && body.conscious && heldShield ? heldShield.ArmPose.Tilt * side : 0;
                item.transform.position = body.slots[i].transform.position;
                item.transform.eulerAngles = new Vector3(0, 0, (guard
                    ? Mathf.Atan2(facing.y, Mathf.Abs(facing.x)) * Mathf.Rad2Deg * side : 0) + tilt);
            }
            ApplyArms(body);
        }
        internal static Vector2 BackFacing(Body body)
        {
            float angle = body.limbs != null && body.limbs.Length > 1 && body.limbs[1]
                ? body.limbs[1].transform.eulerAngles.z * Mathf.Deg2Rad : 0;
            float rear = body.isRight ? -1 : 1;
            return new Vector2(Mathf.Cos(angle) * rear, Mathf.Sin(angle) * rear);
        }
        private static void ApplyArms(Body body)
        {
            int slot = body.handSlot;
            if (body.armsAnimator == null || !body.standing || !body.conscious || slot < 0 || slot >= body.slots.Length
                || !body.slots[slot].isHand || !body.HoldingItem(slot)) return;
            var selected = body.GetItem(slot);
            // A gun or other selected item keeps its own pose when the shield is in the other hand.
            if (!selected || selected.id != Registration.ShieldId) return;
            float side = body.isRight ? 1 : -1;
            Vector2 facing = BlastShield.Guarding(body, slot) ? BlastShield.Facing(body) : new Vector2(1, -0.176327f);
            float angle = Mathf.Atan2(facing.y, Mathf.Abs(facing.x)) * Mathf.Rad2Deg;
            float torsoAngle = body.limbs[1].transform.eulerAngles.z;
            if (torsoAngle > 180) torsoAngle -= 360;
            body.armsAnimator.SetBool("gun", true);
            body.armsAnimator.SetFloat("gunangle", angle - torsoAngle * side + body.bonusRot);
        }
    }
}
