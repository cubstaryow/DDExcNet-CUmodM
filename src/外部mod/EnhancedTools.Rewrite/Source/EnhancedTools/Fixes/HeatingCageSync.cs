using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using CUCoreLib.Networking;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace EnhancedTools.Fixes;

/// <summary>
/// 加热笼开关的联机确认。保留原生使用流程（不做第二次 Toggle）；客机只向主机查询最终布尔状态，
/// 主机广播的通知只会触发查询，从不直接改状态，主机也不接受客机上报的开关值。
/// 频道与消息格式沿用原 ET-Fix（v1），稳定时不轮询、不扫描全场、不发送完整快照。
/// </summary>
internal static class HeatingCageSync
{
	internal readonly struct CageKey : IEquatable<CageKey>
	{
		internal readonly ushort Id;

		internal readonly byte Version;

		internal CageKey(ushort id, byte version)
		{
			Id = id;
			Version = version;
		}

		public bool Equals(CageKey other) => Id == other.Id && Version == other.Version;

		public override bool Equals(object obj) => obj is CageKey key && Equals(key);

		public override int GetHashCode() => Id | (Version << 16);
	}

	private const string GetChannel = "cagefix.state.get.v1";

	private const string NoticeChannel = "cagefix.state.notice.v1";

	private const int Batch = 128;

	private const float RequestInterval = 0.5f;

	private const float ReplyTimeout = 3f;

	private const int MaxAttempts = 3;

	private static bool _ready;
	internal static bool Ready => _ready;

	private static Type _trackerType;

	private static PropertyInfo _clientManager, _serverManager;

	private static FieldInfo _syncInfo, _id, _version, _go;

	private static object _connection;

	private static WorldGeneration _world;

	private static int _layer, _generation;

	private static string _nonce;

	private static float _nextRequest, _deadline, _noticeAt, _lastNotice = -10f;

	private static bool _hostDirty, _applying;

	private static bool Enabled => _ready && FixSettings.Enabled;

	private static bool Server => MultiplayerBridge.IsServer;

	private static bool Client => MultiplayerBridge.IsClient && !Server;

	/// <summary>Together 未安装或接口不匹配时不启用，加热笼其余修复照常工作。</summary>
	internal static void Install()
	{
		try
		{
			if (!Chainloader.PluginInfos.ContainsKey("CasualtiesMP"))
			{
				return;
			}
			Type net = AccessTools.TypeByName("Together.Net");
			Type info = AccessTools.TypeByName("Together.SyncInfo");
			_trackerType = AccessTools.TypeByName("Together.SyncInfoGameObjectTracker");
			_clientManager = AccessTools.Property(net, "ClientEntityManager");
			_serverManager = AccessTools.Property(net, "ServerEntityManager");
			_syncInfo = AccessTools.Field(_trackerType, "syncInfo");
			_id = AccessTools.Field(info, "Id");
			_version = AccessTools.Field(info, "Version");
			_go = AccessTools.Field(info, "go");
			if (_trackerType == null || _clientManager == null || _serverManager == null || _syncInfo == null || _id == null || _version == null || _go == null)
			{
				throw new MissingMemberException("Together 物品同步接口不匹配");
			}
			MultiplayerBridge.RegisterServerHandler(GetChannel, Read);
			MultiplayerBridge.RegisterClientHandler(NoticeChannel, OnNotice);
			_ready = true;
		}
		catch (Exception ex)
		{
			_ready = false;
			FixSettings.Warn(ex, "加热笼联机确认不可用");
		}
	}

	private static CageKey? Identity(HeatingCageFire fire)
	{
		if (fire == null || fire.Item == null)
		{
			return null;
		}
		if (fire.SyncTracker == null)
		{
			fire.SyncTracker = fire.Item.GetComponent(_trackerType);
		}
		if (fire.SyncTracker == null)
		{
			return null;
		}
		object binding = _syncInfo.GetValue(fire.SyncTracker);
		if (binding == null || (_go.GetValue(binding) as GameObject) != fire.Item.gameObject)
		{
			return null;
		}
		ushort id = Convert.ToUInt16(_id.GetValue(binding));
		return id == 0 ? null : new CageKey(id, Convert.ToByte(_version.GetValue(binding)));
	}

	internal static void Changed(HeatingCageFire fire)
	{
		if (!Enabled || _applying || fire == null)
		{
			return;
		}
		fire.NeedsSync = true;
		fire.SyncAttempts = 0;
		if (Server)
		{
			if (!_hostDirty)
			{
				_noticeAt = Time.unscaledTime + 0.15f;
			}
			_hostDirty = true;
		}
		else if (Client)
		{
			// 本地刚切换过：在途的旧回复不能撤销这次操作。
			_nonce = null;
		}
	}

