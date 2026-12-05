using System;
using CUCoreLib.Networking;
using EnhancedTools.Rewrite;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace EnhancedTools;

/// <summary>主机把扳手维修结果广播给客机：发起者看到提示，附近玩家听到音效。只携带结果，不携带任何可被采信的状态。</summary>
internal static class WrenchRepairSync
{
	private const string Channel = "enhancedtools.wrench.result.v1";

	private const float ExpectWindow = 5f;

	private static ushort _expectedWrench;

	private static float _expectedUntil;

	internal static void Install()
	{
		MultiplayerBridge.RegisterClientHandler(Channel, OnResult);
	}

	internal static void Expect(Item wrench)
	{
		MultiplayerAuthority.TryGetItemId(wrench, out _expectedWrench);
		_expectedUntil = Time.unscaledTime + ExpectWindow;
	}

	internal static void Report(Body combiner, Item wrench, RefittedWrenchRepairScript.Result result)
	{
		if (result.Outcome == RefittedWrenchRepairScript.Outcome.Invalid)
		{
			return;
		}
		Vector2 position = wrench != null ? (Vector2)wrench.transform.position : Vector2.zero;
		RefittedWrenchRepairScript.ShowFeedback(result, position, MultiplayerAuthority.IsLocalBody(combiner));
		if (!MultiplayerAuthority.IsRunning)
		{
			return;
		}
		MultiplayerAuthority.TryGetItemId(wrench, out ushort id);
		MultiplayerBridge.Broadcast(Channel, new JObject
		{
			["w"] = id,
			["o"] = (int)result.Outcome,
			["r"] = result.RepairedPercent,
			["c"] = result.CostPercent,
			["x"] = position.x,
			["y"] = position.y
		}, includeHost: false, reliable: true);
	}

	private static void OnResult(JToken payload)
	{
		try
		{
			if (!(payload is JObject data) || MultiplayerAuthority.CanSimulate)
			{
				return;
			}
			int outcome = data.Value<int?>("o") ?? 0;
			if (outcome < 1 || outcome > 3)
			{
				return;
			}
			ushort id = (ushort)Mathf.Clamp(data.Value<int?>("w") ?? 0, 0, ushort.MaxValue);
			bool mine = Time.unscaledTime <= _expectedUntil && (id == 0 || _expectedWrench == 0 || id == _expectedWrench);
			if (mine)
			{
				_expectedUntil = 0f;
			}
			var result = new RefittedWrenchRepairScript.Result((RefittedWrenchRepairScript.Outcome)outcome, Mathf.Clamp(data.Value<int?>("r") ?? 0, 0, 100), Mathf.Clamp(data.Value<int?>("c") ?? 0, 0, 100));
			Vector2 position = new Vector2(data.Value<float?>("x") ?? 0f, data.Value<float?>("y") ?? 0f);
			RefittedWrenchRepairScript.ShowFeedback(result, position, mine);
		}
		catch (Exception ex)
		{
			Plugin.Logger.LogWarning("[扳手维修] 主机结果已忽略：" + ex.Message);
		}
	}
}
