using System;
using System.Collections.Generic;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class PulseVisual
    {
        private static Material _material;
        private static float _window;
        private static int _count;
        private static FireInfo _capturing;
        private static Vector2 _end;
        private static readonly Stack<LineRenderer> Available = new Stack<LineRenderer>();
        private static readonly List<ActiveBeam> Active = new List<ActiveBeam>(128);
        private static readonly List<PendingSound> PendingSounds = new List<PendingSound>(16);
        private struct ActiveBeam
        {
            internal LineRenderer Line;
            internal float Started, Until, StartWidth, EndWidth;
            internal Color StartColor, EndColor;
        }
        private struct PendingSound
        {
            internal float At;
            internal string Name;
            internal Vector2 Position;
            internal bool PitchShift;
        }

        internal static void Begin(FireInfo shot)
        {
            _capturing = shot;
            _end = shot.pos;
        }
        internal static Vector2 End()
        {
            _capturing = null;
            return _end;
        }

        // The transpiler passes the originating FireInfo, so nested turret shots stay independent.
        internal static void SetPosition(LineRenderer line, int index, Vector3 point, FireInfo info)
        {
            line.SetPosition(index, point);
            if (!ReferenceEquals(info, _capturing) || index != 1) return;
            _end = point;
            Style(line);
        }

        private static bool EnsureMaterial()
        {
            if (_material != null) return true;
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) return false;
            _material = new Material(shader);
            return true;
        }

        private static bool Style(LineRenderer line)
        {
            if (!EnsureMaterial()) return false;
            line.sharedMaterial = _material;
            line.startWidth = 0.08f; line.endWidth = 0.045f;
            line.startColor = new Color(1, 0.85f, 0.35f, 1);
            line.endColor = new Color(1, 0.25f, 0.02f, 0.9f);
            line.sortingOrder = 100;
            return true;
        }

        private static void SpawnBeam(Vector2 start, Vector2 end, float startWidth, float endWidth,
            Color startColor, Color endColor, float duration)
        {
            if (Active.Count >= 128 || !EnsureMaterial()) return;
            LineRenderer line = null;
            while (line == null && Available.Count > 0) line = Available.Pop();
            if (line == null) line = new GameObject("LoongNova pulse").AddComponent<LineRenderer>();
            line.gameObject.SetActive(true);
            line.sharedMaterial = _material;
            line.sortingOrder = 100;
            line.startWidth = startWidth; line.endWidth = endWidth;
            line.startColor = startColor; line.endColor = endColor;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.SetPosition(0, start); line.SetPosition(1, end);
            float now = Time.unscaledTime;
            Active.Add(new ActiveBeam
            {
                Line = line, Started = now, Until = now + duration,
                StartWidth = startWidth, EndWidth = endWidth,
                StartColor = startColor, EndColor = endColor
            });
        }

        internal static void ShowDroneShot(Vector2 start, Vector2 end)
        {
            SpawnBeam(start, end, 0.14f, 0.06f, new Color(0.35f, 0.92f, 1f, 0.95f), new Color(1f, 0.82f, 0.35f, 0.9f), 0.14f);
            Sound.Play("pistolshot", start, twoDimensional: false, pitchShift: true);
        }

        internal static void Play(JToken data, bool drawBeam = true, Item originGun = null)
        {
            if (data == null) return;
            if (data.Value<bool?>("jiahao") == true) { JiahaoOutfit.Receive(data); return; }
            if (data.Value<bool?>("healingFields") == true) { HealingFields.Receive(data); return; }
            if (data["spatial"] != null) { MicroSpaceCrate.Receive(data); return; }
            if (data["nutrition"] != null) { NutritionConverter.Receive(data); return; }
            if (data["drone"] != null) { CompanionDrone.Receive(data); return; }
            if (data.Value<bool?>("droneShot") == true)
            {
                ShowDroneShot(
                    new Vector2(data.Value<float?>("x0") ?? 0f, data.Value<float?>("y0") ?? 0f),
                    new Vector2(data.Value<float?>("x1") ?? 0f, data.Value<float?>("y1") ?? 0f));
                return;
            }
            if (data["injector"] != null) { MedicalInjector.Receive(data); return; }
            if (data.Value<bool?>("breachDoors") == true) { CannonBreach.ReceiveDoors(data); return; }
            if (data.Value<bool?>("chargeAudio") == true) { CannonChargeAudio.Receive(data); return; }
            if (Mp.IsRunning && !Mp.IsServer && data["state"] is JObject state)
            {
                var item = NetworkAccess.Item(data.Value<int>("gun"));
                if (item != null && item.id == Registration.ChargeGunId) DragonGun.For(item).ApplyServerState(state);
            }
            bool demolition = string.Equals(data.Value<string>("style"), "demolition", StringComparison.Ordinal);
            bool explosive = string.Equals(data.Value<string>("style"), "explosive", StringComparison.Ordinal);
            float charge = Mathf.Clamp01(data.Value<float?>("charge") ?? 0f);
            if (data["pellets"] is JArray pellets)
            {
                if (pellets.Count < 1 || pellets.Count > 30) return;
                foreach (var pellet in pellets)
                    if (pellet is JObject && pellet["pellets"] == null)
                        PlayPellet(pellet, drawBeam, originGun, demolition, charge);
                if (demolition && drawBeam && data["bursts"] is JArray bursts)
                    PlayBursts(bursts);
                if (explosive && drawBeam && data["blast"] is JObject blast)
                    PlayBlast(blast);
                return;
            }
            PlayPellet(data, drawBeam, originGun, demolition, charge);
        }

        private static void PlayBursts(JArray bursts)
        {
            var dust = Resources.Load<GameObject>("DustBig");
            Vector2 sum = Vector2.zero;
            int valid = 0;
            int limit = Math.Min(DemolitionRules.MaxVisualBursts, bursts.Count);
            Color flashStart = new Color(1f, 0.96f, 0.78f, 1f);
            Color flashEnd = new Color(1f, 0.35f, 0.05f, 0.9f);
            for (int i = 0; i < limit; i++)
            {
                if (!(bursts[i] is JObject entry)) continue;
                float bx = entry.Value<float?>("x") ?? float.NaN;
                float by = entry.Value<float?>("y") ?? float.NaN;
                if (!Finite(bx) || !Finite(by)) continue;
                Vector2 point = new Vector2(bx, by);
                sum += point;
                valid++;
                if (dust != null) UnityEngine.Object.Instantiate(dust, point, Quaternion.identity);
                const float r = 0.55f;
                SpawnBeam(point + new Vector2(-r, -r), point + new Vector2(r, r), 0.12f, 0.04f, flashStart, flashEnd, 0.14f);
                SpawnBeam(point + new Vector2(-r, r), point + new Vector2(r, -r), 0.12f, 0.04f, flashStart, flashEnd, 0.14f);
            }
            if (valid == 0) return;
            Vector2 center = sum / valid;
            float now = Time.unscaledTime;
            PendingSounds.Add(new PendingSound { At = now + 0.04f, Name = "rock", Position = center, PitchShift = true });
            PendingSounds.Add(new PendingSound { At = now + 0.08f, Name = "rock", Position = center, PitchShift = true });
            PendingSounds.Add(new PendingSound { At = now + 0.12f, Name = "rock", Position = center, PitchShift = true });
        }

        private static void PlayBlast(JObject blast)
        {
            float bx = blast.Value<float?>("x") ?? float.NaN;
            float by = blast.Value<float?>("y") ?? float.NaN;
            float radius = Mathf.Clamp(blast.Value<float?>("r") ?? 12f, 2f, 32f);
            if (!Finite(bx) || !Finite(by)) return;
            Vector2 point = new Vector2(bx, by);
            Sound.Play("explosion", point, twoDimensional: false, pitchShift: false);
            var particle = Resources.Load("Special/ExplosionParticle");
            if (particle != null) UnityEngine.Object.Instantiate(particle, point, Quaternion.identity);
            var blastMark = Resources.Load("Special/blastmark");
            if (blastMark != null && WorldGeneration.world != null)
            {
                var chunk = WorldGeneration.world.GetClosestChunk(WorldGeneration.world.WorldToBlockPos(point));
                if (chunk != null)
                {
                    var mark = UnityEngine.Object.Instantiate(blastMark, chunk.transform) as GameObject;
                    if (mark != null)
                    {
                        mark.transform.position = point;
                        mark.transform.eulerAngles = new Vector3(0f, 0f, UnityEngine.Random.value * 360f);
                    }
                }
            }
            var dust = Resources.Load<GameObject>("DustBig");
            if (dust != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    float a = i * (Mathf.PI * 0.5f) + 0.4f;
                    UnityEngine.Object.Instantiate(dust, point + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 2.2f, Quaternion.identity);
                }
            }
            if (PlayerCamera.main != null && PlayerCamera.main.shaker != null)
                PlayerCamera.main.shaker.Shake(radius * 18f);

            const int segments = 12;
            float ringR = Mathf.Min(radius * 0.65f, 8f);
            Color ringStart = new Color(1f, 0.88f, 0.42f, 0.95f);
            Color ringEnd = new Color(1f, 0.38f, 0.08f, 0.9f);
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * (Mathf.PI * 2f / segments);
                float a1 = (i + 1) * (Mathf.PI * 2f / segments);
                SpawnBeam(point + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * ringR,
                    point + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * ringR,
                    0.26f, 0.26f, ringStart, ringEnd, 0.28f);
            }
            Color sparkStart = new Color(1f, 0.96f, 0.72f, 1f);
            Color sparkEnd = new Color(1f, 0.26f, 0.04f, 0.85f);
            for (int i = 0; i < 10; i++)
            {
                float a = i * (Mathf.PI * 2f / 10f) + 0.2f;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                SpawnBeam(point + dir * 0.8f, point + dir * (radius * 0.85f), 0.14f, 0.03f, sparkStart, sparkEnd, 0.22f);
            }
        }

        private static void PlayPellet(JToken data, bool drawBeam, Item originGun, bool demolition, float charge)
        {
            float x = data.Value<float>("x"), y = data.Value<float>("y");
            float dx = data.Value<float>("dx"), dy = data.Value<float>("dy");
            if (!Finite(x) || !Finite(y) || !Finite(dx) || !Finite(dy)) return;
            Vector2 start = new Vector2(x, y), direction = new Vector2(dx, dy);
            if (direction.sqrMagnitude < 0.25f || direction.sqrMagnitude > 4) return;
            if (Time.unscaledTime - _window >= 1) { _window = Time.unscaledTime; _count = 0; }
            if (++_count > 256) return;
            direction.Normalize();
            Vector2 end = new Vector2(data.Value<float>("ex"), data.Value<float>("ey"));
            if (!Finite(end.x) || !Finite(end.y) || Vector2.Distance(start, end) > 201) return;
            if (drawBeam)
            {
                if (demolition)
                {
                    SpawnBeam(start, end, 0.06f + 0.06f * charge, 0.025f + 0.035f * charge,
                        new Color(1f, 0.97f, 0.84f, 1f), new Color(1f, 0.28f, 0.06f, 0.95f), 0.24f);
                }
                else
                {
                    SpawnBeam(start, end, 0.08f, 0.045f,
                        new Color(1f, 0.85f, 0.35f, 1f), new Color(1f, 0.25f, 0.02f, 0.9f), 0.05f);
                }
            }
            if (data.Value<bool?>("feedback") == false) return;
            bool cannon = originGun != null ? originGun.id == Registration.ChargeGunId : data.Value<bool?>("cannon") == true;
            Sound.Play(cannon ? "rifleshot" : "laser", start, pitchShift: !cannon);
            var body = PlayerCamera.main != null ? PlayerCamera.main.body : null;
            var held = body != null ? body.GetItem(body.handSlot) : null;
            bool ours = held != null && Registration.IsGun(held.id)
                && (originGun != null ? held == originGun : Mp.IsRunning && NetworkAccess.Id(held) == data.Value<int>("gun"));
            if (ours)
            {
                body.rb.velocity -= direction * (cannon ? 6 : 2);
                body.eyeScareTime = 1;
                if (demolition && PlayerCamera.main != null && PlayerCamera.main.shaker != null)
                    PlayerCamera.main.shaker.Shake();
            }
        }
        private static bool Finite(float number) => !float.IsNaN(number) && !float.IsInfinity(number);
        internal static void Tick()
        {
            float now = Time.unscaledTime;
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var beam = Active[i];
                if (now >= beam.Until)
                {
                    if (beam.Line != null) { beam.Line.gameObject.SetActive(false); Available.Push(beam.Line); }
                    Active.RemoveAt(i);
                    continue;
                }
                if (beam.Line != null)
                {
                    float t = Mathf.Clamp01((now - beam.Started) / Mathf.Max(0.001f, beam.Until - beam.Started));
                    float fade = 1f - t;
                    float widthScale = 1f - 0.55f * t;
                    beam.Line.startWidth = beam.StartWidth * widthScale;
                    beam.Line.endWidth = beam.EndWidth * widthScale;
                    beam.Line.startColor = new Color(beam.StartColor.r, beam.StartColor.g, beam.StartColor.b, beam.StartColor.a * fade);
                    beam.Line.endColor = new Color(beam.EndColor.r, beam.EndColor.g, beam.EndColor.b, beam.EndColor.a * fade);
                }
            }
            for (int i = PendingSounds.Count - 1; i >= 0; i--)
            {
                var sound = PendingSounds[i];
                if (now < sound.At) continue;
                Sound.Play(sound.Name, sound.Position, pitchShift: sound.PitchShift);
                PendingSounds.RemoveAt(i);
            }
        }
        internal static void Dispose()
        {
            foreach (var beam in Active) if (beam.Line != null) UnityEngine.Object.Destroy(beam.Line.gameObject);
            foreach (var line in Available) if (line != null) UnityEngine.Object.Destroy(line.gameObject);
            Active.Clear(); Available.Clear(); PendingSounds.Clear();
            if (_material != null) UnityEngine.Object.Destroy(_material);
            _material = null;
        }
    }
}
