using System;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// 冰玩偶：手捏或落地撞击时发声，99% 播主音效、1% 播彩蛋音效。
    /// </summary>
    public class IcePlush : MonoBehaviour
    {
        private const float CollisionThreshold = 2f;   // 与原版 PlushScript 一致
        private const float RareChance = 0.01f;         // 1% 彩蛋

        private static AudioClip _mainClip;
        private static AudioClip _rareClip;
        private static bool _loaded;

        private static void LoadClips()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                _mainClip = Plugin.LoadAudio("audio/Ice ice ice.mp3");
                _rareClip = Plugin.LoadAudio("audio/Ice ice again.mp3");
                if (_mainClip == null)
                    Plugin.LogWarning("[DS Tool Extension] 冰玩偶：未找到 'audio/Ice ice ice.mp3'。");
                if (_rareClip == null)
                    Plugin.LogWarning("[DS Tool Extension] 冰玩偶：未找到 'audio/Ice ice again.mp3'。");
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] 冰玩偶音效加载失败：" + ex.Message);
            }
        }

        private void Awake()
        {
            LoadClips();
        }

        /// <summary>按 99% / 1% 选音效并播放。</summary>
        internal void Squeak()
        {
            LoadClips();
            AudioClip clip = (UnityEngine.Random.value < RareChance && _rareClip != null) ? _rareClip : _mainClip;
            if (clip == null)
            {
                if (_rareClip != null) clip = _rareClip;
                else return;
            }
            Sound.Play(clip, transform.position, twoDimensional: false, pitchShift: false);
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (collision.relativeVelocity.magnitude > CollisionThreshold) Squeak();
        }
    }
}