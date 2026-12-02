using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using UnityEngine;

namespace EnhancedTools;

/// <summary>
/// 改装扳手维修。计算（改耐久、随机量）只在单机/联机主机执行；提示与音效由 <see cref="WrenchRepairSync"/> 分发到发起者。
/// </summary>
public class RefittedWrenchRepairScript : MonoBehaviour
{
	internal enum Outcome : byte
	{
		Invalid = 0,
		Broken = 1,
		Full = 2,
		Repaired = 3
	}

	internal readonly struct Result
	{
		internal readonly Outcome Outcome;

		internal readonly int RepairedPercent;

		internal readonly int CostPercent;

		internal Result(Outcome outcome, int repaired = 0, int cost = 0)
		{
			Outcome = outcome;
			RepairedPercent = repaired;
			CostPercent = cost;
		}
	}

	private Item _item;

	private static AudioClip _repairClip;

	private static bool _repairClipTried;

	public float MinWrenchCondition = 0.05f;

	private const float RepairMin = 0.06f;

	private const float RepairMax = 0.16f;

	private const float CostRatioMin = 0.2f;

	private const float CostRatioMax = 0.6f;

	private const float FullThreshold = 0.975f;

	internal Item Item => _item != null ? _item : (_item = GetComponent<Item>());

	private void Awake()
	{
		_item = GetComponent<Item>();
		EnsureRepairClipLoaded();
	}

	private static void EnsureRepairClipLoaded()
	{
		if (!_repairClipTried)
		{
			_repairClipTried = true;
			if (Plugin.Instance != null)
			{
				_repairClip = PluginResources.LoadAudio("assets/repairclip.mp3");
			}
			if (_repairClip == null)
			{
				Plugin.Logger?.LogWarning("[RefittedWrench] Failed to load assets/repairclip.mp3; falling back to vanilla sound.");
			}
		}
	}

	/// <summary>单机/本地物品维修：计算并直接给本机反馈。保留原公开签名。</summary>
	public bool TryRepair(Item target)
	{
		Result result = Repair(target);
		ShowFeedback(result, Item != null ? (Vector2)Item.transform.position : Vector2.zero, showAlert: true);
		return result.Outcome == Outcome.Repaired;
	}

	/// <summary>只做条件检查，不改任何状态（客机发送请求前的即时提示）。</summary>
	internal Outcome Check(Item target)
	{
		Item wrench = Item;
		if (wrench == null || target == null || target == wrench || target.Stats == null || !target.Stats.HasTag("repairable"))
		{
			return Outcome.Invalid;
		}
		if (wrench.condition < MinWrenchCondition)
		{
			return Outcome.Broken;
		}
		if (target.condition >= FullThreshold)
		{
			return Outcome.Full;
		}
		return Outcome.Repaired;
	}

	/// <summary>实际维修：只应在单机或联机主机调用（耐久由主机同步到客机）。</summary>
	internal Result Repair(Item target)
	{
		Outcome check = Check(target);
		if (check != Outcome.Repaired)
		{
			return new Result(check);
		}
		Item wrench = Item;
		float wrenchCondition = wrench.condition;
		float targetCondition = target.condition;
		float missing = 1f - targetCondition;
		float amount = Mathf.Min(missing, Mathf.Max(Random.Range(RepairMin, RepairMax), Random.Range(RepairMin, RepairMax)));
		float cost = Mathf.Min(amount * Random.Range(CostRatioMin, CostRatioMax), amount * 0.95f);
		target.condition = Mathf.Clamp01(targetCondition + amount);
		wrench.condition = Mathf.Max(0f, wrenchCondition - cost);
		return new Result(Outcome.Repaired, Mathf.RoundToInt(amount * 100f), Mathf.RoundToInt(cost * 100f));
	}

	/// <summary>提示只给发起者；成功音效在扳手位置播放，附近玩家都能听到。</summary>
	internal static void ShowFeedback(Result result, Vector2 position, bool showAlert)
	{
		switch (result.Outcome)
		{
		case Outcome.Broken:
			if (showAlert) CUCoreUtils.ShowAlert(L("wrench.repair.broken1", "Wrench is too damaged to repair anything"), false);
			break;
		case Outcome.Full:
			if (showAlert) CUCoreUtils.ShowAlert(L("wrench.repair.full1", "Already in good condition."), false);
			break;
		case Outcome.Repaired:
			PlayRepairSound(position);
			if (showAlert)
			{
				string format = L("wrench.repair.success1", "Repaired {0}% durability (wrench -{1}%)");
				CUCoreUtils.ShowAlert(string.Format(format, result.RepairedPercent, result.CostPercent), false);
			}
			break;
		}
	}

	private static string L(string key, string englishFallback)
	{
		return LocaleRegistry.Get("other", key, englishFallback);
	}

	private static void PlayRepairSound(Vector2 position)
	{
		EnsureRepairClipLoaded();
		if (_repairClip != null)
		{
			CUCoreUtils.PlaySoundAt(_repairClip, 0.85f, 0f, position, Random.Range(0.92f, 1.08f));
		}
		else
		{
			Sound.Play("wrenchhit", position);
		}
	}
}
