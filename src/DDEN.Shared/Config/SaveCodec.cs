using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DDEN.Shared
{
    /// <summary>
    /// 游戏存档编解码：save.sv = GZip(ASCII JSON)，与 SaveSystem.Zip/Unzip 完全一致。
    /// </summary>
    public static class SaveCodec
    {
        public static string SaveFolder => UnityEngine.Application.persistentDataPath;

        public static JObject Read(string path) => JObject.Parse(ReadJson(path));

        public static string ReadJson(string path) => SaveFile.Decode(File.ReadAllBytes(path));

        public static byte[] Encode(JObject save)
        {
            // The game's container is ASCII; escape Unicode so localized/custom names survive the round trip.
            string json = JsonConvert.SerializeObject(save, Formatting.None,
                new JsonSerializerSettings { StringEscapeHandling = StringEscapeHandling.EscapeNonAscii });
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, CompressionLevel.Optimal, true))
                using (var writer = new StreamWriter(gz, Encoding.ASCII))
                {
                    writer.Write(json);
                }
                return ms.ToArray();
            }
        }

        /// <summary>原子写：临时文件 → 备份旧档(.cumod.bak) → 顶替。返回备份路径。</summary>
        public static string Write(string path, JObject save)
        {
            SaveFile.TryWrite(path, Encode(save), null, out string backup);
            return backup;
        }

        /// <summary>QoL 存档位：slot_1.sv / slot_2.sv / autosave.sv / save.sv。返回按修改时间倒序。</summary>
        public static List<string> ListSaveFiles(string folder)
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return new List<string>();
                return new DirectoryInfo(folder).GetFiles("*.sv")
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Select(f => f.Name)
                    .ToList();
            }
            catch (Exception ex)
            {
                Log.Warn($"枚举存档失败：{ex.Message}");
                return new List<string>();
            }
        }
    }
}
