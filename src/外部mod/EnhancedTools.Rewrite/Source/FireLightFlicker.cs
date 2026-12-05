using UnityEngine;
using UnityEngine.Rendering.Universal;

public class FireLightFlicker : MonoBehaviour
{
	private Light2D lightComponent;

	private float baseIntensity;

	private bool flickerEnabled = true;

	private float timer;

	public void SetFlicker(bool state)
	{
		flickerEnabled = state;
		if (!state && lightComponent != null)
		{
			lightComponent.intensity = 0f;
		}
	}

	private void Start()
	{
		lightComponent = GetComponentInChildren<Light2D>();
		if (lightComponent != null)
		{
			baseIntensity = lightComponent.intensity;
		}
	}

	private void Update()
	{
		if (!(lightComponent == null) && flickerEnabled)
		{
			timer += Time.deltaTime;
			if (!(timer < 0.05f))
			{
				timer = 0f;
				float num = Mathf.Sin(Time.time * 12f) * 0.5f + Mathf.Sin(Time.time * 7.3f) * 0.3f;
				lightComponent.intensity = baseIntensity + num * 0.15f;
			}
		}
	}
}
