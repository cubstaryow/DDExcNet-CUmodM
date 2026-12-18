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
        private const float RetryInterval = 10f;        // 加载失败后的重试间隔

        private static AudioClip _mainClip;
        private static AudioClip _rareClip;
        private static bool _warned;
        private static float _nextLoadAttempt;

        private static void LoadClips()
        {
            // 两个音效都在位才算就绪；任一缺失、或加载后又被资源卸载，都会按 RetryInterval 节流重试。
            if (Plugin.Instance == null || (_mainClip != null && _rareClip != null)) return;
            if (Time.unscaledTime < _nextLoadAttempt) return;
            _nextLoadAttempt = Time.unscaledTime + RetryInterval;

            try
            {
                if (_mainClip == null) _mainClip = Plugin.LoadAudio("audio/Ice ice ice.mp3");
                if (_rareClip == null) _rareClip = Plugin.LoadAudio("audio/Ice ice again.mp3");
                if ((_mainClip == null || _rareClip == null) && !_warned)
                {
                    _warned = true;
                    Plugin.LogWarning("[DS Tool Extension] 冰玩偶音效资源未完整加载；将自动重试。");
                }
            }
            catch (Exception ex)
            {
                if (!_warned)
                {
                    _warned = true;
                    Plugin.LogWarning("[DS Tool Extension] 冰玩偶音效加载失败：" + ex.Message);
                }
            }
        }

        private void Awake()
        {
            LoadClips();
        }

        /// <summary>按 99% / 1% 选音效并播放。</summary>
        internal void Squeak()
        {
            if (!Plugin.IsOn) return;
            LoadClips();
            AudioClip clip = (UnityEngine.Random.value < RareChance && _rareClip != null) ? _rareClip : _mainClip;
            if (clip == null)
            {
                if (_rareClip != null) clip = _rareClip;
                else if (_mainClip != null) clip = _mainClip;
                else return;
            }
            Sound.Play(clip, transform.position, twoDimensional: false, pitchShift: false);
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (Plugin.IsOn && collision != null &&
                collision.relativeVelocity.sqrMagnitude > CollisionThreshold * CollisionThreshold)
                Squeak();
        }
    }
}