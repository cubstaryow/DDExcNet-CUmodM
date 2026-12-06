using System.Collections.Generic;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    public sealed class JiahaoOutfit : MonoBehaviour
    {
        private Item _item;
        private Body _owner;
        private TMPro.TextMeshPro _display;
        private AudioSource _beeper;
        private JiahaoTerminal _terminal;
        private float _started, _nextBeep;
        private int _lastFrame = -1, _lastLetters;
        private JiahaoTerminal.Stage _lastPhase = JiahaoTerminal.Stage.Off;
        private float _nextCheck, _nextLine;
        private int _stage, _previous = -1;
        private long _sequence, _received;
        private object _connection;
        private static object _pendingConnection;
        private static readonly HashSet<JiahaoOutfit> Instances = new HashSet<JiahaoOutfit>();
        private static readonly Dictionary<int, Pending> PendingLines = new Dictionary<int, Pending>();
        private static readonly List<int> Expired = new List<int>();
        private struct Pending { internal long Sequence; internal int Line; internal float Until; }

        private void Awake() { _item = GetComponent<Item>(); Instances.Add(this); }
        private void Update()
        {
            if (!_item) { ClearDisplay(); return; }
            var connection = NetworkAccess.Connection;
            if (!ReferenceEquals(_connection, connection))
            {
                _connection = connection; _received = _sequence = 0; _owner = null; ClearDisplay();
            }
            if (Time.unscaledTime >= _nextCheck)
            {
                _nextCheck = Time.unscaledTime + 0.25f;
                // The native wearable parent is the torso limb, not an arbitrary containing bag.
                var limb = transform.parent != null ? transform.parent.GetComponent<Limb>() : null;
                var owner = limb != null ? limb.body : null;
                if (owner != null && owner.GetWearable(Registration.JiahaoId) != _item) owner = null;
                if (_owner != owner)
                {
                    _owner = owner; _stage = 0; _previous = -1; _nextLine = Time.unscaledTime + 0.5f;
                    ClearDisplay();
                }
            }
            if (_owner == null || !_owner.alive) { ClearDisplay(); return; }
            if (Mp.IsRunning && !Mp.IsServer)
            {
                ResetPending(connection);
                int id = NetworkAccess.Id(_item);
                if (PendingLines.TryGetValue(id, out var pending))
                {
                    PendingLines.Remove(id);
                    if (pending.Until >= Time.unscaledTime && pending.Sequence > _received)
                    {
                        _received = pending.Sequence;
                        // All host prescripts imply the first-wear flag is already committed.
                        // Mirror it for CCL's player-scoped client saves without another packet.
                        JiahaoCommands.Claim(_owner).Introduce();
                        Queue(pending.Line);
                    }
                }
            }
            else if (!PauseHandler.paused && Time.unscaledTime >= _nextLine
                && (!Mp.IsRunning || LoongNovaPlugin.Service.Ready && NetworkAccess.Id(_item) != 0))
            {
                int line;
                if (_stage < JiahaoPrescripts.BootCount) line = _stage;   // 固定开机序列：SYSTEM INIT / READY / CLEAR
                else line = JiahaoPrescripts.RandomLine(_previous, BeeperLines.Count, count => Random.Range(0, count));
                if (line < 0) return;                                     // 列表为空：只播开机序列
                if (line == 0) JiahaoCommands.Claim(_owner).Introduce();
                Queue(line);
                _previous = line; _stage++;
                _nextLine = Time.unscaledTime + (line < JiahaoPrescripts.BootCount ? 12 : Random.Range(45f, 75f));
                if (Mp.IsRunning && Mp.IsServer)
                    Mp.Broadcast(WeaponService.VisualChannel, new JObject { ["jiahao"] = true,
                        ["item"] = NetworkAccess.Id(_item), ["line"] = line, ["sequence"] = ++_sequence });
            }
            DrawTerminal();
        }
        private void Queue(int line)
        {
            var camera = PlayerCamera.main;
            if (_owner == null || camera == null || Vector2.Distance(camera.transform.position, _owner.transform.position) > JiahaoPrescripts.Radius) return;
            string text = Resolve(line);
            if (string.IsNullOrEmpty(text)) return;
            if (_display == null)
            {
                var head = _owner.limbs != null && _owner.limbs.Length > 0 ? _owner.limbs[0] : null;
                var watch = Resources.Load<GameObject>("watch");
                var template = watch != null ? watch.GetComponent<Talker>() : null;
                if (head == null || template == null || template.textPrefab == null) return;
                _display = Instantiate(template.textPrefab, head.transform.position, Quaternion.identity).GetComponent<TMPro.TextMeshPro>();
                _display.color = new Color(0.65f, 1, 0.75f, 1);
                if (_beeper == null)
                {
                    _beeper = gameObject.AddComponent<AudioSource>();
                    _beeper.playOnAwake = false; _beeper.loop = false; _beeper.spatialBlend = 0;
                    _beeper.dopplerLevel = 0; _beeper.clip = template.talkSoundCustom;
                }
            }
            _terminal = new JiahaoTerminal(text);
            _started = Time.unscaledTime; _lastFrame = -1; _lastLetters = 0; _lastPhase = JiahaoTerminal.Stage.Off;
        }

        /// <summary>开机序列走本地化键；列表句来自 <see cref="BeeperLines"/> 的动态文件。</summary>
        private static string Resolve(int line)
        {
            if (JiahaoPrescripts.IsBoot(line)) return Registration.Text(JiahaoPrescripts.BootKey(line));
            var lines = BeeperLines.Current;
            int index = line - JiahaoPrescripts.BootCount;
            return index >= 0 && index < lines.Count ? lines[index] : null;
        }
        private void DrawTerminal()
        {
            if (_display == null || _terminal == null || _owner.limbs == null || _owner.limbs.Length == 0) return;
            var head = _owner.limbs[0];
            if (head == null) { ClearDisplay(); return; }
            // Same native watch prefab and head offset; keep text out of the mirrored limb hierarchy.
            _display.transform.position = head.transform.position + Vector3.up * 3 + Vector3.back * 2.6f;
            var frame = _terminal.Sample(Time.unscaledTime - _started);
            var camera = PlayerCamera.main;
            Vector2 listener = camera != null && camera.body != null ? (Vector2)camera.body.transform.position
                : camera != null ? (Vector2)camera.transform.position : Vector2.positiveInfinity;
            float distance = Vector2.Distance(listener, head.transform.position);
            bool visible = distance <= JiahaoPrescripts.Radius;
            _display.enabled = visible;
            if (frame.Key != _lastFrame)
            {
                _display.text = _terminal.Render(frame, Registration.Text("jiahaoTerminalSignal"));
                bool tick = frame.Phase == JiahaoTerminal.Stage.Printing && frame.Count > _lastLetters
                    || frame.Phase != _lastPhase && (frame.Phase == JiahaoTerminal.Stage.Signal || frame.Phase == JiahaoTerminal.Stage.Scramble);
                if (tick && visible && !PauseHandler.paused && _beeper != null && _beeper.clip != null && Time.unscaledTime >= _nextBeep)
                {
                    _nextBeep = Time.unscaledTime + 0.12f;
                    float gain = Mathf.Clamp01(1 - distance / JiahaoPrescripts.Radius);
                    if (WorldGeneration.world != null) _beeper.outputAudioMixerGroup = WorldGeneration.world.soundMixerGroup;
                    _beeper.PlayOneShot(_beeper.clip, 0.18f * gain * gain);
                }
                _lastFrame = frame.Key; _lastLetters = frame.Count; _lastPhase = frame.Phase;
            }
        }
        private void ClearDisplay()
        {
            _terminal = null;
            if (_beeper != null) _beeper.Stop();
            if (_display != null) { _display.text = ""; Destroy(_display.gameObject); _display = null; }
        }
        private static void ResetPending(object connection)
        {
            if (ReferenceEquals(connection, _pendingConnection)) return;
            _pendingConnection = connection; PendingLines.Clear();
        }
        internal static void Receive(JToken packet)
        {
            if (!Mp.IsRunning || Mp.IsServer || !Mp.CoreReady || !(packet is JObject)
                || packet["item"]?.Type != JTokenType.Integer || packet["line"]?.Type != JTokenType.Integer
                || packet["sequence"]?.Type != JTokenType.Integer) return;
            long idValue = packet.Value<long>("item"), sequence = packet.Value<long>("sequence"), lineValue = packet.Value<long>("line");
            if (idValue <= 0 || idValue > ushort.MaxValue || lineValue < 0 || lineValue >= JiahaoPrescripts.Count(BeeperLines.Count) || sequence <= 0) return;
            ResetPending(NetworkAccess.Connection);
            Expired.Clear();
            foreach (var entry in PendingLines) if (entry.Value.Until < Time.unscaledTime) Expired.Add(entry.Key);
            foreach (int expired in Expired) PendingLines.Remove(expired);
            int id = (int)idValue;
            var item = NetworkAccess.Item(id);
            if (item != null && item.id != Registration.JiahaoId) return;
            if (PendingLines.TryGetValue(id, out var old) && old.Sequence >= sequence) return;
            if (PendingLines.Count >= 128 && !PendingLines.ContainsKey(id)) return;
            PendingLines[id] = new Pending { Sequence = sequence, Line = (int)lineValue, Until = Time.unscaledTime + 8 };
        }
        private void OnDisable() => ClearDisplay();
        private void OnDestroy() { ClearDisplay(); Instances.Remove(this); }
        internal static void Dispose()
        {
            foreach (var instance in Instances) if (instance != null) instance.enabled = false;
            PendingLines.Clear(); Expired.Clear(); _pendingConnection = null;
        }
    }
}
