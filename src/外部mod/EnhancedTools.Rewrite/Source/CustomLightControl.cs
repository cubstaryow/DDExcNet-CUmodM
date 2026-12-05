using System.Collections;
using CUCoreLib.Registries;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public class CustomLightControl : MonoBehaviour
{
	private Item itemData;

	private Light2D lightComponent;

	private bool lightOn;

	private float defaultIntensity;

	private float checkTimer;

	private Coroutine relightRoutine;

	public bool LightOn => lightOn;

	private void Awake()
	{
		itemData = GetComponent<Item>();
		lightComponent = GetComponentInChildren<Light2D>(includeInactive: true);
		if (lightComponent != null)
		{
			defaultIntensity = lightComponent.intensity;
		}
		if (itemData != null)
		{
			lightOn = ItemRegistry.GetCustomData(itemData, "lightOn", fallback: false);
		}
	}

	private void Update()
	{
		if (itemData == null) return;
        checkTimer -= Time.deltaTime;
		if (!(checkTimer > 0f))
		{
			checkTimer = 1f;
			if (lightOn && itemData.condition <= 0f)
			{
				DisableLight();
			}
		}
	}

	private void ApplyLightState()
	{
		if (itemData == null || lightComponent == null) return;
        bool flag = itemData.condition > 0f;
		if (lightOn & flag)
		{
			lightComponent.intensity = defaultIntensity;
			itemData.decayMultiplier = 1f;
		}
		else
		{
			lightComponent.intensity = 0f;
			itemData.decayMultiplier = 0f;
		}
	}

	public void ToggleLight()
	{
		if (!(itemData == null))
		{
			if (itemData.condition <= 0f)
			{
				DisableLight();
			}
			else
			{
				SetLightState(!LightOn);
			}
		}
	}

	public void EnableLight()
	{
		if (!(itemData == null) && !(itemData.condition <= 0f))
		{
			SetLightState(state: true);
		}
	}

	public void DisableLight()
	{
		SetLightState(state: false);
	}

	/// <summary>
	/// 装电池后点灯（内嵌无电池修复）。有电（condition &gt; 0）才点亮；联机客机的电量要等主机同步，
	/// 因此在短窗口内（每 0.3 秒，最多 6 次）检查到有电且灯灭时补点一次，不强制常亮。
	/// </summary>
	internal void RelightAfterBattery()
	{
		if (itemData == null)
		{
			return;
		}
		if (!lightOn && itemData.condition > 0f)
		{
			SetLightState(state: true);
		}
		if (relightRoutine == null && isActiveAndEnabled)
		{
			relightRoutine = StartCoroutine(RelightWindow());
		}
	}

	private IEnumerator RelightWindow()
	{
		try
		{
			WaitForSecondsRealtime step = new WaitForSecondsRealtime(0.3f);
			for (int i = 0; i < 6; i++)
			{
				yield return step;
				if (itemData == null || itemData.battery == null || !itemData.battery.hasBattery)
				{
					yield break;
				}
				if (!lightOn && itemData.condition > 0f)
				{
					SetLightState(state: true);
				}
			}
		}
		finally
		{
			relightRoutine = null;
		}
	}

	private void OnDisable()
	{
		relightRoutine = null;
	}

	private void SetLightState(bool state)
	{
		lightOn = state;
		if (itemData != null)
		{
			// 只在变化时静默写入：CCL 公开的 SetCustomData 每次都会触发整份快照广播。
			EnhancedTools.Rewrite.QuietCustomData.SetIfChanged(itemData, "lightOn", state);
		}
		ApplyLightState();
	}
}

