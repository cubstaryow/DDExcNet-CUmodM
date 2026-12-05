using System;
using System.Collections.Generic;
using CUCoreLib.Networking;
using EnhancedTools.Rewrite;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace EnhancedTools;

/// <summary>
/// 渐进式止血带的联机可见性：主机在增减时广播当前全部止血带（通常只有几条），客机据此维护镜像，
/// 使所有玩家（含晚加入者）都能看到图标并发起“摘下”。客机发来的只有查询，主机不采信任何客机状态。
/// </summary>
internal static class TourniquetSync
{
	private const string ListChannel = "enhancedtools.tourniquet.list.v1";

	private const string GetChannel = "enhancedtools.tourniquet.get.v1";

	private const int MaxEntries = 256;

	private const float PredictionGrace = 2.5f;

	private static bool _hostDirty;

	private static float _broadcastAt;

	private static float _requestAt = -1f;

	private static bool _requestInFlight;
	private static int _requestGeneration, _requestAttempts;
	private static float _requestDeadline;

	private static WorldGeneration _world;

	private static int _layer = int.MinValue;

	private static bool _wasRunning;

	internal static void Install()
	{
		MultiplayerBridge.RegisterServerHandler(GetChannel, _ => MultiplayerAuthority.CanSimulate ? Capture() : new JObject());
		MultiplayerBridge.RegisterClientHandler(ListChannel, payload =>
		{
			try
			{
				if (!MultiplayerAuthority.CanSimulate)
				{
					Apply(payload);
				}
			}
			catch (Exception ex)
			{
				Plugin.Logger.LogWarning("[止血带] 主机列表已忽略：" + ex.Message);
			}
		});
	}

	/// <summary>主机：真实止血带增减后调用，合并为一次广播。</summary>
	internal static void Changed()
	{
		if (!MultiplayerAuthority.IsRunning || !MultiplayerAuthority.CanSimulate)
		{
			return;
		}
		if (!_hostDirty)
		{
			_broadcastAt = Time.unscaledTime + 0.2f;
		}
		_hostDirty = true;
	}

	/// <summary>客机：本地预测后稍后向主机核对。</summary>
	internal static void RequestSoon()
	{
		if (MultiplayerAuthority.IsClient)
		{
			_requestAttempts = 0;
			_requestAt = Time.unscaledTime + 1.5f;
		}
	}

	internal static void Tick()
	{
		bool running = MultiplayerAuthority.IsRunning && MultiplayerAuthority.IdentityReady;
		if (!running)
		{
			if (_wasRunning)
			{
				_requestGeneration++;
				ClearMirrors();
			}
			_requestInFlight = false;
			_requestAt = -1f;
			_wasRunning = false;
			_world = null;
			_hostDirty = false;
			return;
		}
		WorldGeneration world = WorldGeneration.world;
		int layer = world != null ? world.biomeDepth : int.MinValue;
		if (!_wasRunning || world != _world || layer != _layer)
		{
			_wasRunning = true;
			_world = world;
			_layer = layer;
			_requestGeneration++;
			_requestAttempts = 0;
			_requestInFlight = false;
			if (MultiplayerAuthority.CanSimulate)
			{
				Changed();
			}
			else
			{
				_requestAt = Time.unscaledTime + 1f;
			}
		}
		if (world == null || !world.worldExists || world.generatingWorld)
		{
			return;
		}
		float now = Time.unscaledTime;
		if (MultiplayerAuthority.CanSimulate)
		{
			if (_hostDirty && now >= _broadcastAt)
			{
				_hostDirty = false;
				MultiplayerBridge.Broadcast(ListChannel, Capture(), includeHost: false, reliable: true);
			}
			return;
		}
		if (_requestInFlight && now >= _requestDeadline)
		{
			_requestGeneration++;
			_requestInFlight = false;
			if (_requestAttempts < 3) _requestAt = now + 1f;
		}
		if (_requestAt >= 0f && now >= _requestAt && !_requestInFlight)
		{
			_requestAt = -1f;
			int generation = ++_requestGeneration;
			_requestAttempts++;
			_requestDeadline = now + 5f;
			_requestInFlight = true;
			bool sent = MultiplayerBridge.RequestServer(GetChannel, new JObject { ["v"] = 1 }, response =>
			{
				if (generation != _requestGeneration || !MultiplayerAuthority.IsClient ||
					WorldGeneration.world != world || world == null || world.biomeDepth != layer) return;
				_requestInFlight = false;
				try
				{
					if (!MultiplayerAuthority.CanSimulate)
					{
						Apply(response);
					}
				}
				catch (Exception ex)
				{
					Plugin.Logger.LogWarning("[止血带] 主机回复已忽略：" + ex.Message);
				}
			}, reliable: true);
			if (!sent && generation == _requestGeneration)
			{
				_requestInFlight = false;
				if (_requestAttempts < 3) _requestAt = now + 1f;
			}
		}
	}

	private static JObject Capture()
	{
		JArray items = new JArray();
		foreach (AdvancedTourniquetScript script in AdvancedTourniquetScript.All)
		{
			if (items.Count >= MaxEntries)
			{
				break;
			}
			if (script == null || script.Mirror || script.Limb == null || script.Limb.body == null)
			{
				continue;
			}
			int index = Array.IndexOf(script.Limb.body.limbs, script.Limb);
			if (index < 0 || !MultiplayerAuthority.TryGetBodyId(script.Limb.body, out ushort bodyId))
			{
				continue;
			}
			items.Add(new JObject
			{
				["b"] = bodyId,
				["l"] = index,
				["t"] = Mathf.Round(script.timeApplied)
			});
		}
		return new JObject
		{
			["v"] = 1,
			["items"] = items
		};
	}

	private static void Apply(JToken payload)
	{
		if (!(payload is JObject root) || root.Value<int?>("v") != 1 || !(root["items"] is JArray items) || items.Count > MaxEntries)
		{
			return;
		}
		HashSet<Limb> wanted = new HashSet<Limb>();
		foreach (JToken entry in items)
		{
			int body = entry.Value<int?>("b") ?? 0;
			int index = entry.Value<int?>("l") ?? -1;
			if (body <= 0 || body > ushort.MaxValue || index < 0)
			{
				continue;
			}
			Body target = MultiplayerAuthority.FindBody((ushort)body);
			if (target == null || target.limbs == null || index >= target.limbs.Length || target.limbs[index] == null)
			{
				continue;
			}
			Limb limb = target.limbs[index];
			wanted.Add(limb);
			AdvancedTourniquetScript script = limb.GetComponent<AdvancedTourniquetScript>();
			if (script == null)
			{
				script = limb.gameObject.AddComponent<AdvancedTourniquetScript>();
				script.Mirror = true;
			}
			if (script.Mirror)
			{
				script.timeApplied = Mathf.Max(0f, entry.Value<float?>("t") ?? script.timeApplied);
			}
		}
		float now = Time.unscaledTime;
		foreach (AdvancedTourniquetScript script in AdvancedTourniquetScript.All.ToArray())
		{
			if (script != null && script.Mirror && script.Limb != null && !wanted.Contains(script.Limb) && now - script.MirrorCreatedAt > PredictionGrace)
			{
				script.RemoveMirror();
			}
		}
	}

	private static void ClearMirrors()
	{
		foreach (AdvancedTourniquetScript script in AdvancedTourniquetScript.All.ToArray())
		{
			if (script != null && script.Mirror)
			{
				script.RemoveMirror();
			}
		}
	}
}
