using System.Collections.Generic;
using CUCoreLib.Helpers;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>
    /// Grants CharacterDefinition.StartingItems once on a fresh run (authority peer only). Deferred until the
    /// spawned Body has inventory slots; never runs for restored saves and never grants on every tick.
    /// </summary>
    public static class CharacterLoadout
    {
        private sealed class Pending
        {
            internal Body Body;
            internal List<CharacterStartItem> Items;
            internal float Deadline;
            internal float NextCheck;
        }

        private static readonly List<Pending> Queue = new List<Pending>();
        private static readonly HashSet<string> Logged = new HashSet<string>();

        internal static void QueueFor(Body body, CharacterDefinition definition)
        {
            if (body == null || definition == null || definition.StartingItems == null || definition.StartingItems.Count == 0) return;
            if (!CharacterRuntime.IsAuthoritative()) return;
            var items = new List<CharacterStartItem>();
            foreach (var item in definition.StartingItems)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Id) || item.Count <= 0) continue;
                items.Add(item);
            }
            if (items.Count == 0) return;
            Queue.Add(new Pending { Body = body, Items = items, Deadline = Time.unscaledTime + 15f });
        }

        internal static void Cancel(Body body)
        {
            if (body == null) return;
            for (int i = Queue.Count - 1; i >= 0; i--)
                if (ReferenceEquals(Queue[i].Body, body)) Queue.RemoveAt(i);
        }

        internal static void Tick()
        {
            if (Queue.Count == 0) return;
            for (int i = Queue.Count - 1; i >= 0; i--)
            {
                var pending = Queue[i];
                var body = pending.Body;
                if (body == null || !CharacterRuntime.IsAuthoritative())
                {
                    Queue.RemoveAt(i);
                    continue;
                }
                if (Time.unscaledTime < pending.NextCheck) continue;
                pending.NextCheck = Time.unscaledTime + 0.25f;
                if (body.slots == null || body.slots.Length == 0 || !CharacterRuntime.IsBodySyncReady(body))
                {
                    if (Time.unscaledTime > pending.Deadline)
                    {
                        Queue.RemoveAt(i);
                        LogOnce("timeout-" + body.GetInstanceID(), "starting items skipped: body inventory never became ready.");
                    }
                    continue;
                }
                Queue.RemoveAt(i);
                foreach (var spec in pending.Items) Grant(body, spec);
            }
        }

        private static void Grant(Body body, CharacterStartItem spec)
        {
            int count = Mathf.Clamp(spec.Count, 1, 50);
            float condition = spec.Condition > 0f ? Mathf.Clamp01(spec.Condition) : 1f;
            for (int n = 0; n < count; n++)
            {
                try
                {
                    var go = CustomInstantiate.InstantiateReturn(spec.Id, body.transform.position + Vector3.up * 1.2f, Quaternion.identity, condition);
                    var item = go != null ? go.GetComponent<Item>() : null;
                    if (item == null)
                    {
                        if (go != null) Object.Destroy(go);
                        LogOnce("missing-" + spec.Id, "starting item '" + spec.Id + "' could not be created.");
                        break;
                    }
                    item.condition = condition;
                    body.AutoPickUpItem(item);
                    CharacterLibPlugin.Log?.LogInfo("[CUCharacterLib][Loadout] granted starting item '" + spec.Id + "' x" + count + " on '" + body.name + "'.");
                }
                catch (System.Exception ex)
                {
                    LogOnce("error-" + spec.Id, "starting item '" + spec.Id + "' grant failed: " + ex.GetBaseException().Message);
                    break;
                }
            }
        }

        private static void LogOnce(string key, string message)
        {
            if (Logged.Add(key)) CharacterLibPlugin.Log?.LogWarning("[CUCharacterLib][Loadout] " + message);
        }
    }
}
