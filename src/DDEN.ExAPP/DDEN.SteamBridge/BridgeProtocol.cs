using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using Newtonsoft.Json;

namespace DDEN.SteamBridge
{
    public static class BridgeProtocol
    {
        public const int MaxPacket = 512 * 1024, MaxHello = 60000;
        public static string PersistentId(ulong steamId) => "STEAM_" + steamId.ToString(CultureInfo.InvariantCulture);
        public static string DisplayName(ulong steamId, string name)
        {
            var result = new StringBuilder();
            foreach (char c in name ?? "")
            {
                if (result.Length >= 64) break;
                if (!char.IsControl(c)) result.Append(c == '<' ? '＜' : c == '>' ? '＞' : c);
            }
            if (result.Length > 0 && char.IsHighSurrogate(result[result.Length - 1])) result.Length--;
            string value = result.ToString().Trim();
            return value.Length == 0 ? steamId.ToString(CultureInfo.InvariantCulture) : value;
        }
        // Version 2 is confined to the authenticated local hop; ordinary MP packets are untouched.
        public static byte[] Wrap(byte[] token, ulong steamId, byte[] hello, string name)
        {
            byte[] legacy = Wrap(token, steamId, hello);
            byte[] display = Encoding.UTF8.GetBytes(DisplayName(steamId, name));
            using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream);
            writer.Write(0x32424444); writer.Write(legacy, 4, 40);
            writer.Write(display.Length); writer.Write(display); writer.Write(hello.Length); writer.Write(hello);
            return stream.ToArray();
        }
        public static byte[] Wrap(byte[] token, ulong steamId, byte[] hello)
        {
            if (token.Length != 32 || steamId == 0 || hello.Length == 0 || hello.Length > MaxHello) throw new InvalidDataException("Invalid bridge introduction");
            using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream);
            writer.Write(0x31424444); writer.Write(token); writer.Write(steamId); writer.Write(hello.Length); writer.Write(hello); return stream.ToArray();
        }
        public static byte[] Unwrap(byte[] token, byte[] bytes, out ulong steamId)
            => Unwrap(token, bytes, out steamId, out _);
        public static byte[] Unwrap(byte[] token, byte[] bytes, out ulong steamId, out string name)
        {
            steamId = 0; name = null;
            if (token.Length != 32 || bytes.Length < 49 || bytes.Length > MaxHello + 308) throw new InvalidDataException("Bridge handshake required");
            using var reader = new BinaryReader(new MemoryStream(bytes));
            int version = reader.ReadInt32();
            if (version != 0x31424444 && version != 0x32424444) throw new InvalidDataException("Bridge handshake required");
            byte[] sent = reader.ReadBytes(32); int diff = 0; for (int i = 0; i < 32; i++) diff |= token[i] ^ sent[i];
            if (diff != 0) throw new InvalidDataException("Bridge pairing mismatch");
            steamId = reader.ReadUInt64();
            if (version == 0x32424444)
            {
                int nameLength = reader.ReadInt32();
                if (nameLength <= 0 || nameLength > 256 || reader.BaseStream.Length - reader.BaseStream.Position < nameLength + 5) throw new InvalidDataException("Invalid bridge name");
                name = DisplayName(steamId, new UTF8Encoding(false, true).GetString(reader.ReadBytes(nameLength)));
            }
            int length = reader.ReadInt32();
            if (steamId == 0 || length <= 0 || length > MaxHello || bytes.Length - reader.BaseStream.Position != length) throw new InvalidDataException("Invalid bridge frame");
            return reader.ReadBytes(length);
        }
        public static byte[] LoadToken(string folder)
        {
            Directory.CreateDirectory(folder);
            for (var d = new DirectoryInfo(folder); d != null; d = d.Parent)
                if ((d.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Bridge folder must not be linked");
            string path = Path.Combine(folder, "pair.key");
            if (!File.Exists(path))
            {
                byte[] value = new byte[32]; using var rng = RandomNumberGenerator.Create(); rng.GetBytes(value);
                try { using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); file.Write(value, 0, value.Length); }
                catch (IOException) { if (!File.Exists(path)) throw; }
            }
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Pairing key must not be linked");
            byte[] token = File.ReadAllBytes(path); if (token.Length != 32) throw new InvalidDataException("Invalid pairing key"); return token;
        }
        public static Snapshot ReadSnapshot(string folder, int port)
        {
            string path = Path.Combine(folder, "server.json");
            if (!File.Exists(path) || new FileInfo(path).Length > 128 * 1024) throw new IOException(DDEN.ExAPP.ExText.Get("等待专服启动并导出房间信息。"));
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > 128 * 1024) throw new IOException(DDEN.ExAPP.ExText.Get("专服状态文件过大。"));
            using var reader = new StreamReader(stream);
            var result = JsonConvert.DeserializeObject<Snapshot>(reader.ReadToEnd());
            if (result == null || result.Protocol != 1 || result.Port != port || result.Data == null || !result.Data.ContainsKey("COOP_MOD_VERSION")
                || DateTime.UtcNow.Ticks - result.UtcTicks > TimeSpan.FromSeconds(15).Ticks || result.UtcTicks > DateTime.UtcNow.AddSeconds(2).Ticks)
                throw new IOException(DDEN.ExAPP.ExText.Get("专服状态过期或端口不匹配。"));
            return result;
        }
        public static Snapshot RefreshSnapshot(string folder, int port, Snapshot previous)
        {
            try { return ReadSnapshot(folder, port); }
            catch (IOException error) when ((error.HResult & 0xffff) is 32 or 33
                && previous != null && previous.Port == port
                && DateTime.UtcNow.Ticks - previous.UtcTicks < TimeSpan.FromSeconds(15).Ticks)
            { return previous; }
        }
        public static void SaveSnapshot(string folder, Snapshot value)
        {
            string file = Path.Combine(folder, "server.json"), temp = file + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(value));
            if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
        }
    }
    public sealed class Snapshot
    {
        public int Protocol = 1, Port, Limit;
        public long UtcTicks;
        public Dictionary<string, string> Data;
    }
}
