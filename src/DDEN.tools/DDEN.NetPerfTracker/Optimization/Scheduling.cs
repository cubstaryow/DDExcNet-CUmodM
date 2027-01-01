using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using DDEN.NetPerfTracker.Integration;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.NetPerfTracker
{
    internal sealed partial class ThreadControls
    {
        private static readonly float[] CoordinationChoices = { .2f, .4f, .8f, 1.6f };
        private readonly BootstrapClient _bootstrap = new BootstrapClient();
        private readonly InterceptionPermissions _interceptionPermissions = new InterceptionPermissions();
        private ConfigEntry<bool> _interceptObserve, _interceptSchedule;
        private ConfigEntry<float> _interceptBudget;
        private ConfigEntry<int> _interceptDelay;
        private ConfigEntry<string> _interceptAllowed;
        private InterceptionSnapshot _interception;
        private double _interceptionVisibleUntil, _nextInterceptionReport, _nextInterceptionRetry;
        private string _interceptionProblem, _interceptionPermissionProblem;
        private bool _showInterception;
        private readonly Dictionary<string, int> _interceptionOrder = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _expandedInterceptionGroups = new HashSet<string>(StringComparer.Ordinal);
        private int _interceptionPage;
        private Vector2 _interceptionScroll;

        private void InitInterception()
        {
            _interceptObserve = Config.Bind("模组中间层", "Observe", false, "自动观察已发现模组更新入口的耗时。默认关闭。");
            _interceptSchedule = Config.Bind("模组中间层", "AdaptiveScheduling", false, "对目录中单独允许的入口尝试有界延后。改变更新频率，默认关闭。");
            _interceptBudget = Config.Bind("模组中间层", "FrameBudgetMs", .4f,
                new ConfigDescription("允许调度的模组入口共用的每帧软预算，不能中断单次方法。", new AcceptableValueRange<float>(.05f, 2f)));
            _interceptDelay = Config.Bind("模组中间层", "MaxDeferredFrames", 2,
                new ConfigDescription("最多延后多少帧；同时有100毫秒上限。零表示保持每次执行。", new AcceptableValueRange<int>(0, 4)));
            _interceptAllowed = Config.Bind("模组中间层", "AllowedEntries", "", "目录中明确允许调度的入口标识。更新模组后需重新选择。");
            DdenDocs.AddStructured("模组中间层", "Observe", "自动登记并观察模组更新入口。", "找到不同模组的耗时入口与能力线索。",
                "需要前置组件。扫描不证明可安全延期，观察本身有开销；本模块及管理器不在接管范围。", true, DdenPerformanceImpact.Medium);
            DdenDocs.AddStructured("模组中间层", "AdaptiveScheduling", "按耗时学习并调度选中的更新入口。", "尝试错开可容忍延期的模组工作。",
                "需同时启用观察并在目录逐项允许。物理、网络、输入、计时等已识别关键路径保留原频率；未知调用不代表安全。", true, DdenPerformanceImpact.High);
        }

        private void UpdateInterception()
        {
            bool enabled = ModuleEnabled;
            if (!enabled && !_bootstrap.NeedsStop && _interception == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < _nextInterceptionRetry) return;
            _nextInterceptionRetry = 0;
            try
            {
                bool visible = enabled && now < _interceptionVisibleUntil;
                if (!visible && (!enabled || !_interceptObserve.Value))
                {
                    if (_interception != null || _bootstrap.NeedsStop) StopInterception();
                    return;
                }
                var mode = (Observe: _interceptObserve.Value,
                    Schedule: _interceptObserve.Value && _interceptSchedule.Value,
                    Budget: _interceptBudget.Value, Delay: _interceptDelay.Value);
                var previous = _bootstrap.Mode;
                var snapshot = _bootstrap.Poll(now, visible, mode);
                if (snapshot == null) return;
                _interception = snapshot; _interceptionProblem = snapshot.Problem;
                if (!snapshot.Registered) return;
                if (previous != mode)
                {
                    _log.Info("Mod interception mode: observe=" + mode.Observe + "; scheduling=" + mode.Schedule
                        + "; budgetMs=" + mode.Budget.ToString("0.###", CultureInfo.InvariantCulture) + "; maxDeferredFrames=" + mode.Delay);
                }
                string rejected = mode.Observe ? _interceptionPermissions.Restore(snapshot, _interceptAllowed.Value, _bootstrap.SetAllowed) : null;
                if (rejected != null)
                {
                    _interceptionPermissionProblem = "部分入口未获调度许可，请查看目录状态后重新选择。";
                    _log.Warn("Mod interception permission restore rejected: key=" + rejected);
                }
                if (visible && _showInterception)
                {
                    foreach (var entry in snapshot.Entries)
                        if (!_interceptionOrder.ContainsKey(entry.Key)) _interceptionOrder.Add(entry.Key, _interceptionOrder.Count);
                    Array.Sort(snapshot.Entries, (left, right) => _interceptionOrder[left.Key].CompareTo(_interceptionOrder[right.Key]));
                }
                else if (visible) Array.Sort(snapshot.Entries, (left, right) => right.AverageMs.CompareTo(left.AverageMs));
                if (mode.Observe && now >= _nextInterceptionReport)
                {
                    _nextInterceptionReport = now + 30;
                    long calls = 0, deferred = 0, failed = 0;
                    foreach (var entry in snapshot.Entries) { calls += entry.Calls; deferred += entry.Deferrals; failed += entry.Failures; }
                    _log.Info("Mod interception: registered=" + snapshot.Registered + "; entries=" + snapshot.Entries.Length
                        + "; observe=" + snapshot.Observe + "; scheduling=" + snapshot.Scheduling
                        + "; calls=" + calls + "; deferrals=" + deferred + "; failures=" + failed
                        + "; catalogLimited=" + (snapshot.Catalog?.Limited == true)
                        + "; catalogEntryLimit=" + (snapshot.Catalog?.EntryLimitReached == true)
                        + "; catalogAssemblyLimit=" + (snapshot.Catalog?.AssemblyLimitReached == true)
                        + "; catalogScopes=" + CatalogLogSummary(snapshot)
                        + "; engineTime=" + now.ToString("0.000", CultureInfo.InvariantCulture) + "; frame=" + Time.frameCount);
                }
            }
            catch (Exception error)
            {
                if (_interceptionProblem != error.Message) _log.Exception(error, "Mod interception control failed");
                _interceptionProblem = error.Message;
                StopInterception();
                _nextInterceptionRetry = now + 5;
            }
        }

        private void StopInterception()
        {
            _interception = null;
            try { _bootstrap.Stop(); }
            catch (Exception error)
            {
                _nextInterceptionRetry = Time.realtimeSinceStartupAsDouble + 5;
                _log.Exception(error, "Mod interception shutdown failed");
            }
        }

        private PanelCard InterceptionCard()
        {
            bool active = ModuleEnabled && _interceptObserve.Value && _interception?.Observe == true;
            bool scheduling = active && _interceptSchedule.Value && _interception?.Scheduling == true;
            return new PanelCard
            {
                Kind = 5, Title = L("模组执行中间层"), Active = active,
                Status = !ModuleEnabled ? L("等待总开关")
                    : !_bootstrap.Available ? L("前置组件未加载") : _interception?.Registered != true ? L("前置接入未完成")
                    : scheduling ? L("观察与试验调度已启用") : active ? L("自动观察中")
                    : ModuleEnabled && _interceptObserve.Value ? L("等待启用") : L("已登记，观察关闭"),
                Problem = InterceptionProblemText(_interceptionProblem)
                    ?? (_interceptionPermissionProblem == null ? null : L(_interceptionPermissionProblem)) ?? InterceptionProblemText(_bootstrap.Problem),
                Details = !_bootstrap.Mode.HasValue ? L("线程观察可独立使用。观察模组入口需要将 DDEN.ModLoader.dll 放入 BepInEx/patchers 并重启游戏。")
                    : string.Format(L("发现 {0} 个更新入口 · 按平均耗时查看目录。"), _interception?.Entries.Length ?? 0)
                    + "\n" + L("调度需在目录逐项允许；关键入口保留原频率。")
                    + (_interception?.Catalog?.Limited == true ? "\n" + CatalogNotice(false) : ""),
                Help = L("前置组件在普通模组创建前自动发现入口，不需要逐个模组适配。能力标签不能证明延期安全。")
            };
        }

        private void DrawInterceptionControls(Rect rect)
        {
            if (!ModuleEnabled || !_bootstrap.Mode.HasValue) return;
            float half = (rect.width - 6) / 2;
            float first = Mathf.Max(ButtonHeight(SwitchLabel("自动观察", _interceptObserve.Value), half), ButtonHeight(SwitchLabel("试验调度", _interceptSchedule.Value), half));
            if (PanelButton(new Rect(rect.x, rect.y, half, first), SwitchLabel("自动观察", _interceptObserve.Value), _interceptObserve.Value))
                _interceptObserve.Value = !_interceptObserve.Value;
            if (PanelButton(new Rect(rect.x + half + 6, rect.y, half, first), SwitchLabel("试验调度", _interceptSchedule.Value), _interceptSchedule.Value))
            { _interceptSchedule.Value = !_interceptSchedule.Value; if (_interceptSchedule.Value) _interceptObserve.Value = true; }
            if (PanelButton(new Rect(rect.x, rect.y + first + 6, rect.width, ButtonHeight(L("打开自动发现目录"), rect.width)), L("打开自动发现目录")))
            {
                _interceptionOrder.Clear();
                foreach (var entry in _interception?.Entries ?? Array.Empty<InterceptionEntry>()) _interceptionOrder[entry.Key] = _interceptionOrder.Count;
                _showInterception = true; _bootstrap.Refresh();
            }
        }

        private void DrawInterceptionDirectory(Rect area)
        {
            float width = Mathf.Max(1, area.width - 18), y = 0;
            var entries = _interception?.Entries ?? Array.Empty<InterceptionEntry>();
            if (!ReferenceEquals(entries, _groupEntries))
            {
                _groups = InterceptionGroups(entries);
                _groupEntries = entries;
            }
            var groups = _groups;
            const int pageSize = 6;
            int pages = Math.Max(1, (groups.Count + pageSize - 1) / pageSize);
            _interceptionPage = Math.Max(0, Math.Min(_interceptionPage, pages - 1));
            var visibleGroups = new List<InterceptionGroup>();
            bool narrow = width < 540;
            float actionWidth = Mathf.Min(width, Mathf.Min(156, Mathf.Max(116, width * .25f)));
            float metricWidth = 150;
            for (int i = _interceptionPage * pageSize; i < Math.Min(groups.Count, (_interceptionPage + 1) * pageSize); i++)
            {
                var group = groups[i];
                group.Rows.Clear();
                group.Expanded = _expandedInterceptionGroups.Contains(group.Key);
                group.Title = (group.Expanded ? "− " : "+ ") + string.Format(L("{0} · {1} 个入口"), SafeEntryText(group.Key), group.Entries.Count);
                group.HeaderHeight = ButtonHeight(group.Title, width);
                group.Height = group.HeaderHeight + 6;
                if (group.Expanded) foreach (var entry in group.Entries)
                {
                    string button = entry.Allowed ? entry.Protected ? L("受保护 · 撤销许可") : L("撤销许可") : entry.Protected ? L("仅观察") : L("允许调度");
                    float rowHeight = Mathf.Max(ControlHeight, ButtonHeight(button, actionWidth));
                    group.Rows.Add(new InterceptionRow { Entry = entry, Button = button, ControlHeight = rowHeight,
                        Height = rowHeight + (narrow ? 24 : 0), Title = ShortEntryName(entry),
                        Metrics = entry.Calls > 0 ? string.Format(L("{0:0.###} / {1:0.###} ms"), entry.AverageMs, entry.PeakMs) : L("暂无调用样本") });
                    group.Height += group.Rows[group.Rows.Count - 1].Height + 3;
                }
                visibleGroups.Add(group);
            }
            var card = InterceptionCard();
            string explanation = card.Status + "\n" + L("按来源模组分组，点击组名展开；行内为平均 / 峰值，悬停查看能力与状态。")
                + (_interception?.Catalog?.Limited == true ? "\n" + CatalogNotice(false) : "")
                + (string.IsNullOrEmpty(card.Problem) ? "" : "\n" + SafeEntryText(card.Problem));
            float explainHeight = TextHeight(explanation, width);
            string back = L("返回性能对照"), delay = string.Format(L("最大延后：{0}帧（点击切换）"), _interceptDelay.Value),
                clear = L("清空所有调度许可"), reset = L("重置中间层学习");
            float backHeight = ButtonHeight(back, width), delayHeight = ButtonHeight(delay, width),
                clearHeight = ButtonHeight(clear, width), resetHeight = ButtonHeight(reset, width);
            float half = (width - 6) / 2, quarter = (width - 18) / 4;
            float navigationHeight = Mathf.Max(ButtonHeight(L("上一页"), half), ButtonHeight(L("下一页"), half));
            float budgetHeight = ControlHeight;
            foreach (float choice in CoordinationChoices) budgetHeight = Mathf.Max(budgetHeight, ButtonHeight(choice.ToString("0.#") + " ms", quarter));
            string empty = entries.Length == 0 ? L("尚未发现可显示的更新入口。") : "";
            float emptyHeight = string.IsNullOrEmpty(empty) ? 0 : TextHeight(empty, width) + 10;
            float total = backHeight + 8 + explainHeight + 10 + budgetHeight + 6 + delayHeight + 6
                + clearHeight + 6 + resetHeight + 10 + emptyHeight + navigationHeight + 4 + 22 + 8;
            foreach (var group in visibleGroups) total += group.Height + 8;
            _interceptionScroll = DdenUI.BeginScrollView(area, _interceptionScroll, new Rect(0, 0, width, total));
            try
            {
                if (PanelButton(new Rect(0, y, width, backHeight), back)) _showInterception = false;
                y += backHeight + 8;
                var explanationRect = new Rect(0, y, width, explainHeight);
                GUI.Label(explanationRect, explanation, DdenUI.Wrap);
                DdenUI.Hover(explanationRect, L("按程序集归组，不代表精确的模组耗时分摊。打开时按平均耗时排定顺序，浏览期间位置固定；调度仍需逐项允许。")
                    + (_interception?.Catalog?.Limited == true ? "\n" + CatalogNotice(true) : ""));
                y += explainHeight + 10;
                for (int i = 0; i < CoordinationChoices.Length; i++)
                    if (PanelButton(new Rect(i * (quarter + 6), y, quarter, budgetHeight), CoordinationChoices[i].ToString("0.#") + " ms",
                        Math.Abs(_interceptBudget.Value - CoordinationChoices[i]) < .0001f)) _interceptBudget.Value = CoordinationChoices[i];
                y += budgetHeight + 6;
                if (PanelButton(new Rect(0, y, width, delayHeight), delay))
                    _interceptDelay.Value = (_interceptDelay.Value + 1) % 5;
                y += delayHeight + 6;
                if (PanelButton(new Rect(0, y, width, clearHeight), clear)) ClearInterceptionPermissions();
                y += clearHeight + 6;
                if (PanelButton(new Rect(0, y, width, resetHeight), reset))
                { try { _bootstrap.ResetLearning(); _bootstrap.Refresh(); } catch (Exception error) { _interceptionProblem = error.Message; } }
                y += resetHeight + 10;
                if (emptyHeight > 0) { GUI.Label(new Rect(0, y, width, emptyHeight - 10), empty, DdenUI.Wrap); y += emptyHeight; }
                foreach (var group in visibleGroups)
                {
                    if (PanelButton(new Rect(0, y, width, group.HeaderHeight), group.Title, group.Expanded))
                    { if (group.Expanded) _expandedInterceptionGroups.Remove(group.Key); else _expandedInterceptionGroups.Add(group.Key); }
                    y += group.HeaderHeight + 6;
                    foreach (var row in group.Rows)
                    {
                        DdenUI.Fill(new Rect(0, y, width, row.Height), DdenUI.Panel);
                        float controlsY = narrow ? y + 24 : y;
                        var title = new Rect(8, y + 3, Mathf.Max(1, narrow ? width - 16 : width - actionWidth - metricWidth - 26), 22);
                        GUI.Label(title, DdenUI.ElideToWidth(row.Title, title.width, DdenUI.Sub), DdenUI.Sub);
                        var metrics = new Rect(narrow ? 8 : width - actionWidth - metricWidth - 10, controlsY + 3,
                            Mathf.Max(1, narrow ? width - actionWidth - 24 : metricWidth), 22);
                        GUI.Label(metrics, DdenUI.ElideToWidth(row.Metrics, metrics.width, DdenUI.Sub), DdenUI.Sub);
                        if (Event.current != null && (title.Contains(Event.current.mousePosition) || metrics.Contains(Event.current.mousePosition)))
                        {
                            string detail = EntryDetail(row.Entry);
                            DdenUI.Hover(title, detail); DdenUI.Hover(metrics, detail);
                        }
                        if (PanelButton(new Rect(width - actionWidth, controlsY, actionWidth, row.ControlHeight), row.Button, row.Entry.Allowed)
                            && (row.Entry.Allowed || !row.Entry.Protected)) SetInterceptionAllowed(row.Entry, !row.Entry.Allowed);
                        y += row.Height + 3;
                    }
                    y += 8;
                }
                if (PanelButton(new Rect(0, y, half, navigationHeight), L("上一页"))) { _interceptionPage = Math.Max(0, _interceptionPage - 1); _interceptionScroll = Vector2.zero; }
                if (PanelButton(new Rect(half + 6, y, half, navigationHeight), L("下一页"))) { _interceptionPage = Math.Min(pages - 1, _interceptionPage + 1); _interceptionScroll = Vector2.zero; }
                y += navigationHeight + 4;
                GUI.Label(new Rect(0, y, width, 22), (_interceptionPage + 1) + " / " + pages, DdenUI.Sub);
            }
            finally { DdenUI.EndScrollView(); }
        }

        private sealed class InterceptionRow
        {
            internal InterceptionEntry Entry;
            internal string Title, Metrics, Button;
            internal float Height, ControlHeight;
        }
        private sealed class InterceptionGroup
        {
            internal string Key, Title;
            internal bool Expanded;
            internal float HeaderHeight, Height;
            internal readonly List<InterceptionEntry> Entries = new List<InterceptionEntry>();
            internal readonly List<InterceptionRow> Rows = new List<InterceptionRow>();
        }
        private InterceptionEntry[] _groupEntries;
        private List<InterceptionGroup> _groups;
        private static List<InterceptionGroup> InterceptionGroups(InterceptionEntry[] entries)
        {
            var result = new List<InterceptionGroup>();
            var lookup = new Dictionary<string, InterceptionGroup>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                string key = string.IsNullOrEmpty(entry.Assembly) ? "?" : entry.Assembly;
                if (!lookup.TryGetValue(key, out var group)) { group = new InterceptionGroup { Key = key }; lookup.Add(key, group); result.Add(group); }
                group.Entries.Add(entry);
            }
            return result;
        }
        private static string ShortEntryName(InterceptionEntry entry)
        {
            string type = entry.Type ?? "?";
            int split = Math.Max(type.LastIndexOf('.'), type.LastIndexOf('+'));
            return SafeEntryText((split < 0 ? type : type.Substring(split + 1)) + "." + entry.Method);
        }
        private string EntryDetail(InterceptionEntry entry) => SafeEntryText(entry.Assembly) + " · " + SafeEntryText(entry.Type) + "." + SafeEntryText(entry.Method)
            + "\n" + L("能力线索：") + CapabilityLabels(entry.Flags)
            + "\n" + (entry.Calls > 0 ? string.Format(L("调用 {0} · 延后 {1} · 异常 {2}\n平均 {3:0.###} ms · 峰值 {4:0.###} ms"), entry.Calls, entry.Deferrals, entry.Failures, entry.AverageMs, entry.PeakMs) : L("暂无调用样本"))
            + "\n" + L("当前状态：") + InterceptionEntryState(entry)
            + "\n" + (entry.Protected ? L("关键入口：仅观察，保留原执行频率。") : L("改变调用频率可能改变行为；未知调用不代表安全。"));

        private string CatalogNotice(bool details)
        {
            var catalog = _interception?.Catalog;
            if (catalog?.Limited != true) return "";
            string text = L("仅目录收录范围受限，未收录入口保持原频率。");
            if (!details) return text;
            if (catalog.EntryLimitReached) text += "\n" + L("总入口收录数达到上限。");
            if (catalog.AssemblyLimitReached) text += "\n" + L("待扫描程序集数量达到上限。");
            foreach (var item in catalog.Assemblies)
                text += "\n" + string.Format(L("{0}：已收录 {1} 个入口，该程序集上限 {2}。"), SafeEntryText(item.Assembly), item.Retained, item.Limit);
            return text;
        }
        private static string CatalogLogSummary(InterceptionSnapshot snapshot)
        {
            var values = new List<string>();
            foreach (var item in snapshot.Catalog?.Assemblies ?? Array.Empty<InterceptionAssemblyLimit>())
                values.Add(SafeEntryText(item.Assembly).Replace('\r', ' ').Replace('\n', ' ') + ":" + item.Retained + "/" + item.Limit);
            return string.Join(",", values);
        }
        private string InterceptionProblemText(string problem)
        {
            if (string.IsNullOrWhiteSpace(problem)) return null;
            if (problem == "bootstrap_api_mismatch") return L("前置组件接口不匹配，请更新前置组件。");
            if (problem == "timing_patch_unavailable") return L("部分入口无法安装计时，请查看日志。");
            if (problem == "timing_cleanup_failed") return L("部分入口的计时清理未完成，请查看日志。");
            if (problem == "snapshot_limit_reached") return L("目录输出不完整，请查看日志。");
            if (problem == "configuration_requires_main_thread" || problem == "bootstrap_mode_not_applied") return L("中间层控制请求未执行，请查看日志。");
            if (problem.StartsWith("scan_failed:", StringComparison.Ordinal)) return L("部分程序集未能完成扫描，请查看日志。");
            return string.Format(L("中间层运行提示：{0}（详见日志）"), SafeEntryText(problem));
        }

        private void ClearInterceptionPermissions()
        {
            _interceptAllowed.Value = ""; _bootstrap.Refresh(); _interceptionPermissionProblem = null;
            try
            {
                if (_interception != null && _interceptionPermissions.Restore(_interception, "", _bootstrap.SetAllowed) != null)
                { _interceptionPermissionProblem = "部分入口许可撤销失败，中间层已暂停。请查看日志。"; StopInterception(); }
                _log.Info("Mod interception permissions cleared");
            }
            catch (Exception error) { _interceptionProblem = error.Message; StopInterception(); _log.Exception(error, "Interception permission clear failed"); }
        }

        private string InterceptionEntryState(InterceptionEntry entry)
        {
            if (!ModuleEnabled || !_interceptObserve.Value) return L("观察关闭，保留原频率");
            string state = entry.Status ?? "";
            if (state == "observation_disabled") return L("观察关闭，保留原频率");
            if (state == "foreign_patch_protected") return L("其他补丁已介入，保留原频率");
            if (state == "patch_query_failed_protected" || state == "timing_hook_missing" || state.StartsWith("patch_unavailable", StringComparison.Ordinal))
                return L("入口计时不可用，保留原频率");
            if (state.StartsWith("cleanup_failed", StringComparison.Ordinal)) return L("计时清理未完成，保留原频率");
            if (entry.Protected) return L("仅观察，保留原频率");
            if (entry.Allowed && _interception?.Scheduling == true && _interceptSchedule.Value) return L("已允许试验调度");
            if (entry.Allowed) return L("许可已保留，调度尚未启用");
            return state == "observing" || state.StartsWith("explicit_trial", StringComparison.Ordinal) ? L("仅观察，保留原频率") : L("等待实际调用");
        }

        private void SetInterceptionAllowed(InterceptionEntry entry, bool enabled)
        {
            try
            {
                var keys = new HashSet<string>(_interceptAllowed.Value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
                // Persist a revocation even if the bridge fails, so a later startup
                // cannot restore a choice that the user explicitly removed.
                if (!enabled) { keys.Remove(entry.Key); _interceptAllowed.Value = string.Join(";", keys); }
                if (!_bootstrap.SetAllowed(entry.Key, enabled))
                {
                    _interceptionPermissionProblem = enabled ? "此入口未获调度许可，保留原频率。" : "部分入口许可撤销失败，中间层已暂停。请查看日志。";
                    _log.Warn("Mod interception permission rejected: key=" + entry.Key + "; requested=" + enabled);
                    if (!enabled) StopInterception();
                    _bootstrap.Refresh(); return;
                }
                if (enabled) keys.Add(entry.Key); else keys.Remove(entry.Key);
                _interceptAllowed.Value = string.Join(";", keys); _bootstrap.Refresh();
                entry.Allowed = enabled; _interceptionPermissions.Remember(entry.Key, enabled); _interceptionPermissionProblem = null;
                _log.Info("Mod interception permission: key=" + entry.Key + "; allowed=" + enabled);
            }
            catch (Exception error) { _interceptionProblem = error.Message; StopInterception(); _log.Exception(error, "Interception permission failed"); }
        }

        private static string SafeEntryText(string text)
        { text = (text ?? "").Replace('<', '(').Replace('>', ')'); return text.Length <= 160 ? text : text.Substring(0, 160); }
        private string CapabilityLabels(string flags)
        {
            var names = new List<string>();
            foreach (string flag in (flags ?? "Unknown").Split(','))
                names.Add(flag.Trim() switch
                {
                    "Scan" => L("扫描"), "Physics" => L("物理"), "Network" => L("网络同步"), "Input" => L("输入"),
                    "UI" => L("界面"), "FileIO" => L("文件读写"), "Threading" => L("线程与协程"), "Reflection" => L("动态调用"),
                    "Timing" => L("时间依赖"), "StateWrite" => L("状态写入"), "None" => L("未发现特征调用"), _ => L("分析不完整")
                });
            return string.Join(" / ", names);
        }
    }
}
