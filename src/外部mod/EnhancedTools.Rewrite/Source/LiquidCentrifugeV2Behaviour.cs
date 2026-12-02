using System;
using CUCoreLib.Helpers;
using CUCoreLib.Networking;
using CUCoreLib.Registries;
using EnhancedTools.Rewrite;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// 液体离心机 V2。分离液体（生成瓶子、清空容器）只在单机/主机执行；
/// 冷却随物品存档保存（CustomData "centrifugeCooldown"），联机时由主机广播给客机。
/// </summary>
public class LiquidCentrifugeV2Behaviour : MonoBehaviour
{
	internal const float CooldownSeconds = 180f;

	private const string SaveKey = "centrifugeCooldown";

	private const string Channel = "enhancedtools.centrifuge.cooldown.v1";

	private const float SaveInterval = 5f;

	private Item item;

	public float cooldown;

	public static Sprite normalSprite;

	public static Sprite altSprite;

	public static Sprite lightsSprite;

	private SpriteRenderer sr;

	private Sprite appliedSprite;

	private SpriteRenderer lightSr;

	private float saveTimer;

	private bool savedZero;

	internal static void Install()
	{
		MultiplayerBridge.RegisterClientHandler(Channel, OnCooldown);
	}

	private void Start()
	{
		item = GetComponent<Item>();
		cooldown = item != null ? Mathf.Clamp(ItemRegistry.GetCustomData(item, SaveKey, 0f), 0f, CooldownSeconds) : 0f;
		savedZero = cooldown <= 0f;
		sr = GetComponent<SpriteRenderer>();
		if (lightsSprite != null && sr != null)
		{
			GameObject gameObject = new GameObject("LightPoint");
			gameObject.transform.SetParent(transform);
			gameObject.transform.localPosition = Vector3.zero;
			gameObject.transform.localRotation = Quaternion.identity;
			gameObject.transform.localScale = Vector3.one;
			lightSr = gameObject.AddComponent<SpriteRenderer>();
			lightSr.sprite = lightsSprite;
			lightSr.sortingLayerID = sr.sortingLayerID;
			lightSr.sortingOrder = sr.sortingOrder + 1;
			lightSr.enabled = true;
		}
	}

	/// <summary>
	/// 物品使用。Together 会在使用者（预测）、主机与其他客机上都执行一次 useAction：
	/// 只有主机/单机真正分离液体，各端都按本地冷却播放对应音效。
	/// </summary>
	internal void Use(Body body)
	{
		if (cooldown > 0f)
		{
			Sound.Play("error", transform.position, twoDimensional: false, pitchShift: false);
			return;
		}
		WaterContainerItem container = GetComponent<WaterContainerItem>();
		if (container == null || container.CurrentTotal <= 0f)
		{
			return;
		}
		if (MultiplayerAuthority.CanSimulate)
		{
			foreach (LiquidStack liquid in container.stack)
			{
				GameObject bottle = Utils.Create("craftingbottle", transform.position, 0f);
				bottle.GetComponent<WaterContainerItem>().AddLiquid(liquid.liquidId, liquid.amount);
				body.AutoPickUpItem(bottle.GetComponent<Item>());
			}
			container.DrainAll();
		}
		StartCooldown(CooldownSeconds);
		Sound.Play("centrifuge", transform.position, twoDimensional: false, pitchShift: false, transform);
	}

	private void StartCooldown(float seconds)
	{
		cooldown = seconds;
		if (!MultiplayerAuthority.CanSimulate)
		{
			// 客机：本地预测，主机广播会校正。
			return;
		}
		Persist();
		if (MultiplayerAuthority.IsRunning && MultiplayerAuthority.TryGetItemId(item, out ushort id))
		{
			MultiplayerBridge.Broadcast(Channel, new JObject
			{
				["i"] = id,
				["c"] = Mathf.Round(cooldown)
			}, includeHost: false, reliable: true);
		}
	}

	private void Persist()
	{
		if (item == null)
		{
			return;
		}
		saveTimer = SaveInterval;
		savedZero = cooldown <= 0f;
		QuietCustomData.Set(item, SaveKey, Mathf.Max(0f, cooldown));
	}

	private static void OnCooldown(JToken payload)
	{
		try
		{
			if (MultiplayerAuthority.CanSimulate || !(payload is JObject data))
			{
				return;
			}
			int id = data.Value<int?>("i") ?? 0;
			float value = data.Value<float?>("c") ?? -1f;
			if (id <= 0 || id > ushort.MaxValue || value < 0f || value > CooldownSeconds)
			{
				return;
			}
			Item target = MultiplayerAuthority.FindItem((ushort)id);
			LiquidCentrifugeV2Behaviour behaviour = target != null ? target.GetComponent<LiquidCentrifugeV2Behaviour>() : null;
			if (behaviour != null)
			{
				behaviour.cooldown = value;
			}
		}
		catch (Exception ex)
		{
			EnhancedTools.Plugin.Logger.LogWarning("[离心机] 主机冷却已忽略：" + ex.Message);
		}
	}

	private void Update()
	{
		if (cooldown > 0f)
		{
			cooldown -= Time.deltaTime;
			if (MultiplayerAuthority.CanSimulate)
			{
				saveTimer -= Time.deltaTime;
				if (saveTimer <= 0f || cooldown <= 0f)
				{
					Persist();
				}
			}
			bool flag = (int)(Time.unscaledTime * 2f) % 2 == 0;
			ApplySprites(flag ? altSprite : normalSprite, flag);
		}
		else
		{
			if (!savedZero && MultiplayerAuthority.CanSimulate)
			{
				cooldown = 0f;
				Persist();
			}
			ApplySprites(altSprite, lightOn: true);
		}
	}

	/// <summary>只在变化时改渲染器与 CCL 图标覆盖。</summary>
	private void ApplySprites(Sprite sprite, bool lightOn)
	{
		if (sr != null && sprite != null && sr.sprite != sprite)
		{
			sr.sprite = sprite;
		}
		if (lightSr != null && lightSr.enabled != lightOn)
		{
			lightSr.enabled = lightOn;
		}
		if (item != null && sprite != null && appliedSprite != sprite)
		{
			CUCoreUtils.SetItemSprite(item, sprite);
			appliedSprite = sprite;
		}
	}
}
