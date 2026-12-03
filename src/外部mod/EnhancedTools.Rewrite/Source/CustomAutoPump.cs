using System;
using CUCoreLib.Helpers;
using CUCoreLib.Networking;
using CUCoreLib.Registries;
using EnhancedTools.Rewrite;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// A.R.U. 自动复苏装置。生命体征由主机模拟（Together 5.5.6 主机下发健康状态），所以升压与除颤只在单机/主机执行；
/// 提示音与语音作为事件广播给各端：佩戴者本人听 2D 音，其他人在装置位置听到声音。
/// </summary>
public class CustomAutoPump : MonoBehaviour
{
	private enum PumpEvent : byte
	{
		Critical = 1,
		Analyze = 2,
		Charge = 3,
		Success = 4,
		Cancelled = 5,
		Pump = 6
	}

	private const string Channel = "enhancedtools.aru.event.v1";

	private Item item;

	private float wearCheckTime;

	private float pumpCooldown;

	private bool worn;

	private float defibTimer;

	private int defibState;

	private bool criticalDetected;

	private Body body;

	private Transform observedParent;

	internal static void Install()
	{
		MultiplayerBridge.RegisterClientHandler(Channel, OnEvent);
	}

	private void OnTransformParentChanged()
	{
		wearCheckTime = 0f;
		observedParent = null;
	}

	private void Start()
	{
		item = GetComponent<Item>();
		GameObject gameObject = Resources.Load<GameObject>("watch");
		if (gameObject != null)
		{
			Talker component = gameObject.GetComponent<Talker>();
			if (component != null)
			{
				Talker talker = base.gameObject.AddComponent<Talker>();
				talker.textPrefab = component.textPrefab;
				talker.talkSoundCustom = component.talkSoundCustom;
				talker.talkTimeMult = component.talkTimeMult;
			}
		}
	}

	private void ResetDefib()
	{
		defibState = 0;
		defibTimer = 0f;
		criticalDetected = false;
	}

	private void Update()
	{
		if (item == null || !MultiplayerAuthority.CanSimulate)
		{
			return;
		}
		pumpCooldown = Mathf.Max(0f, pumpCooldown - Time.deltaTime);
		wearCheckTime -= Time.deltaTime;
		if (observedParent != transform.parent || wearCheckTime <= 0f)
		{
			observedParent = transform.parent;
			wearCheckTime = 0.25f;
			Body wearer = item.GetComponentInParent<Body>();
			if (wearer != body)
			{
				body = wearer;
				ResetDefib();
			}
			worn = body != null && body.HasWearable(item);
		}
		if (body == null || !worn || item.battery == null || !item.battery.hasBattery || !item.battery.hasCharge)
		{
			ResetDefib();
			worn = false;
			return;
		}
		if (defibState > 0)
		{
			defibTimer -= Time.deltaTime;
			if (defibState == 1)
			{
				if (body.heartRate > 0f)
				{
					ResetDefib();
				}
				else if (defibTimer <= 0f)
				{
					defibState = 2;
					defibTimer = 4.25f;
					Emit(PumpEvent.Analyze);
				}
			}
			else if (defibState == 2)
			{
				if (body.heartRate > 0f)
				{
					ResetDefib();
					Emit(PumpEvent.Cancelled);
				}
				else if (defibTimer <= 0f)
				{
					defibState = 3;
					defibTimer = 3.5f;
					Emit(PumpEvent.Charge);
				}
			}
			else if (defibState == 3)
			{
				if (defibTimer <= 0f)
				{
					bool inCardiacArrest = body.inCardiacArrest;
					item.Defibrillate(new Item.DefibInfo
					{
						chance = 1f,
						limb = body.limbs[1]
					});
					item.battery.DrainCharge(0.325f);
					if (inCardiacArrest && body.heartRate <= 0f && UnityEngine.Random.value < 0.0625f)
					{
						body.heartRate = 200f;
					}
					if (body.heartRate > 0f)
					{
						ResetDefib();
						Emit(PumpEvent.Success);
					}
					else
					{
						defibState = 4;
						defibTimer = 5f;
					}
				}
			}
			else if (defibState == 4 && defibTimer <= 0f)
			{
				if (body.heartRate <= 0f)
				{
					defibState = 2;
					defibTimer = 4.25f;
					Emit(PumpEvent.Analyze);
				}
				else
				{
					ResetDefib();
					Emit(PumpEvent.Success);
				}
			}
		}
		if (defibState == 0 && body.heartRate <= 0f && !criticalDetected && item.battery.GetCharge() >= 0.12f * 300f)
		{
			criticalDetected = true;
			defibState = 1;
			defibTimer = 5f;
			Emit(PumpEvent.Critical);
		}
		if (body.bloodPressure < 85f && pumpCooldown <= 0f)
		{
			pumpCooldown = 0.3f;
			body.bloodPressure += 44f;
			item.battery.DrainCharge(0.002f);
			Emit(PumpEvent.Pump);
		}
	}

	private void Emit(PumpEvent pumpEvent)
	{
		Present(item, body, pumpEvent);
		if (MultiplayerAuthority.IsRunning && MultiplayerAuthority.TryGetItemId(item, out ushort id))
		{
			MultiplayerBridge.Broadcast(Channel, new JObject
			{
				["i"] = id,
				["e"] = (int)pumpEvent
			}, includeHost: false, reliable: pumpEvent != PumpEvent.Pump);
		}
	}

	private static void OnEvent(JToken payload)
	{
		try
		{
			if (MultiplayerAuthority.CanSimulate || !(payload is JObject data))
			{
				return;
			}
			int id = data.Value<int?>("i") ?? 0;
			int e = data.Value<int?>("e") ?? 0;
			if (id <= 0 || id > ushort.MaxValue || e < 1 || e > 6)
			{
				return;
			}
			Item target = MultiplayerAuthority.FindItem((ushort)id);
			if (target != null && target.GetComponent<CustomAutoPump>() != null)
			{
				Present(target, target.GetComponentInParent<Body>(), (PumpEvent)e);
			}
		}
		catch (Exception ex)
		{
			EnhancedTools.Plugin.Logger.LogWarning("[A.R.U.] 主机事件已忽略：" + ex.Message);
		}
	}

	private static void Present(Item item, Body wearer, PumpEvent pumpEvent)
	{
		if (item == null)
		{
			return;
		}
		bool local = MultiplayerAuthority.IsLocalBody(wearer);
		Vector2 position = local ? Vector2.zero : (Vector2)item.transform.position;
		switch (pumpEvent)
		{
		case PumpEvent.Critical:
			CUCoreUtils.TalkElectronic(LocaleRegistry.Get("other", "autopumpcritical", "Critical signs detected\nAutomatic defibrillation will begin......"), item);
			break;
		case PumpEvent.Analyze:
			Sound.Play("aedanalyze", position, twoDimensional: local, pitchShift: false);
			break;
		case PumpEvent.Charge:
			Sound.Play("aedcharge", position, twoDimensional: local, pitchShift: false);
			break;
		case PumpEvent.Success:
			CUCoreUtils.TalkElectronic(LocaleRegistry.Get("other", "autopumpdefibsuccess", "Heart rate restored"), item);
			break;
		case PumpEvent.Cancelled:
			CUCoreUtils.TalkElectronic(LocaleRegistry.Get("other", "autopumpcancelled", "Heart rate restored\nDefibrillation cancelled"), item);
			break;
		case PumpEvent.Pump:
			Sound.Play("autopump", position, twoDimensional: local, pitchShift: true, null, 0.9f);
			break;
		}
	}
}
