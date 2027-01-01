using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace EmbeddedShrapnelOverhaul
{
    internal struct ShardPieceView
    {
        internal RectTransform Piece;
        internal MaterialKind Kind;

        internal ShardPieceView(RectTransform piece, MaterialKind kind)
        {
            Piece = piece;
            Kind = kind;
        }
    }

    /// <summary>
    /// Per-limb extraction layout from the host's active ShrapnelMinigameSession: one byte per host
    /// session object index (0..total-1): material kind 0..3 for a live piece, kind + PulledOffset
    /// (4..7) for a pulled piece that is still visible above the extraction line, or NoPiece (0xFF)
    /// for a slot that never held a piece. Together synchronises positions by the same object index;
    /// this book supplies the matching sprites to every client, including a late opener like guest B
    /// who opens the same limb's minigame while guest A already has it open.
    /// </summary>
    internal static class ExtractLayoutBook
    {
        internal const byte NoPiece = 255;
        internal const byte PulledOffset = 4;
        private static readonly Dictionary<Limb, byte[]> Layouts = new Dictionary<Limb, byte[]>();

        /// <summary>Decodes one layout byte: 0..3 = live kind, 4..7 = pulled kind (kind - 4).</summary>
        internal static bool TryKind(byte raw, out MaterialKind kind, out bool live)
        {
            live = raw <= (byte)MaterialKind.Stalactite;
            int value = live ? raw : raw - PulledOffset;
            if (value < 0 || value > (int)MaterialKind.Stalactite)
            {
                kind = default(MaterialKind);
                return false;
            }
            kind = (MaterialKind)value;
            return true;
        }

        internal static void Set(Limb limb, byte[] layout)
        {
            if (limb != null && layout != null) Layouts[limb] = layout;
        }

        internal static bool TryGet(Limb limb, out byte[] layout)
        {
            layout = null;
            return limb != null && Layouts.TryGetValue(limb, out layout) && layout != null;
        }

        internal static void Clear(Limb limb)
        {
            if (limb != null) Layouts.Remove(limb);
        }

        internal static void PruneDead()
        {
            if (Layouts.Count == 0) return;
            var dead = new List<Limb>();
            foreach (var entry in Layouts)
            {
                if (entry.Key == null) dead.Add(entry.Key);
            }
            for (int i = 0; i < dead.Count; i++) Layouts.Remove(dead[i]);
        }
    }

    /// <summary>Remembers each piece's default sprite before any mod assignment, so Wood / fallback always resolves to the original sprite.</summary>
    internal static class ExtractionBases
    {
        private static readonly Dictionary<RectTransform, Sprite> Bases = new Dictionary<RectTransform, Sprite>();

        internal static void Remember(RectTransform piece)
        {
            if (piece == null) return;
            Image picture = piece.GetComponent<Image>();
            if (picture != null) Bases[piece] = picture.sprite;
        }

        internal static Sprite For(RectTransform piece, Sprite fallback)
        {
            Sprite stored;
            if (piece != null && Bases.TryGetValue(piece, out stored) && stored != null) return stored;
            return fallback;
        }

        internal static void PruneDead()
        {
            if (Bases.Count == 0) return;
            var dead = new List<RectTransform>();
            foreach (var entry in Bases)
            {
                if (entry.Key == null) dead.Add(entry.Key);
            }
            for (int i = 0; i < dead.Count; i++) Bases.Remove(dead[i]);
        }
    }

    /// <summary>Remembers the visible shard sprites of the currently open extraction minigame.</summary>
    internal static class ExtractionViewBook
    {
        private static readonly Dictionary<ShrapnelMinigame, List<ShardPieceView>> Active =
            new Dictionary<ShrapnelMinigame, List<ShardPieceView>>();

        internal static void Store(ShrapnelMinigame game, List<ShardPieceView> pieces)
        {
            if (game != null) Active[game] = pieces ?? new List<ShardPieceView>();
        }

        internal static bool TryRead(ShrapnelMinigame game, out List<ShardPieceView> pieces)
        {
            return Active.TryGetValue(game, out pieces);
        }

        internal static void Forget(ShrapnelMinigame game)
        {
            if (game != null) Active.Remove(game);
        }

        internal static void PurgeDead()
        {
            if (Active.Count == 0) return;
            MinigameBase currentBase = Minigame.game;
            ShrapnelMinigame current = currentBase != null ? currentBase.currentMinigame as ShrapnelMinigame : null;
            var dead = new List<ShrapnelMinigame>();
            foreach (var entry in Active)
            {
                if (entry.Key == null || entry.Key != current) dead.Add(entry.Key);
            }
            for (int i = 0; i < dead.Count; i++) Active.Remove(dead[i]);
        }
    }

    /// <summary>
    /// The vanilla extraction minigame builds five piece objects. This hook grows the pool to the
    /// limb's shard count (always to the cap while online, so an early/late host state can never index
    /// past the lists), lays the visible pieces out like the host session, parks the rest far above
    /// the screen, and assigns the recorded shard sprites.
    /// </summary>
    [HarmonyPatch(typeof(ShrapnelMinigame), "Start")]
    internal static class ExtractionStartHook
    {
        private static readonly FieldInfo PiecesField = AccessTools.Field(typeof(ShrapnelMinigame), "objects");
        private static readonly FieldInfo LimbField = AccessTools.Field(typeof(ShrapnelMinigame), "limb");

        [HarmonyPostfix]
        private static void After(ShrapnelMinigame __instance)
        {
            if (Minigame.game == null || Minigame.game.spawnedMiniGame == null) return;

            Limb limb = LimbField != null ? LimbField.GetValue(__instance) as Limb : null;
            var pool = PiecesField != null ? PiecesField.GetValue(__instance) as List<RectTransform> : null;
            if (limb == null || pool == null || pool.Count == 0) return;

            int templateTotal = pool.Count;
            int wanted = Math.Max(0, Math.Min(limb.shrapnel, LimbInventory.MaxShards));
            if (ShardOverhaulPlugin.VerboseLog)
            {
                ShardOverhaulPlugin.LogInfo("[ESO] extraction open shrapnel=" + limb.shrapnel + " pieces=" + pool.Count);
            }

            int templateShown = Math.Min(templateTotal, wanted);
            int templateOff = Math.Max(0, templateTotal - templateShown);
            int firstShown = templateOff;
            bool online = ShardHub.InSession;

            GrowPool(pool, online ? LimbInventory.MaxShards : wanted);
            for (int i = 0; i < pool.Count; i++) ExtractionBases.Remember(pool[i]);
            if (online)
            {
                try
                {
                    TogetherGateway.GrowClientOwnerList(Math.Max(pool.Count, LimbInventory.MaxShards));
                }
                catch (Exception error)
                {
                    ShardOverhaulPlugin.LogWarn("[ESO] owner slots grow failed: " + error.Message);
                }
            }

            ScatterVisible(pool, firstShown, wanted, templateOff, templateShown);
            HideOffscreen(pool, firstShown, firstShown + wanted);

            List<MaterialKind> kinds = LimbInventory.ReadKinds(limb, wanted);
            var bindings = new List<ShardPieceView>(wanted);
            bool prosthetic = limb.prostheticInfo.hasProsthetic;
            for (int i = firstShown; i < firstShown + wanted && i < pool.Count; i++)
            {
                RectTransform piece = pool[i];
                if (piece == null) continue;
                Image picture = piece.GetComponent<Image>();
                if (picture == null) continue;

                int slot = i - firstShown;
                MaterialKind kind = slot < kinds.Count ? kinds[slot] : MaterialKind.Metal;
                if (!prosthetic) picture.sprite = LimbInventory.PickSprite(kind, ExtractionBases.For(piece, picture.sprite));
                bindings.Add(new ShardPieceView(piece, kind));
            }
            ExtractionViewBook.Store(__instance, bindings);

            // A guest opening the same limb's minigame while another guest already has it open must not
            // trust its local flat ledger or its local count to pick which object gets which kind. If the
            // host layout for this limb is already known, apply its per-index kinds immediately; later
            // layout packets (and ExtractionTickHook) keep it up to date. Together's own location packets
            // drive the positions by the very same object index.
            byte[] knownLayout;
            if (online && ExtractLayoutBook.TryGet(limb, out knownLayout))
            {
                ApplyLayoutSprites(pool, knownLayout, prosthetic);
                HideOutsideLayout(pool, knownLayout);
            }
        }

        /// <summary>
        /// Hides only pool objects that have no slot in the host layout at all (our extra clones beyond
        /// the host session's list). In-layout NoPiece slots are deliberately left to Together's location
        /// sync: a pulled shard stays visible above the extraction line in vanilla, and the host's initial
        /// hidden slots are already parked far off-screen by Together. Re-writing them to y=9000 every
        /// frame fights the 0.065s location packets: every packet looks like a position change, so
        /// Together's audio postfix keeps the pulling sound at full volume even after release, and a late
        /// opener whose live indices were outside its local fallback range could get a zero-visible first
        /// frame and be closed immediately by the vanilla count.
        /// </summary>
        internal static void HideOutsideLayout(List<RectTransform> pool, byte[] layout)
        {
            if (pool == null || layout == null) return;
            int n = layout.Length;
            for (int i = n; i < pool.Count; i++)
            {
                RectTransform piece = pool[i];
                if (piece == null) continue;
                Vector2 at = piece.anchoredPosition;
                piece.anchoredPosition = new Vector2(at.x, 9000f);
            }
        }

        internal static void ApplyLayoutSprites(List<RectTransform> pool, byte[] layout, bool prosthetic)
        {
            if (pool == null || layout == null) return;
            int n = Math.Min(pool.Count, layout.Length);
            for (int i = 0; i < n; i++)
            {
                MaterialKind kind;
                bool live;
                if (!ExtractLayoutBook.TryKind(layout[i], out kind, out live)) continue;
                RectTransform piece = pool[i];
                if (piece == null) continue;
                if (prosthetic) continue;
                Image picture = piece.GetComponent<Image>();
                if (picture != null) picture.sprite = LimbInventory.PickSprite(kind, ExtractionBases.For(piece, picture.sprite));
            }
        }

        private static void GrowPool(List<RectTransform> pool, int wanted)
        {
            if (wanted <= pool.Count) return;
            int seedCount = pool.Count;
            while (pool.Count < wanted)
            {
                RectTransform template = pool[pool.Count % seedCount];
                if (template == null) break;
                GameObject copyObject = UnityEngine.Object.Instantiate(template.gameObject, template.parent);
                copyObject.name = template.gameObject.name + "_eso_extra_" + pool.Count;
                RectTransform copy = copyObject.GetComponent<RectTransform>();
                copy.SetSiblingIndex(template.GetSiblingIndex());
                copy.position = template.position + (Vector3)(UnityEngine.Random.insideUnitCircle * 20f);
                copy.localScale = template.localScale;
                pool.Add(copy);
            }
        }

        private static void ScatterVisible(List<RectTransform> pool, int firstShown, int shownCount,
            int templateOff, int templateShown)
        {
            if (shownCount <= 0 || templateShown <= 0) return;

            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            int templateEnd = templateOff + templateShown;
            for (int i = templateOff; i < templateEnd && i < pool.Count; i++)
            {
                Vector2 at = pool[i].anchoredPosition;
                if (at.x < minX) minX = at.x;
                if (at.x > maxX) maxX = at.x;
                if (at.y < minY) minY = at.y;
                if (at.y > maxY) maxY = at.y;
            }

            float xLow = minX - 15f;
            float xHigh = maxX + 15f;
            float yLow = minY - 10f;
            float yHigh = maxY + 10f;
            int shownEnd = firstShown + shownCount;
            for (int i = firstShown; i < shownEnd && i < pool.Count; i++)
            {
                pool[i].anchoredPosition = new Vector2(UnityEngine.Random.Range(xLow, xHigh), UnityEngine.Random.Range(yLow, yHigh));
            }
        }

        private static void HideOffscreen(List<RectTransform> pool, int shownStart, int shownEnd)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (i >= shownStart && i < shownEnd) continue;
                RectTransform piece = pool[i];
                if (piece == null) continue;
                Vector2 at = piece.anchoredPosition;
                piece.anchoredPosition = new Vector2(at.x, 9000f);
            }
        }
    }

    /// <summary>Recounts remaining pieces after ShrapnelMinigame.Update and trims the ledger.</summary>
    [HarmonyPatch(typeof(ShrapnelMinigame), "Update")]
    internal static class ExtractionTickHook
    {
        private static readonly FieldInfo PiecesField = AccessTools.Field(typeof(ShrapnelMinigame), "objects");
        private static readonly FieldInfo LimbField = AccessTools.Field(typeof(ShrapnelMinigame), "limb");

        [HarmonyPostfix]
        private static void After(ShrapnelMinigame __instance)
        {
            Limb limb = LimbField != null ? LimbField.GetValue(__instance) as Limb : null;
            var pool = PiecesField != null ? PiecesField.GetValue(__instance) as List<RectTransform> : null;
            List<ShardPieceView> bindings;
            if (limb == null || pool == null || !ExtractionViewBook.TryRead(__instance, out bindings)) return;

            if (ShardHub.InSession)
            {
                // Online, the host owns limb.shrapnel and the material ledger. Rebuild the local view from
                // the host session layout (per object index) and never write the local view back to the limb:
                // doing so would fight the host snapshots and give a late-opening guest B different kinds.
                byte[] layout;
                if (ExtractLayoutBook.TryGet(limb, out layout))
                {
                    bool prosthetic = limb.prostheticInfo.hasProsthetic;
                    ExtractionStartHook.HideOutsideLayout(pool, layout);
                    int n = Math.Min(pool.Count, layout.Length);
                    var live = new List<ShardPieceView>();
                    for (int i = 0; i < n; i++)
                    {
                        byte raw = layout[i];
                        MaterialKind kind;
                        bool liveSlot;
                        if (!ExtractLayoutBook.TryKind(raw, out kind, out liveSlot)) continue;
                        RectTransform piece = pool[i];
                        if (piece == null) continue;
                        if (!prosthetic)
                        {
                            Image picture = piece.GetComponent<Image>();
                            if (picture != null) picture.sprite = LimbInventory.PickSprite(kind, ExtractionBases.For(piece, picture.sprite));
                        }
                        // 4..7 are pulled pieces: give them their kind sprite too, but never count them as live.
                        if (liveSlot && piece.anchoredPosition.y < 34f) live.Add(new ShardPieceView(piece, kind));
                    }
                    ExtractionViewBook.Store(__instance, live);
                }
                if (limb.shrapnel == 0) ExtractionViewBook.Forget(__instance);
                return;
            }

            float cutoff = 35f; // vanilla singleplayer counts with 35
            var left = new List<MaterialKind>(bindings.Count);
            for (int i = 0; i < bindings.Count; i++)
            {
                ShardPieceView item = bindings[i];
                if (item.Piece != null && item.Piece.anchoredPosition.y < cutoff) left.Add(item.Kind);
            }
            LimbInventory.ReplaceKinds(limb, left);
            if (limb.shrapnel == 0) ExtractionViewBook.Forget(__instance);
        }
    }

    /// <summary>Drops the sprite record as soon as any minigame ends.</summary>
    [HarmonyPatch(typeof(MinigameBase), nameof(MinigameBase.EndMinigame))]
    internal static class ExtractionEndHook
    {
        private static readonly FieldInfo LimbField = AccessTools.Field(typeof(ShrapnelMinigame), "limb");

        [HarmonyPrefix]
        private static void Before(MinigameBase __instance)
        {
            try
            {
                Minigame running = __instance != null ? __instance.currentMinigame : null;
                ShrapnelMinigame extraction = running as ShrapnelMinigame;
                if (extraction != null)
                {
                    ExtractionViewBook.Forget(extraction);
                    Limb limb = LimbField != null ? LimbField.GetValue(extraction) as Limb : null;
                    ExtractLayoutBook.Clear(limb);
                }
            }
            catch
            {
                // Bookkeeping must never break the end of a minigame.
            }
        }
    }
}