	private static void OnNotice(JToken ignored)
	{
		try
		{
			if (!Enabled || !Client || Time.unscaledTime - _lastNotice < RequestInterval)
			{
				return;
			}
			_lastNotice = Time.unscaledTime;
			foreach (HeatingCageFire fire in HeatingCageFire.All)
			{
				if (fire != null)
				{
					fire.NeedsSync = true;
					fire.SyncAttempts = 0;
				}
			}
		}
		catch (Exception ex)
		{
			FixSettings.Debug("加热笼状态通知已忽略：" + ex.Message);
		}
	}

	private static JToken Read(JToken request)
	{
		try
		{
			if (!Server)
			{
				return new JObject();
			}
			Dictionary<CageKey, HeatingCageFire> lookup = new Dictionary<CageKey, HeatingCageFire>();
			foreach (HeatingCageFire fire in HeatingCageFire.All)
			{
				CageKey? key = Identity(fire);
				if (key.HasValue)
				{
					lookup[key.Value] = fire;
				}
			}
			return Reply(request, Enabled, key => lookup.TryGetValue(key, out HeatingCageFire fire) && fire != null ? (bool?)fire.Active : null);
		}
		catch (Exception ex)
		{
			FixSettings.Debug("主机加热笼状态查询失败：" + ex.Message);
			return new JObject();
		}
	}

	internal static void Tick()
	{
		if (!Enabled || !MultiplayerBridge.IsRunning)
		{
			if (_connection != null || _nonce != null)
			{
				Reset();
			}
			return;
		}
		WorldGeneration world = WorldGeneration.world;
		object connection = (Server ? _serverManager : _clientManager).GetValue(null);
		int layer = world != null ? world.biomeDepth : int.MinValue;
		if (!ReferenceEquals(connection, _connection) || _world != world || _layer != layer)
		{
			Reset();
			_connection = connection;
			_world = world;
			_layer = layer;
		}
		if (connection == null || world == null || !world.worldExists || world.generatingWorld)
		{
			return;
		}
		float now = Time.unscaledTime;
		if (Server)
		{
			if (_hostDirty && now >= _noticeAt)
			{
				_hostDirty = false;
				MultiplayerBridge.Broadcast(NoticeChannel, new JObject { ["version"] = 1 }, includeHost: false, reliable: true);
			}
			return;
		}
		if (!Client)
		{
			return;
		}
		foreach (HeatingCageFire fire in HeatingCageFire.All)
		{
			if (fire == null)
			{
				continue;
			}
			CageKey? key = Identity(fire);
			if (!Nullable.Equals(key, fire.SyncKey))
			{
				fire.SyncKey = key;
				fire.NeedsSync = true;
				fire.SyncAttempts = 0;
			}
		}
		if ((_nonce != null && now < _deadline) || now < _nextRequest)
		{
			return;
		}
		_nonce = null;
		HeatingCageFire[] selected = HeatingCageFire.All.Where(f => f != null && f.SyncKey.HasValue && f.NeedsSync && f.SyncAttempts < MaxAttempts).Take(Batch).ToArray();
		if (selected.Length == 0)
		{
			return;
		}
		HashSet<CageKey> expected = new HashSet<CageKey>(selected.Select(f => f.SyncKey.Value));
		Dictionary<HeatingCageFire, CageKey> leases = selected.ToDictionary(f => f, f => f.SyncKey.Value);
		string nonce = _nonce = Guid.NewGuid().ToString("N");
		int generation = _generation;
		_deadline = now + ReplyTimeout;
		_nextRequest = now + RequestInterval;
		foreach (HeatingCageFire fire in selected)
		{
			fire.SyncAttempts++;
		}
		bool sent = MultiplayerBridge.RequestServer(GetChannel, Request(nonce, expected), response => OnReply(response, nonce, generation, expected, selected, leases), reliable: true);
		if (!sent)
		{
			_nonce = null;
		}
	}

