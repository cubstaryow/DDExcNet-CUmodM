using CUCoreLib.Registries;
using UnityEngine;

namespace EnhancedTools;

public sealed class BatteryWeightReduction : MonoBehaviour
{
	private Item item;

	private Container container;

	private float batteryWeightMultiplier = 1f;

	private float defaultEncumbranceMultiplier = 1f;

	private void Awake()
	{
		item = GetComponent<Item>();
		container = GetComponent<Container>();
		if (item != null)
		{
			batteryWeightMultiplier = ItemRegistry.GetCustomData(item, "batteryWeightMultiplier", 1f);
		}
		if (container != null)
		{
			defaultEncumbranceMultiplier = container.encumberanceMult;
		}
	}

	private void Update()
	{
		if (item == null || container == null)
		{
			return;
		}
		if (item.battery != null && item.battery.hasBattery && item.battery.hasCharge)
		{
			if (Mathf.Abs(container.encumberanceMult - batteryWeightMultiplier) > 0.0001f)
			{
				container.encumberanceMult = batteryWeightMultiplier;
			}
		}
		else if (Mathf.Abs(container.encumberanceMult - defaultEncumbranceMultiplier) > 0.0001f)
		{
			container.encumberanceMult = defaultEncumbranceMultiplier;
		}
	}
}

