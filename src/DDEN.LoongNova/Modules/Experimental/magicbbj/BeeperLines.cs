using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using UnityEngine;

namespace DDEN.LoongNova
{
    /// <summary>
    /// 魔法哔哔机的指令列表。优先读插件目录下的 <c>LoongNova-BeeperLines.txt</c>（每行一句），
    /// 文件不存在或为空时回退内嵌列表；每 5 秒比对一次文件时间，改完文本几秒内生效。
    /// 开机序列不走这里（见 <see cref="JiahaoPrescripts.BootCount"/>）。
    /// </summary>
    internal static class BeeperLines
    {
        internal const string FileName = "LoongNova-BeeperLines.txt";
        private const float CheckInterval = 5f;
        private const int MaxLength = 512;

        private static List<string> _lines = new List<string>();
        private static DateTime _stamp = DateTime.MinValue;
        private static float _nextCheck;
        private static bool _loaded;

        internal static IReadOnlyList<string> Current { get { Refresh(false); return _lines; } }
        internal static int Count { get { Refresh(false); return _lines.Count; } }

        private static void Refresh(bool force)
        {
            if (!force && _loaded && Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + CheckInterval;
            string path = DiskPath();
            DateTime stamp = DateTime.MinValue;
            try { if (File.Exists(path)) stamp = File.GetLastWriteTimeUtc(path); } catch { /* 无权限时按内嵌处理 */ }
            if (_loaded && !force && _lines.Count > 0 && stamp == _stamp) return;
            var loaded = ReadFile(path);
            if (loaded.Count == 0) loaded = ReadEmbedded();
            if (loaded.Count == 0) loaded = Fallback();
            _lines = loaded;
            _stamp = stamp;
            _loaded = true;
        }

        private static string DiskPath()
        {
            try
            {
                string nested = Path.Combine(Paths.PluginPath, "DDEN", FileName);
                return File.Exists(nested) ? nested : Path.Combine(Paths.PluginPath, FileName);
            }
            catch { return FileName; }
        }

        private static List<string> ReadFile(string path)
        {
            var result = new List<string>();
            try
            {
                if (!File.Exists(path)) return result;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = Clean(raw);
                    if (line != null) result.Add(line);
                }
            }
            catch (Exception error) { LoongNovaPlugin.Log.Warn("Beeper lines: " + error.GetBaseException().Message); }
            return result;
        }

        private static List<string> ReadEmbedded()
        {
            var result = new List<string>();
            try
            {
                using (var stream = ContentResources.Open(typeof(BeeperLines).Assembly, "Locales/beeper-lines.txt"))
                using (var reader = new StreamReader(stream))
                    while (reader.ReadLine() is string raw)
                    {
                        string line = Clean(raw);
                        if (line != null) result.Add(line);
                    }
            }
            catch (Exception error) { LoongNovaPlugin.Log.Warn("Beeper embedded lines: " + error.GetBaseException().Message); }
            return result;
        }

        private static string Clean(string raw)
        {
            if (raw == null) return null;
            string line = raw.Trim().Trim('"');
            if (line.Length == 0 || line[0] == '#' || line.StartsWith("//", StringComparison.Ordinal)) return null;
            return line.Length > MaxLength ? line.Substring(0, MaxLength) : line;
        }

        private static List<string> Fallback() => new List<string>
        {
            "...幼龙云已接入...保持信道通畅...",
            "...中继站信号稳定...继续向深层推进...",
            "...数据已归档...你的犹豫也在其中..."
        };
    }
}
