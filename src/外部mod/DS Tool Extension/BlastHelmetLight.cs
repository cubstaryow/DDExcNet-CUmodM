using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DsToolExtension
{
    /// <summary>
    /// 改装防爆头盔头灯：完全照原版 headlamp 的实现——克隆它的 Light 子物体（保留 prefab 的
    /// localPosition / localRotation），用原版 LightItem 接管开关，不做任何额外旋转。
    /// 左右朝向由身体负缩放的镜像自动处理。
    /// </summary>
    public class BlastHelmetLight : MonoBehaviour
    {
        private Item _item;
        private Body _wearer;
        private Light2D _light;
        private LightItem _lightItem;
        private Transform _lightRoot;
        private float _next;
        private bool _built;

        private void Awake()
        {
            _item = GetComponent<Item>();
        }

        private void OnTransformParentChanged()
        {
            _wearer = transform.parent != null ? transform.parent.GetComponentInParent<Body>() : null;
        }

        private void Build()
        {
            _built = true;
            try
            {
                GameObject prefab = Resources.Load<GameObject>("headlamp");
                if (prefab == null)
                {
                    Plugin.LogWarning("[DS Tool Extension] 头灯：未找到原版 headlamp prefab。");
                    return;
                }
                Transform source = null;
                for (int i = 0; i < prefab.transform.childCount; i++)
                {
                    Transform child = prefab.transform.GetChild(i);
                    if (child.GetComponent("Light2D") != null)
                    {
                        source = child;
                        break;
                    }
                }
                if (source == null)
                {
                    Plugin.LogWarning("[DS Tool Extension] 头灯：原版 headlamp 没有 Light 子物体。");
                    return;
                }

                // 原样克隆：位置与旋转全部沿用 prefab，保证与原版头灯表现一致。
                GameObject clone = Instantiate(source.gameObject, transform);
                clone.name = "BlastHelmetLight";
                _lightRoot = clone.transform;
                _lightRoot.localScale = Vector3.one;

                _light = clone.GetComponent<Light2D>();
                if (_light == null)
                {
                    Plugin.LogWarning("[DS Tool Extension] 头灯：子物体上没有 Light2D。");
                    return;
                }

                // 用原版 LightItem 接管开关：它每帧执行 light.enabled = shouldEnable && !inContainer。
                _lightItem = clone.AddComponent<LightItem>();
                _lightItem.shouldEnable = false;
                _lightItem.inContainer = true;
            }
            catch (Exception ex)
            {
                Plugin.LogWarning("[DS Tool Extension] 头灯初始化失败：" + ex.Message);
            }
        }

        private void Update()
        {
            if (!_built) Build();
            if (_lightItem == null) return;
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.2f;

            bool worn = _wearer != null && _wearer.GetWearableBySlotID("hat") == _item;
            bool charged = _item != null && _item.battery != null && _item.battery.hasCharge;
            _lightItem.shouldEnable = worn && charged;
            _lightItem.inContainer = !worn;
        }
    }
}