using System;
using System.Collections.Generic;
using System.Reflection;
using DDEN.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace DDEN.ServerManager.Support
{
    /// <summary>
    /// 专服窗口补丁：Together 5.5.8 在专服进程里「下一步 / 继续探险 / MP Gamemodes」这排按钮已经装上
    /// （日志有 "MP Gamemodes column added."），但在专服窗口里看不到。这里每 0.5 秒做一次最小修复：
    ///   · 三颗按钮或父级被 SetActive(false) → 恢复显示；
    ///   · 路径上的 CanvasGroup 被压到透明 → 抬回 1；
    ///   · 按钮整体落在屏幕矩形之外 → 拉回屏幕底部一排。
    /// 只动这三颗按钮；非专服不工作；不改 Together 的点击逻辑与其它界面。
    /// </summary>
    internal sealed class DedicatedUiFix : MonoBehaviour
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private const float Interval = 0.5f;
        internal static Action<string> ReportSink;

        private Type _netType, _menuType, _preRunType, _serverMainType;
        private MethodInfo _findNext;
        private float _nextCheck;
        private string _lastFocusState;
        private float _nextFocusLog;
        private readonly HashSet<string> _reported = new HashSet<string>();

        private void Update()
        {
            try
            {
                if (Time.unscaledTime < _nextCheck) return;
                _nextCheck = Time.unscaledTime + Interval;
                Tick();
                CheckFocus();
            }
            catch (Exception ex) { Report("专服界面修复异常：" + ex.Message); }
        }

        /// <summary>
        /// 专服前后台节流诊断：焦点 / runInBackground / 帧率设置 / timeScale / Together 自报 TPS。
        /// 焦点或设置变化时立即记一条；失焦期间每 5 秒记一条用来对照 TPS。
        /// </summary>
        private void CheckFocus()
        {
            _netType ??= Reflect.Type("Together.Net");
            if (_netType?.GetProperty("IsDedicatedServer", All)?.GetValue(null) is not true) return;
            _serverMainType ??= Reflect.Type("Together.ServerMain");
            int tps = _serverMainType?.GetField("CURRENT_TPS", All)?.GetValue(null) is int t ? t : -1;
            int fps = _serverMainType?.GetField("CURRENT_FPS", All)?.GetValue(null) is int f ? f : -1;
            string state = "focus=" + Application.isFocused + " bg=" + Application.runInBackground
                + " target=" + Application.targetFrameRate + " vsync=" + QualitySettings.vSyncCount
                + " ts=" + Time.timeScale.ToString("0.##") + " fixedDt=" + Time.fixedDeltaTime.ToString("0.####");
            bool changed = state != _lastFocusState;
            if (!changed && (Application.isFocused || Time.unscaledTime < _nextFocusLog)) return;
            _lastFocusState = state;
            _nextFocusLog = Time.unscaledTime + 5f;
            Report("专服节流诊断：" + state + " tps=" + tps + " fps=" + fps);
        }

        private void Tick()
        {
            _netType ??= Reflect.Type("Together.Net");
            if (_netType == null) return;
            if (_netType.GetProperty("IsDedicatedServer", All)?.GetValue(null) is not true) return;

            _preRunType ??= Reflect.Type("PreRunScript");
            object menu = _preRunType?.GetField("instance", All)?.GetValue(null);
            if (menu == null) return;
            var screen = _preRunType.GetField("runSettingsScreen", All)?.GetValue(menu) as GameObject;
            if (screen == null || !screen.activeInHierarchy) return;

            var load = _preRunType.GetField("loadButton", All)?.GetValue(menu) as Button;
            Button next = FindNext(menu, load);
            Transform parent = next != null ? next.transform.parent : load != null ? load.transform.parent : null;
            Transform gamemodes = parent != null ? parent.Find("MpGamemodes") : null;
            if (next == null && load == null && gamemodes == null) return;

            var targets = new List<RectTransform>();
            if (next != null) { Repair(next.gameObject, "下一步"); targets.Add(next.GetComponent<RectTransform>()); }
            if (load != null) { Repair(load.gameObject, "继续探险"); targets.Add(load.GetComponent<RectTransform>()); }
            if (gamemodes != null) { Repair(gamemodes.gameObject, "MP Gamemodes"); targets.Add(gamemodes.GetComponent<RectTransform>()); }

            // Together 5.5.8 的 MpGamemodesMenu.LayoutThree 在专服窗口里把三颗按钮的 rect 算坏了（又大又出界），
            // 不再依赖它的布局：保留它装好的按钮对象/贴图/文字/点击回调，自己按屏幕比例把三颗摆到屏幕底部一排。
            var nextRt = next?.GetComponent<RectTransform>();
            var loadRt = load?.GetComponent<RectTransform>();
            var gmRt = gamemodes?.GetComponent<RectTransform>();
            if (screen.transform is not RectTransform area) return;
            Canvas canvas = screen.GetComponentInParent<Canvas>();
            Rect cRect = canvas != null ? ((RectTransform)canvas.transform).rect : new Rect(0, 0, Screen.width, Screen.height);
            bool wrong = false;
            foreach (var rt in targets)
            {
                if (rt == null) continue;
                if (!IsOnScreen(rt) || rt.rect.width > cRect.width * 0.22f || rt.rect.height > cRect.height * 0.13f) wrong = true;
            }
            if (!wrong) return;
            DumpDiagnostics(targets, nextRt, loadRt, gmRt);
            OwnLayout(targets, cRect);
        }

        private void Repair(GameObject go, string label)
        {
            if (go == null) return;
            if (!go.activeSelf)
            {
                go.SetActive(true);
                Report("专服界面补丁：重新显示「" + label + "」");
            }
            for (Transform t = go.transform; t != null; t = t.parent)
            {
                var cg = t.GetComponent<CanvasGroup>();
                if (cg == null) continue;
                if (cg.alpha <= 0.001f) { cg.alpha = 1f; Report("专服界面补丁：「" + label + "」父级 CanvasGroup alpha 为 0，已恢复"); }
                if (!cg.interactable) cg.interactable = true;
                if (!cg.blocksRaycasts) cg.blocksRaycasts = true;
            }
            if (go.GetComponent<Button>() is { } button)
            {
                if (!button.enabled) button.enabled = true;
                if (!button.interactable) button.interactable = true;
            }
        }

        private Button FindNext(object menu, Button load)
        {
            if (menu == null) return null;
            if (_findNext == null)
            {
                _menuType ??= Reflect.Type("Together.MpGamemodesMenu");
                _findNext = _menuType?.GetMethod("FindNext", All, null, new[] { _preRunType, typeof(Button) }, null);
            }
            try
            {
                if (_findNext != null && _findNext.Invoke(null, new object[] { menu, load }) is Button found && found != null) return found;
            }
            catch { /* fall through to name scan */ }
            if (load == null) return null;
            // 兜底：按对象名找「Start」（原版「下一步」按钮的对象名就是 Start）。
            foreach (Button b in load.GetComponentsInParent<Button>(true)) { if (b != null && b != load && b.name == "Start") return b; }
            foreach (Button b in load.transform.parent != null ? load.transform.parent.GetComponentsInChildren<Button>(true) : Array.Empty<Button>())
                if (b != null && b != load && b.name == "Start") return b;
            return null;
        }

        private static bool IsOnScreen(RectTransform rt)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy) return false;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Canvas canvas = rt.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (Vector3 c in corners)
            {
                Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, c);
                if (p.x < minX) minX = p.x; if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y; if (p.y > maxY) maxY = p.y;
            }
            return maxX > 0f && minX < Screen.width && maxY > 0f && minY < Screen.height;
        }

        /// <summary>一次性把三颗按钮的 RectTransform 实况写进日志，用来对照主机端确认真实尺寸/坐标。</summary>
        private void DumpDiagnostics(List<RectTransform> targets, RectTransform nextRt, RectTransform loadRt, RectTransform gmRt)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("专服界面补丁诊断：Screen=").Append(Screen.width).Append('x').Append(Screen.height);
            Canvas canvas = targets.Count > 0 && targets[0] != null ? targets[0].GetComponentInParent<Canvas>() : null;
            if (canvas != null) sb.Append(" canvas=").Append(canvas.name).Append(' ').Append(canvas.pixelRect.width).Append('x').Append(canvas.pixelRect.height)
                .Append(" scale=").Append(canvas.scaleFactor.ToString("0.###")).Append(" mode=").Append(canvas.renderMode);
            foreach (var pair in new[] { (nextRt, "next"), (loadRt, "load"), (gmRt, "gm") })
            {
                var rt = pair.Item1;
                sb.Append(" | ").Append(pair.Item2).Append('=');
                if (rt == null) { sb.Append("null"); continue; }
                sb.Append(rt.name).Append(" act=").Append(rt.gameObject.activeInHierarchy)
                  .Append(" rect=").Append(rt.rect.x.ToString("0.#")).Append(',').Append(rt.rect.y.ToString("0.#")).Append(',').Append(rt.rect.width.ToString("0.#")).Append('x').Append(rt.rect.height.ToString("0.#"))
                  .Append(" sd=").Append(rt.sizeDelta.x.ToString("0.#")).Append('x').Append(rt.sizeDelta.y.ToString("0.#"))
                  .Append(" anc=").Append(rt.anchorMin.x.ToString("0.##")).Append(',').Append(rt.anchorMin.y.ToString("0.##")).Append('-').Append(rt.anchorMax.x.ToString("0.##")).Append(',').Append(rt.anchorMax.y.ToString("0.##"))
                  .Append(" piv=").Append(rt.pivot.x.ToString("0.##")).Append(',').Append(rt.pivot.y.ToString("0.##"))
                  .Append(" apos=").Append(rt.anchoredPosition.x.ToString("0.#")).Append(',').Append(rt.anchoredPosition.y.ToString("0.#"))
                  .Append(" lpos=").Append(rt.localPosition.x.ToString("0.#")).Append(',').Append(rt.localPosition.y.ToString("0.#"))
                  .Append(" lscale=").Append(rt.localScale.x.ToString("0.##")).Append('x').Append(rt.localScale.y.ToString("0.##"));
                var p = rt.parent as RectTransform;
                if (p != null) sb.Append(" parent=").Append(p.name).Append(' ').Append(p.rect.width.ToString("0.#")).Append('x').Append(p.rect.height.ToString("0.#"))
                    .Append(" pPiv=").Append(p.pivot.x.ToString("0.##")).Append(',').Append(p.pivot.y.ToString("0.##"));
                var lg = rt.parent != null ? rt.parent.GetComponent<UnityEngine.UI.LayoutGroup>() : null;
                if (lg != null) sb.Append(" LG=").Append(lg.GetType().Name);
                var br = ScreenBounds(rt);
                sb.Append(" scr=").Append(br.xMin.ToString("0")).Append(',').Append(br.yMin.ToString("0")).Append(',').Append(br.xMax.ToString("0")).Append(',').Append(br.yMax.ToString("0"));
            }
            Report(sb.ToString());
        }

        private static Rect ScreenBounds(RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Canvas canvas = rt.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (Vector3 c in corners)
            {
                Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, c);
                if (p.x < minX) minX = p.x; if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y; if (p.y > maxY) maxY = p.y;
            }
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        /// <summary>
        /// 自己排：保留 Together / 原版装好的按钮对象、贴图、文字与点击回调（流程不变），
        /// 只把 RectTransform 摆回屏幕底部居中一行。比例对齐主机端 Together 那排按钮：
        /// 宽 ≈ 画布宽 13.8%，高 ≈ 宽的 24%，间距 ≈ 宽的 6%，离底 8 单位。
        /// </summary>
        private void OwnLayout(List<RectTransform> targets, Rect cRect)
        {
            int n = 0;
            foreach (var rt in targets) if (rt != null) n++;
            if (n == 0) return;
            float w = Mathf.Clamp(Mathf.Round(cRect.width * 0.138f), 80f, 400f);
            float h = Mathf.Clamp(Mathf.Round(w * 0.24f), 24f, 96f);
            float gap = Mathf.Max(4f, Mathf.Round(w * 0.06f));
            float total = n * w + (n - 1) * gap;
            float x = -total * 0.5f + w * 0.5f;
            foreach (var rt in targets)
            {
                if (rt == null) continue;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(w, h);
                rt.anchoredPosition = new Vector2(x, h * 0.5f + 8f);
                rt.localScale = Vector3.one;
                x += w + gap;
            }
            Report("专服界面补丁：已按屏幕比例自己排三颗按钮 " + w.ToString("0") + "x" + h.ToString("0") + "（画布 " + cRect.width.ToString("0") + "x" + cRect.height.ToString("0") + "）");
        }

        private void Report(string message)
        {
            if (_reported.Add(message)) try { ReportSink?.Invoke(message); } catch { /* ignored */ }
        }
    }
}
