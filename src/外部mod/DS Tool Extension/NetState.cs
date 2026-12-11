using System;
using System.Reflection;
using UnityEngine;

namespace DsToolExtension
{
    /// <summary>
    /// Together 联机状态判定。未安装/尚未加载联机插件时按单机处理，
    /// 但定期重试解析，避免 DS 先于 CasualtiesMP 初始化时永久缓存错误结果。
    /// </summary>
    internal static class NetState
    {
        private const float ResolveRetryInterval = 5f;
        private const float StateRefreshInterval = 0.5f;

        private static PropertyInfo _isRunning;
        private static PropertyInfo _isClient;
        private static bool _value;
        private static float _nextResolveAttempt;
        private static float _nextStateRefresh;
        private static bool _resolved;

        /// <summary>是否为联机客机（客机不本地判定掉落/自动收纳，由主机执行并同步）。</summary>
        internal static bool IsRemoteClient()
        {
            float now = Time.unscaledTime;

            if (!_resolved)
            {
                if (now < _nextResolveAttempt) return false;
                _nextResolveAttempt = now + ResolveRetryInterval;
                TryResolve();
                if (!_resolved)
                {
                    _value = false;
                    return false;
                }
            }

            if (now < _nextStateRefresh) return _value;
            _nextStateRefresh = now + StateRefreshInterval;

            try
            {
                _value = (bool)_isRunning.GetValue(null) && (bool)_isClient.GetValue(null);
            }
            catch
            {
                // 插件版本/程序集热重载后反射目标可能失效；清理后允许再次解析。
                ClearResolution();
                _nextResolveAttempt = now + ResolveRetryInterval;
                _value = false;
            }

            return _value;
        }

        private static void TryResolve()
        {
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!string.Equals(asm.GetName().Name, "CasualtiesMP", StringComparison.Ordinal))
                        continue;

                    Type type = asm.GetType("Together.Net", false);
                    if (type == null) break;

                    PropertyInfo isRunning = type.GetProperty(
                        "IsRunning", BindingFlags.Public | BindingFlags.Static);
                    PropertyInfo isClient = type.GetProperty(
                        "IsClient", BindingFlags.Public | BindingFlags.Static);

                    if (!IsReadableBooleanStatic(isRunning) || !IsReadableBooleanStatic(isClient))
                        break;

                    _isRunning = isRunning;
                    _isClient = isClient;
                    _resolved = true;
                    return;
                }
            }
            catch
            {
                // 保持未解析状态，后续按节流间隔重试。
            }

            ClearResolution();
        }

        private static bool IsReadableBooleanStatic(PropertyInfo property)
        {
            if (property == null || property.PropertyType != typeof(bool) ||
                property.GetIndexParameters().Length != 0)
                return false;

            MethodInfo getter = property.GetGetMethod();
            return getter != null && getter.IsStatic;
        }

        private static void ClearResolution()
        {
            _resolved = false;
            _isRunning = null;
            _isClient = null;
            _nextStateRefresh = 0f;
        }

        /// <summary>程序集被卸载/重载时清缓存。</summary>
        internal static void Reset()
        {
            ClearResolution();
            _value = false;
            _nextResolveAttempt = 0f;
        }
    }
}
