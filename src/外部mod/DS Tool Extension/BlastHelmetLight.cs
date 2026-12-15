using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DsToolExtension
{
    /// <summary>
    /// 改装防爆头盔头灯：克隆原版 headlamp 的 Light 子物体，并由原版 LightItem 接管开关。
    /// </summary>
    public class BlastHelmetLight : MonoBehaviour
    {
        private const float BuildRetryInterval = 5f;
        private const float StateRefreshInterval = 0.2f;

        /// <summary>满电（300）点亮可持续的秒数。原版手电 decayMinutes 是 66 分钟，这里取 1 小时。</summary>
        private const float DrainSeconds = 3600f;

        private Item _item;
        private Body _wearer;
        private LightItem _lightItem;
        private float _nextStateRefresh;
        private float _nextBuildAttempt;
        private bool _built;
        private bool _warnedBuildFailure;
        private bool _lit;

        private void Awake()
        {
            _item = GetComponent<Item>();
            RefreshWearer();
        }

        private void OnTransformParentChanged()
        {
            RefreshWearer();
        }

        private void RefreshWearer()
        {
            _wearer = transform.parent != null
                ? transform.parent.GetComponentInParent<Body>()
                : null;
        }

        private void WarnBuildFailure(string message)
        {
            if (_warnedBuildFailure) return;
            _warnedBuildFailure = true;
            Plugin.LogWarning("[DS Tool Extension] 头灯初始化失败，将在稍后重试：" + message);
        }

        private void Build()
        {
            if (_built || Time.unscaledTime < _nextBuildAttempt) return;
            _nextBuildAttempt = Time.unscaledTime + BuildRetryInterval;

            GameObject clone = null;
            try
            {
                GameObject prefab = Resources.Load<GameObject>("headlamp");
                if (prefab == null)
                {
                    WarnBuildFailure("未找到原版 headlamp prefab。");
                    return;
                }

                Transform source = null;
                for (int i = 0; i < prefab.transform.childCount; i++)
                {
                    Transform child = prefab.transform.GetChild(i);
                    if (child.GetComponent<Light2D>() != null)
                    {
                        source = child;
                        break;
                    }
                }

                if (source == null)
                {
                    WarnBuildFailure("原版 headlamp 没有 Light2D 子物体。");
                    return;
                }

                // 保留原版 Light 子物体的位置、旋转和灯光参数。
                clone = Instantiate(source.gameObject, transform);
                if (clone == null)
                {
                    WarnBuildFailure("实例化 Light 子物体失败。");
                    return;
                }

                clone.name = "BlastHelmetLight";
                Light2D light = clone.GetComponent<Light2D>();
                if (light == null)
                {
                    Destroy(clone);
                    clone = null;
                    WarnBuildFailure("克隆对象上没有 Light2D。");
                    return;
                }

                clone.transform.localScale = Vector3.one;

                // 用原版 LightItem 接管开关。
                _lightItem = clone.AddComponent<LightItem>();
                if (_lightItem == null)
                {
                    Destroy(clone);
                    clone = null;
                    WarnBuildFailure("无法添加原版 LightItem 组件。");
                    return;
                }

                _lightItem.shouldEnable = false;
                _lightItem.inContainer = true;
                _built = true;
            }
            catch (Exception ex)
            {
                if (clone != null) Destroy(clone);
                _lightItem = null;
                WarnBuildFailure(ex.Message);
            }
        }

        private void Update()
        {
            if (!Plugin.IsOn)
            {
                SetOff();
                return;
            }

            if (!_built) Build();
            if (_lightItem == null) return;

            // 灯亮着就耗电。原版 LightItem 只管开关，不做电量结算，
            // 原版灯类物品也是靠 decayMinutes 衰减而非电池，所以这里自己扣。
            if (_lit && _item != null && _item.battery != null && _item.battery.hasCharge)
            {
                float drain = Time.deltaTime / DrainSeconds;
                // 电池数值异常时跳过扣电，避免把 condition 推成 NaN。
                if (!float.IsNaN(drain) && !float.IsInfinity(drain) && drain > 0f)
                    _item.battery.DrainCharge(drain);
            }

            if (Time.unscaledTime < _nextStateRefresh) return;
            _nextStateRefresh = Time.unscaledTime + StateRefreshInterval;

            // 兜底刷新，避免初次挂载时没有收到 ParentChanged。
            if (_wearer == null && transform.parent != null)
                RefreshWearer();

            bool worn = _wearer != null && _wearer.GetWearableBySlotID("hat") == _item;
            bool charged = Plugin.HasBatteryCharge(_item);
            _lit = worn && charged;
            _lightItem.shouldEnable = _lit;
            _lightItem.inContainer = !worn;
        }

        private void SetOff()
        {
            _lit = false;
            if (_lightItem == null) return;
            _lightItem.shouldEnable = false;
            _lightItem.inContainer = true;
        }

        private void OnDisable()
        {
            SetOff();
        }
    }
}
