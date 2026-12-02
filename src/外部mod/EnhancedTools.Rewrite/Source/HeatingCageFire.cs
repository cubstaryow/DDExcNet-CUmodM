using System.Collections.Generic;
using EnhancedTools;
using EnhancedTools.Fixes;
using UnityEngine;

public class HeatingCageFire : MonoBehaviour
{
	internal const string ItemId = "heatingcage";

	/// <summary>当前存活的加热笼（只登记已 Awake 的实例，未激活的模板不会进入）。</summary>
	internal static readonly List<HeatingCageFire> All = new List<HeatingCageFire>();

	private Heater heater;

	private AudioSource audioSource;

	private CustomLightControl lightControl;

	private FireLightFlicker flicker;

	private Item item;

	// 字段名与 SetActive(bool) 签名保持不变：独立 ET-Fix 通过反射访问它们。
	private bool active = true;

	private bool managingDecay;

	private float originalDecay;

	private float writtenDecay;

	/// <summary>每次开关实际变化 +1，用于丢弃过期的存档恢复与联机回复。</summary>
	internal int Revision;

	internal bool? DeferredRestore;

	internal int DeferredRevision;

	// 联机确认状态，仅由 HeatingCageSync 读写。
	internal Component SyncTracker;

	internal HeatingCageSync.CageKey? SyncKey;

	internal bool NeedsSync = true;

	internal int SyncAttempts;

	public bool Active => active;

	public Item Item => item;

	private void Awake()
	{
		item = GetComponent<Item>();
		heater = gameObject.AddComponent<Heater>();
		heater.maxDistance = 5f;
		heater.desiredTemp = 37f;
		heater.tempLerpStrength = 0.05f;
		audioSource = gameObject.AddComponent<AudioSource>();
		audioSource.loop = true;
		audioSource.spatialBlend = 1f;
		audioSource.minDistance = 1f;
		audioSource.maxDistance = 5f;
		lightControl = GetComponent<CustomLightControl>();
		flicker = GetComponent<FireLightFlicker>();
		AudioClip campfireLoop = Plugin.GetCampfireLoop();
		if (campfireLoop != null)
		{
			audioSource.clip = campfireLoop;
		}
		if (!All.Contains(this))
		{
			All.Add(this);
		}
		SetActive(state: true);
	}

	private void OnDestroy()
	{
		All.Remove(this);
	}

	public void Toggle()
	{
		SetActive(!active);
	}

	private void SetActive(bool state)
	{
		bool previous = active;
		active = state;
		if (lightControl != null)
		{
			if (state)
			{
				lightControl.EnableLight();
			}
			else
			{
				lightControl.DisableLight();
			}
		}
		if (flicker != null)
		{
			flicker.SetFlicker(state);
		}
		if (heater != null)
		{
			heater.enabled = state;
		}
		if (audioSource != null)
		{
			if (state)
			{
				if (!audioSource.isPlaying)
				{
					audioSource.Play();
				}
			}
			else
			{
				audioSource.Stop();
			}
		}
		ApplyDecay();
		if (previous != state)
		{
			Revision++;
			HeatingCageSync.Changed(this);
		}
	}

	/// <summary>由存档恢复或主机回复设置最终开关状态。</summary>
	internal void SetFromAuthority(bool state)
	{
		SetActive(state);
	}

	/// <summary>
	/// 只写本实例的 decayMultiplier：开 1 / 关 0。不冻结也不回填 condition。
	/// 关闭该修复时，仅在倍率仍是自己写入的值时恢复原值。
	/// </summary>
	internal void ApplyDecay()
	{
		if (item == null)
		{
			return;
		}
		if (FixSettings.Enabled)
		{
			if (!managingDecay)
			{
				originalDecay = item.decayMultiplier;
				managingDecay = true;
			}
			writtenDecay = active ? 1f : 0f;
			item.decayMultiplier = writtenDecay;
		}
		else if (managingDecay)
		{
			if (item.decayMultiplier == writtenDecay)
			{
				item.decayMultiplier = originalDecay;
			}
			managingDecay = false;
		}
	}

	internal static HeatingCageFire Find(Item item)
	{
		if (item == null || item.id != ItemId)
		{
			return null;
		}
		return item.GetComponent<HeatingCageFire>();
	}

	/// <summary>未登记或找不到组件时按“开启”处理，保持原版行为。</summary>
	internal static bool IsOn(Item item)
	{
		HeatingCageFire fire = Find(item);
		return fire == null || fire.active;
	}

	/// <summary>每 0.25 秒由插件调用：处理存档恢复的延迟应用，清理失效实例。</summary>
	internal static void Tick()
	{
		bool remember = FixSettings.Enabled;
		for (int i = All.Count - 1; i >= 0; i--)
		{
			HeatingCageFire fire = All[i];
			if (fire == null)
			{
				All.RemoveAt(i);
				continue;
			}
			if (!fire.DeferredRestore.HasValue)
			{
				continue;
			}
			bool desired = fire.DeferredRestore.Value;
			fire.DeferredRestore = null;
			if (remember && fire.DeferredRevision == fire.Revision)
			{
				fire.SetFromAuthority(desired);
			}
		}
	}

	internal static void ApplySettings()
	{
		foreach (HeatingCageFire fire in All)
		{
			if (fire != null)
			{
				fire.ApplyDecay();
			}
		}
	}
}