	private static void OnReply(JToken response, string nonce, int generation, HashSet<CageKey> expected, HeatingCageFire[] selected, Dictionary<HeatingCageFire, CageKey> leases)
	{
		try
		{
			// 只接受本次连接、本次世界/层、本次请求的回复。
			if (!Enabled || !Client || generation != _generation || nonce != _nonce || !ReferenceEquals(_clientManager.GetValue(null), _connection) || _world != WorldGeneration.world || _world == null || !_world.worldExists || _world.generatingWorld || _world.biomeDepth != _layer)
			{
				return;
			}
			_nonce = null;
			if (!ParseReply(response, nonce, expected, out Dictionary<CageKey, bool> values, out bool hostEnabled))
			{
				return;
			}
			_applying = true;
			try
			{
				foreach (HeatingCageFire fire in selected)
				{
					if (fire == null || !Nullable.Equals(Identity(fire), (CageKey?)leases[fire]) || !Nullable.Equals(fire.SyncKey, (CageKey?)leases[fire]))
					{
						continue;
					}
					if (!hostEnabled)
					{
						fire.NeedsSync = false;
					}
					else if (values.TryGetValue(fire.SyncKey.Value, out bool on))
					{
						fire.SetFromAuthority(on);
						fire.NeedsSync = false;
					}
				}
			}
			finally
			{
				_applying = false;
			}
		}
		catch (Exception ex)
		{
			FixSettings.Debug("主机加热笼状态回复已忽略：" + ex.Message);
		}
	}

	internal static void Reset()
	{
		_generation++;
		_connection = null;
		_world = null;
		_nonce = null;
		_nextRequest = 0f;
		_hostDirty = false;
		foreach (HeatingCageFire fire in HeatingCageFire.All)
		{
			if (fire != null)
			{
				fire.NeedsSync = true;
				fire.SyncAttempts = 0;
				fire.SyncKey = null;
			}
		}
		if (Enabled && MultiplayerBridge.IsRunning && Server)
		{
			_hostDirty = true;
			_noticeAt = Time.unscaledTime + 0.15f;
		}
	}

	// ---- 消息格式：严格校验，任何异常项都使整条消息作废 ----

	private static bool ParseKey(JToken value, out CageKey key)
	{
		key = default;
		if (!(value is JObject) || value["id"]?.Type != JTokenType.Integer || value["version"]?.Type != JTokenType.Integer)
		{
			return false;
		}
		if (!long.TryParse(value["id"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long id) || !long.TryParse(value["version"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long version))
		{
			return false;
		}
		if (id <= 0 || id > ushort.MaxValue || version < 0 || version > byte.MaxValue)
		{
			return false;
		}
		key = new CageKey((ushort)id, (byte)version);
		return true;
	}

	private static JObject Request(string nonce, IEnumerable<CageKey> keys)
	{
		JArray array = new JArray();
		foreach (CageKey key in keys)
		{
			array.Add(new JObject
			{
				["id"] = key.Id,
				["version"] = key.Version
			});
		}
		return new JObject
		{
			["nonce"] = nonce,
			["items"] = array
		};
	}

	/// <summary>只读查询：主机从不应用客机提供的开关值。</summary>
	private static JObject Reply(JToken request, bool enabled, Func<CageKey, bool?> read)
	{
		if (!(request is JObject) || request["nonce"]?.Type != JTokenType.String || !Guid.TryParseExact(request.Value<string>("nonce"), "N", out _) || !(request["items"] is JArray items) || items.Count > Batch)
		{
			return new JObject();
		}
		JArray array = new JArray();
		HashSet<CageKey> seen = new HashSet<CageKey>();
		foreach (JToken entry in items)
		{
			if (!ParseKey(entry, out CageKey key) || !seen.Add(key))
			{
				return new JObject();
			}
			bool? on = enabled ? read(key) : null;
			if (on.HasValue)
			{
				array.Add(new JObject
				{
					["id"] = key.Id,
					["version"] = key.Version,
					["on"] = on.Value
				});
			}
		}
		return new JObject
		{
			["nonce"] = request.Value<string>("nonce"),
			["enabled"] = enabled,
			["items"] = array
		};
	}

	private static bool ParseReply(JToken response, string nonce, ISet<CageKey> expected, out Dictionary<CageKey, bool> states, out bool enabled)
	{
		states = new Dictionary<CageKey, bool>();
		enabled = false;
		if (!(response is JObject) || response["nonce"]?.Type != JTokenType.String || response.Value<string>("nonce") != nonce || response["enabled"]?.Type != JTokenType.Boolean || !(response["items"] is JArray items) || items.Count > Batch)
		{
			return false;
		}
		enabled = response.Value<bool>("enabled");
		if (!enabled && items.Count != 0)
		{
			return false;
		}
		foreach (JToken entry in items)
		{
			if (!ParseKey(entry, out CageKey key) || !expected.Contains(key) || entry["on"]?.Type != JTokenType.Boolean || states.ContainsKey(key))
			{
				return false;
			}
			states.Add(key, entry.Value<bool>("on"));
		}
		return true;
	}
}
