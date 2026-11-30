using UnityEngine;

namespace DDEN.LoongNova
{
    // Bias the animation rig before native HandleVisuals copies it to physical limbs.
    // Restore the rig afterwards so neither Animator nor physics accumulates our corrections.
    internal sealed class ShieldArmPose
    {
        private Transform[] _bones;
        private Vector3[] _positions, _rotations;
        private float[] _angles, _goal;
        private bool _active;
        private float _tilt;
        internal float Tilt => _active ? _tilt : 0;

        internal bool Prepare(Body body, int slot)
        {
            if (_active || !body.standing || !body.conscious || body.bodyAnimator == null) return false;
            var chain = body.slots[slot].useLimbs;
            if (chain == null || chain.Length < 2) return false;
            foreach (var limb in chain)
                if (!limb || limb.dismembered || !limb.animLimb || !limb.joint) return false;
            if (_bones == null || _bones.Length != chain.Length)
            {
                _bones = new Transform[chain.Length]; _positions = new Vector3[chain.Length];
                _rotations = new Vector3[chain.Length]; _angles = new float[chain.Length]; _goal = new float[chain.Length];
            }
            for (int i = 0; i < chain.Length; i++)
            {
                if (_bones[i] != chain[i].animLimb) _angles[i] = 0;
                _bones[i] = chain[i].animLimb;
                _positions[i] = _bones[i].position; _rotations[i] = _bones[i].eulerAngles; _goal[i] = 0;
            }
            _active = true;
            int last = chain.Length - 1;
            Vector3 grip = chain[last].transform.InverseTransformPoint(body.slots[slot].transform.position);
            Vector2 facing = BlastShield.Guarding(body, slot) ? BlastShield.Facing(body) : new Vector2(body.isRight ? 1 : -1, 0);
            // Hand target moves two artwork pixels; the sprite pivot / grip itself is unchanged.
            float ppu = Registration.ShieldHeldSprite ? Registration.ShieldHeldSprite.pixelsPerUnit : 44f / 4.8f;
            float offset = 2f / Mathf.Max(1, ppu) / Mathf.Max(0.1f, body.heightMultiplier);
            Vector3 direction = new Vector3(Mathf.Abs(facing.x), facing.y, 0);
            Vector3 target = _bones[last].TransformPoint(grip) + body.bodyAnimator.transform.TransformVector(direction * offset);
            try
            {
                // Bounded solve in animation space. Do not translate hand/shoulder independently.
                for (int pass = 0; pass < 3; pass++)
                for (int j = last - 1; j >= 0; j--)
                {
                    Vector3 pivot = _bones[j].TransformPoint(chain[j].joint.anchor);
                    Vector2 from = _bones[last].TransformPoint(grip) - pivot;
                    Vector2 to = target - pivot;
                    if (from.sqrMagnitude < 0.0001f || to.sqrMagnitude < 0.0001f) continue;
                    float desired = Mathf.Clamp(_goal[j] + Vector2.SignedAngle(from, to), -12, 12);
                    Rotate(j, pivot, desired - _goal[j]); _goal[j] = desired;
                }
                RestoreBones();
                _tilt = 0;
                float step = 45 * Mathf.Clamp(Time.deltaTime, 0, 0.05f);
                for (int j = 0; j < last; j++)
                {
                    _angles[j] = Mathf.MoveTowards(_angles[j], _goal[j], step);
                    Rotate(j, _bones[j].TransformPoint(chain[j].joint.anchor), _angles[j]);
                    _tilt += _angles[j];
                }
                return true;
            }
            catch { Restore(); throw; }
        }
        private void Rotate(int joint, Vector3 pivot, float angle)
        {
            for (int i = joint; i < _bones.Length; i++)
                if (i == joint || !_bones[i].IsChildOf(_bones[joint]))
                    _bones[i].RotateAround(pivot, Vector3.forward, angle);
        }
        private void RestoreBones()
        {
            for (int i = 0; i < _bones.Length; i++)
                if (_bones[i]) { _bones[i].position = _positions[i]; _bones[i].eulerAngles = _rotations[i]; }
        }
        internal void Restore() { if (!_active) return; RestoreBones(); _active = false; }
    }

    internal struct ShieldArmFrame
    {
        internal ShieldArmPose First, Second;
        internal void Restore() { First?.Restore(); Second?.Restore(); }
    }
}
