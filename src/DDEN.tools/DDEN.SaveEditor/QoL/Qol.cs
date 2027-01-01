using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using DDEN.Shared;

namespace DDEN.SaveEditor
{
    /// <summary>QoL 多存档位桥（软依赖：没装 QoL 就退回 save.sv）。</summary>
    internal static class Qol
    {
        /// <summary>QoL 正在自动存档：此时写盘会互相踩，先别写。</summary>
        public static bool IsQolAutosaveBusy()
        {
            try
            {
                Type t = Reflect.Type("QoL_Unknown.SaveManager");
                if (t == null) return false;
                object busy = Reflect.GetStatic(t, "autosaveInProgress");
                return busy is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        public static string GetMetaPath(string savePath) => savePath + ".meta";

        public static JObject TryReadMeta(string savePath)
        {
            string metaPath = GetMetaPath(savePath);
            if (!File.Exists(metaPath)) return null;
            try { return JObject.Parse(File.ReadAllText(metaPath)); }
            catch (Exception ex) { Log.Warn($"读取 meta 失败：{ex.Message}"); return null; }
        }

        /// <summary>改完存档后同步 QoL meta 里会被玩家直接看到的那几个字段。</summary>
        public static void SyncMeta(string savePath, JObject save)
        {
            JObject meta = TryReadMeta(savePath);
            if (meta == null) return;

            try
            {
                if (save.TryGetValue("biome", out JToken biome)) meta["BiomeIndex"] = biome;
                if (save.TryGetValue("runTime", out JToken runTime))
                {
                    meta["IGTSeconds"] = runTime;
                    if (runTime.Type == JTokenType.Float || runTime.Type == JTokenType.Integer)
                    {
                        meta["RTASeconds"] = runTime;
                    }
                }
                meta["Timestamp"] = DateTime.Now.ToString("yyyy/MM/dd HH:mm");
                File.WriteAllText(GetMetaPath(savePath), meta.ToString(Formatting.Indented), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Log.Warn($"同步 meta 失败：{ex.Message}");
            }
        }

        public static bool Present => Reflect.Type("QoL_Unknown.SaveManager") != null;

        public static string CurrentSaveFile
        {
            get
            {
                try
                {
                    // 游戏 1.1.0 起存档位是 persistentDataPath 下的 <Guid>.sv，当前载入的槽位只记在
                    // SaveSystem.runToLoad（QoL 的 QoL 槽位加载时会先复制成 *.qol-load 再设给它）。
                    string run = SaveSystem.runToLoad;
                    if (!string.IsNullOrEmpty(run))
                    {
                        string name = System.IO.Path.GetFileName(run);
                        const string staged = ".qol-load";
                        if (name.EndsWith(staged, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - staged.Length);
                        if (!string.IsNullOrEmpty(name)) return name;
                    }
                }
                catch { }
                object v = Reflect.GetStatic(Reflect.Type("QoL_Unknown.SaveManager"), "CurrentSaveFile");
                return v as string ?? "save.sv";
            }
        }

        public static string SaveFolder
        {
            get
            {
                object v = Reflect.GetStatic(Reflect.Type("QoL_Unknown.SaveManager"), "SaveFolder");
                return v as string ?? SaveCodec.SaveFolder;
            }
        }

        public static List<string> Slots()
        {
            Type t = Reflect.Type("QoL_Unknown.SaveManager");
            if (t != null)
            {
                object raw = Reflect.InvokeStatic(t, "GetSaveFiles");
                if (raw is List<string> list) return list;
            }
            return SaveCodec.ListSaveFiles(SaveFolder);
        }

        /// <summary>某个槽位是否是当前正在玩的档（决定能否“实时应用”）。</summary>
        public static bool IsCurrentSlot(string fileName)
        {
            return string.Equals(CurrentSaveFile, fileName, StringComparison.OrdinalIgnoreCase);
        }
    }
}
