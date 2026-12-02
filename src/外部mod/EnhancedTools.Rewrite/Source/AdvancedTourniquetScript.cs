using System.Collections.Generic;
using CUCoreLib.Helpers;
using EnhancedTools.Rewrite;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 渐进式止血带。单机/联机主机上为真实实例：阻断出血、疼痛与长时间缺血损伤、摘下时生成物品并随存档保存。
/// 联机客机上只有镜像（<see cref="Mirror"/>）：用于伤口界面图标和“摘下”按钮，状态以主机广播为准，不改任何身体数值。
/// </summary>
[Saveable]
[JsonObject(MemberSerialization.OptIn)]
public class AdvancedTourniquetScript : MonoBehaviour
{
	internal const float IschemiaSeconds = 720f;

	internal static readonly List<AdvancedTourniquetScript> All = new List<AdvancedTourniquetScript>();

	[JsonProperty]
	public float condition;

	[JsonProperty]
	public float timeApplied;

	private Limb limb;

	public List<Limb> affectedLimbs;

	private Image img;

	private bool removed;

	/// <summary>客机镜像：只做表现。</summary>
	internal bool Mirror;

	/// <summary>镜像创建时间：本地预测的镜像在短时间内不被主机旧列表移除。</summary>
	internal float MirrorCreatedAt;

	internal Limb Limb => limb != null ? limb : (limb = GetComponent<Limb>());

	private void Awake()
	{
		limb = GetComponent<Limb>();
		MirrorCreatedAt = Time.unscaledTime;
		if (!All.Contains(this))
		{
			All.Add(this);
		}
	}

	private void Start()
	{
		if (Limb == null)
		{
			Destroy(this);
			return;
		}
		affectedLimbs = GetLowerLimbs(limb);
		affectedLimbs.ForEach((Limb x) =>
		{
			x.blockedBleeding = true;
		});
		if (WoundView.view != null)
		{
			img = WoundView.view.AddImageToLimb(limb, Resources.Load<Sprite>("Special/tourniquetIcon"), flip: false, (Limb x) => !x.GetComponent<AdvancedTourniquetScript>());
		}
		if (!Mirror)
		{
			EnhancedTools.TourniquetSync.Changed();
		}
	}

	private void OnDestroy()
	{
		All.Remove(this);
	}

	/// <summary>保留原签名：由伤者自己取回。</summary>
	public void TakeOff()
	{
		TakeOff(limb != null ? limb.body : null);
	}

	/// <summary>
	/// 摘下止血带。主机/单机：按原规则生成耐久 -5% 的止血带交给操作者并解除阻断；
	/// 客机：只移除本地镜像（预测），物品由主机生成并同步。
	/// </summary>
	internal void TakeOff(Body healer)
	{
		if (removed)
		{
			return;
		}
		removed = true;
		if (!Mirror && MultiplayerAuthority.CanSimulate && limb != null)
		{
			GameObject gameObject = CustomInstantiate.InstantiateReturn("advtourniquet", limb.transform.position, Quaternion.identity, Mathf.Max(0f, condition - 0.05f));
			Item component = gameObject != null ? gameObject.GetComponent<Item>() : null;
			Body receiver = healer != null ? healer : limb.body;
			if (component != null && receiver != null)
			{
				receiver.AutoPickUpItem(component);
			}
		}
		Release();
		if (!Mirror)
		{
			EnhancedTools.TourniquetSync.Changed();
		}
		else
		{
			EnhancedTools.TourniquetSync.RequestSoon();
		}
	}

	/// <summary>移除镜像（主机列表中已不存在）。不生成物品。</summary>
	internal void RemoveMirror()
	{
		if (!Mirror || removed)
		{
			return;
		}
		removed = true;
		Release();
	}

	private void Release()
	{
		affectedLimbs?.ForEach((Limb x) =>
		{
			if (x != null)
			{
				x.blockedBleeding = false;
			}
		});
		Destroy(this);
	}

	private void Update()
	{
		timeApplied += Time.deltaTime;
		if (img != null)
		{
			float shade = 1f - timeApplied / IschemiaSeconds;
			img.color = new Color(1f, shade, shade);
		}
		if (Mirror || limb == null || !MultiplayerAuthority.CanSimulate)
		{
			return;
		}
		if (limb.pain < 35f)
		{
			limb.pain += Time.deltaTime * 2f;
		}
		if (limb.isHead)
		{
			limb.body.respiratoryRate = 0f;
		}
		if (timeApplied <= IschemiaSeconds || affectedLimbs == null)
		{
			return;
		}
		foreach (Limb affectedLimb in affectedLimbs)
		{
			if (affectedLimb == null)
			{
				continue;
			}
			affectedLimb.muscleHealth -= Time.deltaTime * 2f;
			if (affectedLimb.muscleHealth < 5f)
			{
				affectedLimb.infected = true;
				if (affectedLimb.infectionAmount < 10f)
				{
					affectedLimb.infectionAmount = 10f;
				}
			}
		}
	}

	public void OnDismember()
	{
		TakeOff();
	}

	public static List<Limb> GetLowerLimbs(Limb lm, List<Limb> limbs = null)
	{
		if (limbs == null)
		{
			limbs = new List<Limb>();
		}
		if (!limbs.Contains(lm))
		{
			limbs.Add(lm);
		}
		Limb[] connectedLimbs = lm.connectedLimbs;
		foreach (Limb limb in connectedLimbs)
		{
			if (limb.distanceToHeart > lm.distanceToHeart)
			{
				limbs = GetLowerLimbs(limb, limbs);
			}
		}
		return limbs;
	}
}
