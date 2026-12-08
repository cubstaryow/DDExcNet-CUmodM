using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// 装电池容器的负重倍率统一实现：有电用一个值，无电池/没电用另一个值。
    /// 目标值按物品 id 查表，避免每个物品各写一份几乎相同的组件。
    /// </summary>
    public class BatteryEncumbranceMode : MonoBehaviour
    {
        private const float CheckInterval = 0.5f;

        private Item _item;
        private Container _container;
        private float _next;

        /// <summary>组件接管前的原始倍率，用于关闭功能时精确还原。</summary>
        private float _originalMult = 1f;
        private bool _originalCaptured;

        /// <summary>有电池且有电时的负重倍率；-1 表示该物品没有电控负重。</summary>
        internal static float Charged(string id)
        {
            if (id == Plugin.LegPackItemId) return 0.05f;      // 腿包：减 95%
            if (id == Plugin.AutoBeltItemId) return 0f;        // 子弹带：完全不计
            if (id == Plugin.GravityBoxItemId) return 0f;      // 重力箱：完全不计
            return -1f;
        }

        /// <summary>无电池或没电时的负重倍率。</summary>
        internal static float Unpowered(string id)
        {
            if (id == Plugin.LegPackItemId) return 1f;         // 腿包：不减
            if (id == Plugin.AutoBeltItemId) return 0.4f;      // 子弹带：减 60%
            if (id == Plugin.GravityBoxItemId) return 0.5f;    // 重力箱：减 50%
            return -1f;
        }

        private void Awake()
        {
            EnsureRefs();
        }

        /// <summary>组件可能比 Item/Container 先挂载，因此按需解析并缓存。</summary>
        private void EnsureRefs()
        {
            if (_item == null) _item = GetComponent<Item>();
            if (_container == null) _container = GetComponent<Container>();
            if (_container != null && !_originalCaptured)
            {
                _originalMult = _container.encumberanceMult;
                _originalCaptured = true;
            }
        }

        private void OnDisable()
        {
            // 组件失效时还原原始倍率，避免容器被复用时残留自定义值。
            if (_container != null && _originalCaptured)
                _container.encumberanceMult = _originalMult;
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + CheckInterval;

            EnsureRefs();
            if (_item == null || _container == null) return;

            // 功能关闭时还原原始值（而不是硬编码 1f）。
            if (!Plugin.IsOn)
            {
                if (_originalCaptured) _container.encumberanceMult = _originalMult;
                return;
            }

            // 与自动装填、头灯统一：要求电池已安装且有电。
            bool charged = _item.battery != null && _item.battery.hasBattery && _item.battery.hasCharge;
            float target = charged ? Charged(_item.id) : Unpowered(_item.id);
            if (target < 0f) return;
            if (Mathf.Abs(_container.encumberanceMult - target) <= 0.0001f) return;

            _container.encumberanceMult = target;
        }
    }
}