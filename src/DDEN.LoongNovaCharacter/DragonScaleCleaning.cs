using UnityEngine;

namespace DDEN.LoongNovaCharacter
{
    // One per attached body. The save owns dirt; attaching or restoring starts a fresh quiet period.
    internal struct DragonScaleCleaning
    {
        private const float Delay = 5f;
        private float _last, _wait;
        private bool _soiled;

        internal void Reset(float dirt)
        {
            _last = dirt;
            _wait = Delay;
            _soiled = false;
        }

        internal void Before(ref float dirt, int level)
        {
            // Oil, impacts and swings can happen between Body.Update calls, before vanilla clamps dirt.
            _soiled = dirt > _last;
            if (_soiled) dirt = _last + (dirt - _last) * DragonTuning.DirtGain(level);
            _last = dirt = Mathf.Clamp(dirt, 0f, 100f);
        }

        internal void After(ref float dirt, int level, float dt)
        {
            // Match HandleBody's float arithmetic so passive accumulation never restarts the delay.
            float passive = Mathf.Min(100f, _last + dt / 1500f);
            if (dirt > passive)
            {
                _soiled = true;
                dirt = passive + (dirt - passive) * DragonTuning.DirtGain(level);
            }
            if (_soiled) _wait = Delay;
            else
            {
                float active = dt - _wait;
                _wait = Mathf.Max(0f, _wait - dt);
                if (active > 0f)
                    dirt = Mathf.Min(dirt, _last) - DragonTuning.CleaningSpeed(level) * active;
            }
            _last = dirt = Mathf.Clamp(dirt, 0f, 100f);
        }
    }
}
