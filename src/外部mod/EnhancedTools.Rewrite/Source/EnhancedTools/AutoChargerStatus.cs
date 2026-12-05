using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using UnityEngine;

namespace EnhancedTools;

public class AutoChargerStatus : MonoBehaviour
{
	private Item item;

	private float checkTimer;

	private bool hasShownFullCharge;

	private void Awake()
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

	private void Update()
	{
		if (item == null) return;
        checkTimer -= Time.deltaTime;
		if (!(checkTimer > 0f))
		{
			checkTimer = 1f;
			bool flag = item.condition >= 0.995f;
			if (flag && !hasShownFullCharge)
			{
				string dialogue = LocaleRegistry.Get("other", "batteryhasfullycharged", "Battery has fully charged");
				CUCoreUtils.TalkElectronic(dialogue, item);
				hasShownFullCharge = true;
			}
			if (!flag)
			{
				hasShownFullCharge = false;
			}
		}
	}
}

