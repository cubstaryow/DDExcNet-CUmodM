using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace EnhancedTools.Rewrite;

/// <summary>
/// Together（CasualtiesMP）的可选接入层：Together 是软依赖，所有成员都通过反射获取，未安装时一律按单机处理。
/// Together 5.5.6 中身体与物品状态（耐久、生命体征、肢体）由主机模拟并下发，客机只做预测与表现。
/// </summary>
internal static class MultiplayerAuthority
{
	private static Func<bool> running, server;

	private static MethodInfo toKnetid, fromKnetid;

	private static MethodInfo tryGetItem, tryGetBodyFromId;

	private static Type netBodyType, trackerType;

	private static PropertyInfo netBodyId, netBodyBody, netBodySync;

	private static FieldInfo trackerSync, syncId, syncGo;

	internal static bool Installed { get; private set; }

	internal static void Initialize()
	{
		var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "CasualtiesMP");
		if (assembly == null) return;
		var net = assembly.GetType("Together.Net", true);
		running = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), net.GetProperty("IsRunning").GetGetMethod());
		server = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), net.GetProperty("IsServer").GetGetMethod());
		Installed = true;
		try
		{
			const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
			Type knetid = assembly.GetType("Together.knetid", true);
			toKnetid = knetid.GetMethods(all).First(m => m.Name == "op_Implicit" && m.ReturnType == knetid && m.GetParameters()[0].ParameterType == typeof(ushort));
			fromKnetid = knetid.GetMethods(all).First(m => m.Name == "op_Implicit" && m.ReturnType == typeof(ushort));
			Type itemSync = assembly.GetType("Together.ItemSync", true);
			Type syncInfo = assembly.GetType("Together.SyncInfo", true);
			tryGetItem = itemSync.GetMethod("TryGetItem", all, null, new[] { knetid, syncInfo.MakeByRefType(), typeof(Item).MakeByRefType() }, null);
			netBodyType = assembly.GetType("Together.NetBody", true);
			netBodyId = netBodyType.GetProperty("netId", all);
			netBodyBody = netBodyType.GetProperty("body", all);
			netBodySync = netBodyType.GetProperty("syncBody", all);
			tryGetBodyFromId = netBodyType.GetMethod("TryGetNetBodyFromId", all, null, new[] { knetid, netBodyType.MakeByRefType() }, null);
			trackerType = assembly.GetType("Together.SyncInfoGameObjectTracker", true);
			trackerSync = trackerType.GetField("syncInfo", all);
			syncId = FindField(syncInfo, "Id");
			syncGo = syncInfo.GetField("go", all);
			if (tryGetItem == null || netBodyId == null || netBodyBody == null || netBodySync == null || tryGetBodyFromId == null || trackerSync == null || syncId == null || syncGo == null)
			{
				throw new MissingMemberException("Together 身份接口不完整");
			}
		}
		catch (Exception ex)
		{
			toKnetid = null;
			EnhancedTools.Plugin.Logger?.LogWarning("[联机] Together 物品/身体身份接口不可用，相关主机确认功能将停用：" + ex.Message);
		}
	}

	private static FieldInfo FindField(Type type, string name)
	{
		for (Type t = type; t != null; t = t.BaseType)
		{
			FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
			if (f != null) return f;
		}
		return null;
	}

	/// <summary>联机进行中。</summary>
	internal static bool IsRunning => running != null && running();

	/// <summary>联机客机（非主机）。</summary>
	internal static bool IsClient => IsRunning && !server();

	/// <summary>单机或联机主机：负责产生真实结果（耐久、生命体征、生成物品、伤害）。</summary>
	internal static bool CanSimulate => running == null || !running() || server();

	/// <summary>身份接口可用（可以用物品/身体网络 id 互相定位）。</summary>
	internal static bool IdentityReady => toKnetid != null;

	internal static bool IsLocalBody(Body body) => body != null && PlayerCamera.main != null && PlayerCamera.main.body == body;

	internal static bool TryGetItemId(Item item, out ushort id)
	{
		id = 0;
		if (!IdentityReady || item == null) return false;
		Component tracker = item.GetComponent(trackerType);
		if (tracker == null) return false;
		object info = trackerSync.GetValue(tracker);
		if (info == null || (syncGo.GetValue(info) as GameObject) != item.gameObject) return false;
		id = Convert.ToUInt16(syncId.GetValue(info));
		return id != 0;
	}

	internal static Item FindItem(ushort id)
	{
		if (!IdentityReady || id == 0) return null;
		object[] args = { toKnetid.Invoke(null, new object[] { id }), null, null };
		return tryGetItem.Invoke(null, args) is bool ok && ok ? args[2] as Item : null;
	}

	internal static bool TryGetBodyId(Body body, out ushort id)
	{
		id = 0;
		if (!IdentityReady || body == null) return false;
		Component nb = body.GetComponent(netBodyType);
		// NetBody exists before SyncBody during spawn and can outlive it during teardown.
		// Together's netId getter throws in that interval.
		if (nb == null || netBodySync.GetValue(nb) == null) return false;
		id = (ushort)fromKnetid.Invoke(null, new[] { netBodyId.GetValue(nb) });
		return id != 0;
	}

	internal static Body FindBody(ushort id)
	{
		if (!IdentityReady || id == 0) return null;
		object[] args = { toKnetid.Invoke(null, new object[] { id }), null };
		return tryGetBodyFromId.Invoke(null, args) is bool ok && ok && args[1] != null ? netBodyBody.GetValue(args[1]) as Body : null;
	}
}
