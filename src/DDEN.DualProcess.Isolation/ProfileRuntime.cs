using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace DDEN.DualProcess.Isolation
{
    // Managed callers use per-clone settings, not the user's shared Unity registry keys.
    public static class ProfileRuntime
    {
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, string[]> Values = new Dictionary<string, string[]>(StringComparer.Ordinal);
        private static string _path;
        private static bool _exitRegistered;
        public static void Initialize(string path)
        {
            lock (Gate)
            {
                _path = Path.GetFullPath(path); Values.Clear();
                if (!_exitRegistered)
                {
                    AppDomain.CurrentDomain.ProcessExit += (_, __) => { try { Save(); } catch { } };
                    _exitRegistered = true;
                }
                string file = Path.Combine(_path, "playerprefs.xml");
                if (!File.Exists(file)) return;
                using (var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 }))
                    foreach (var item in XDocument.Load(reader).Root.Elements("item"))
                        Values[(string)item.Attribute("key")] = new[] { (string)item.Attribute("kind"), item.Value };
            }
        }
        public static string GetDataPath() => _path ?? throw new InvalidOperationException("Profile not initialized");
        private static string Read(string key, string kind, string fallback)
        { lock (Gate) return Values.TryGetValue(key, out var item) && item[0] == kind ? item[1] : fallback; }
        private static void Write(string key, string kind, string value)
        { lock (Gate) Values[key] = new[] { kind, value ?? "" }; }
        public static string GetString(string key, string defaultValue) => Read(key, "s", defaultValue);
        public static string GetString(string key) => GetString(key, "");
        public static int GetInt(string key, int defaultValue) => int.TryParse(Read(key, "i", null), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : defaultValue;
        public static int GetInt(string key) => GetInt(key, 0);
        public static float GetFloat(string key, float defaultValue) => float.TryParse(Read(key, "f", null), NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : defaultValue;
        public static float GetFloat(string key) => GetFloat(key, 0);
        public static void SetString(string key, string value) => Write(key, "s", value);
        public static void SetInt(string key, int value) => Write(key, "i", value.ToString(CultureInfo.InvariantCulture));
        public static void SetFloat(string key, float value) => Write(key, "f", value.ToString("R", CultureInfo.InvariantCulture));
        public static bool TrySetInt(string key, int value) { SetInt(key, value); return true; }
        public static bool TrySetFloat(string key, float value) { SetFloat(key, value); return true; }
        public static bool TrySetSetString(string key, string value) { SetString(key, value); return true; }
        public static bool HasKey(string key) { lock (Gate) return Values.ContainsKey(key); }
        public static void DeleteKey(string key) { lock (Gate) Values.Remove(key); }
        public static void DeleteAll() { lock (Gate) Values.Clear(); }
        public static void Save()
        {
            lock (Gate)
            {
                string file = Path.Combine(GetDataPath(), "playerprefs.xml"), temporary = file + ".tmp";
                var root = new XElement("prefs");
                foreach (var item in Values) root.Add(new XElement("item", new XAttribute("key", item.Key), new XAttribute("kind", item.Value[0]), item.Value[1]));
                new XDocument(root).Save(temporary);
                if (File.Exists(file)) File.Replace(temporary, file, null); else File.Move(temporary, file);
            }
        }
    }
}
