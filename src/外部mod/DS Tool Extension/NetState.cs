using System;
using System.Reflection;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// 联机状态判定（Together）。所有组件共用这一份，避免多处重复反射与遍历程序集。
    /// Together 未安装时恒为 false（单机/主机本地执行）。
    /// </summary>
    internal static class NetState
    {
        private static Type _netType;
        private static PropertyInfo _isRunning;
        private static PropertyInfo _isClient;
        private static bool _value;
        private static float _next;
        private static bool _resolved;

        /// <summary>是否为联机客机（客机不本地判定掉落/收纳，由主机执行后同步）。</summary>
        internal static bool IsRemoteClient()
        {
            float now = Time.unscaledTime;
            if (_resolved && now < _next) return _value;
            _next = now + 5f;

            if (!_resolved)
            {
                _resolved = true;
                try
                {
                    foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        if (asm.GetName().Name != "CasualtiesMP") continue;
                        _netType = asm.GetType("Together.Net");
                        break;
                    }
                    if (_netType != null)
                    {
                        _isRunning = _netType.GetProperty("IsRunning", BindingFlags.Public | BindingFlags.Static);
                        _isClient = _netType.GetProperty("IsClient", BindingFlags.Public | BindingFlags.Static);
                    }
                }
                catch { _netType = null; }
            }

            if (_netType == null || _isRunning == null || _isClient == null)
            {
                _value = false;
                return false;
            }

            try
            {
                _value = (bool)_isRunning.GetValue(null) && (bool)_isClient.GetValue(null);
            }
            catch { _value = false; }
            return _value;
        }

        /// <summary>程序集被卸载/重载时清缓存（联机模组由 BepInEx 加载，正常不会发生）。</summary>
        internal static void Reset()
        {
            _resolved = false;
            _netType = null;
            _isRunning = null;
            _isClient = null;
            _value = false;
            _next = 0f;
        }
    }
}