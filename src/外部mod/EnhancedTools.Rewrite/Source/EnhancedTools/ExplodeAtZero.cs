using UnityEngine;

namespace EnhancedTools;

public sealed class ExplodeAtZero : MonoBehaviour
{
	private Item item;

	private bool hasExploded;

	private void Awake()
	{
		item = GetComponent<Item>();
	}

	private void Update()
	{
		if (EnhancedTools.Rewrite.MultiplayerAuthority.CanSimulate && !hasExploded && !(item == null) && !(item.condition > 0.005f) && !(item.battery == null) && item.battery.hasBattery)
		{
			hasExploded = true;
			TriggerStrongerExplosion();
		}
	}

	private void TriggerStrongerExplosion()
	{
		Vector3 position = item.transform.position;
		WorldGeneration.CreateExplosion(new ExplosionParams
		{
			position = position,
			range = 18f,
			structuralDamage = 900f,
			velocity = 85f,
			muscleDamage = new RangeF(10f, 85f),
			skinDamage = new RangeF(15f, 100f),
			bleedAmount = new RangeF(8f, 40f),
			skinDamageChance = 0.28f,
			boneBreakChance = 0.1f,
			dislocationChance = 0.18f,
			bleedChance = 0.22f,
			shrapnelChance = 0.55f,
			disfigureChance = 0.28f,
			sound = "explosion"
		});
		Object.Destroy(item.gameObject);
	}
}

