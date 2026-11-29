using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace DDEN.SteamBridge
{
    // Small request/reply mailbox in the existing local pairing directory. No remote MP packets.
    internal sealed class PersonaExchange
    {
        internal sealed class Message
        {
            public int Protocol = 1;
            public string Request;
            public long UtcTicks;
            public Dictionary<ulong, string> Names;
            public ulong OwnerSteamId;
        }
        private string _request, _answered, _error;
        private long _retryAt, _refreshAt;
        internal bool Needed = true;
        internal ulong OwnerSteamId { get; private set; }
        internal static bool ValidName(ulong id, string name)
            => id != 0 && !string.IsNullOrWhiteSpace(name) && name.Length <= 64
            && name != id.ToString() && !name.Equals("[unknown]", StringComparison.OrdinalIgnoreCase)
            && name.Trim('?', ' ', '\ufffd').Length > 0;

        internal void Server(string folder, DateTime now, Action<ulong, string> accept, Action<string> report)
        {
            Run(() =>
            {
                var reply = Read(folder, "personas-reply.json", now);
                if (_request != null && reply?.Request == _request && reply.Names != null)
                {
                    if (reply.OwnerSteamId != 0) OwnerSteamId = reply.OwnerSteamId;
                    foreach (var pair in reply.Names)
                        if (ValidName(pair.Key, pair.Value)) accept(pair.Key, BridgeProtocol.DisplayName(pair.Key, pair.Value));
                    _request = null; Needed = false; _refreshAt = now.AddSeconds(15).Ticks;
                }
                if (now.Ticks >= _refreshAt) Needed = true;
                if (!Needed || now.Ticks < _retryAt) return;
                var request = new Message { Request = Guid.NewGuid().ToString("N"), UtcTicks = now.Ticks };
                Write(folder, "personas-request.json", request);
                _request = request.Request; _retryAt = now.AddSeconds(5).Ticks;
            }, report);
        }
        internal void Gateway(string folder, DateTime now, Func<Dictionary<ulong, string>> lookup, Action<string> report, ulong ownerSteamId = 0)
        {
            Run(() =>
            {
                var request = Read(folder, "personas-request.json", now);
                if (request == null || request.Request == _answered) return;
                var names = lookup();
                if (names.Count > 16) throw new InvalidDataException("Too many bridge personas");
                var valid = new Dictionary<ulong, string>();
                foreach (var pair in names)
                {
                    string name = BridgeProtocol.DisplayName(pair.Key, pair.Value);
                    if (ValidName(pair.Key, name)) valid[pair.Key] = name;
                }
                Write(folder, "personas-reply.json", new Message { Request = request.Request, UtcTicks = now.Ticks, Names = valid, OwnerSteamId = ownerSteamId });
                _answered = request.Request;
            }, report);
        }
        private static Message Read(string folder, string file, DateTime now)
        {
            string path = Path.Combine(folder, file);
            if (!File.Exists(path)) return null;
            if (new FileInfo(path).Length > 16384) return null;
            Message value;
            try { value = JsonConvert.DeserializeObject<Message>(File.ReadAllText(path)); }
            catch (JsonException) { return null; }
            if (value == null || value.Protocol != 1 || !Guid.TryParseExact(value.Request, "N", out _)
                || value.UtcTicks < now.AddSeconds(-30).Ticks || value.UtcTicks > now.AddSeconds(2).Ticks
                || value.Names?.Count > 16) return null;
            return value;
        }
        private static void Write(string folder, string file, Message value)
        {
            string path = Path.Combine(folder, file), temp = path + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(value));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
        private void Run(Action action, Action<string> report)
        {
            try { action(); _error = null; }
            catch (Exception e)
            {
                if (_error != e.Message) report?.Invoke("Steam persona refresh: " + e.Message);
                _error = e.Message; // Keep the last valid names and retry on the next update.
            }
        }
    }
}
