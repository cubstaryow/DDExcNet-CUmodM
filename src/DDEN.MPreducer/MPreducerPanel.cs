using System;
using DDEN.MPreducer.Core;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.MPreducer
{
    public sealed partial class MPreducerPlugin
    {
        private const float CardGap = 12, CardPadding = 14, ControlHeight = 28;
        private GUIStyle _cardTitle, _buttonText;
        private bool _showScanDetails, _showCheckpointDetails, _showCoordinationDetails;
        private sealed class PanelCard
        {
            internal int Kind;
            internal string Title, Status, Details, Problem, Help;
            internal bool Active;
            internal Rect Bounds;
            internal float TitleHeight, StatusHeight, DetailsHeight, ProblemHeight, ControlsHeight;
        }

        public void DrawPage(Rect area)
        {
            if (area.width <= 0 || area.height <= 0) return;
            if (_cardTitle == null) _cardTitle = new GUIStyle(DdenUI.Title) { wordWrap = true };
            if (_buttonText == null) _buttonText = new GUIStyle(DdenUI.Center) { wordWrap = true };
            if (_showInterception) { DrawInterceptionDirectory(area); return; }
            float width = Mathf.Max(1, area.width - 18);
            float titleHeight = TextHeight(DisplayName + " · " + Version, width, _cardTitle);
            float descriptionHeight = TextHeight(L("让超速的亿堆检测器减速"), width);
            float summaryHeight = TextHeight(Summary, width);
            float masterWidth = (width - 8) * .6f;
            string masterText = ModuleEnabled ? L("总开关：已启用") : L("总开关：已关闭");
            float masterHeight = Mathf.Max(ButtonHeight(masterText, masterWidth), ButtonHeight(L("原版基线"), width - masterWidth - 8));
            float headerHeight = titleHeight + descriptionHeight + summaryHeight + masterHeight + 34;
            bool columns = width >= 700;
            float cardWidth = columns ? (width - CardGap) / 2 : width;
            var cards = new[] { InterceptionCard(), CoordinationCard(), BuildingCard(), RadiusCard(), CheckpointCard(), DiagnosticCard() };
            float nextRow = headerHeight, rowHeight = 0;
            for (int i = 0; i < cards.Length; i++)
            {
                PanelCard card = cards[i];
                MeasureCard(card, cardWidth);
                bool rightColumn = columns && i % 2 == 1;
                float height = CardPadding * 2 + card.TitleHeight + 7 + card.StatusHeight + 10
                    + card.ControlsHeight + 10 + card.DetailsHeight + card.ProblemHeight;
                card.Bounds = new Rect(rightColumn ? cardWidth + CardGap : 0, nextRow, cardWidth, height);
                rowHeight = Mathf.Max(rowHeight, height);
                if (!columns || rightColumn || i == cards.Length - 1)
                {
                    if (rightColumn)
                    {
                        Rect prior = cards[i - 1].Bounds; prior.height = rowHeight; cards[i - 1].Bounds = prior;
                        Rect current = card.Bounds; current.height = rowHeight; card.Bounds = current;
                    }
                    nextRow += rowHeight + CardGap; rowHeight = 0;
                }
            }
            float threadY = nextRow;
            string threadSummary = ThreadSummary();
            float threadHeader = TextHeight(L("线程观察"), width - CardPadding * 2, _cardTitle)
                + TextHeight(threadSummary, width - CardPadding * 2) + CardPadding * 2 + 15;
            float threadControls = ControlHeight * 2 + 6;
            float threadBodyHeight = Mathf.Max(204, 54 + TextHeight(_sampler?.Snapshot.Error ?? "", width - CardPadding * 2));
            float threadHeight = threadHeader + threadControls + (_observe.Value ? threadBodyHeight + 10 : 0);
            _cardsScroll = DdenUI.BeginScrollView(area, _cardsScroll, new Rect(0, 0, width, threadY + threadHeight + 8));
            try
            {
                float y = 0;
                GUI.Label(new Rect(0, y, width, titleHeight), DisplayName + " · " + Version, _cardTitle); y += titleHeight + 5;
                GUI.Label(new Rect(0, y, width, descriptionHeight), L("让超速的亿堆检测器减速"), DdenUI.Wrap); y += descriptionHeight + 9;
                if (PanelButton(new Rect(0, y, masterWidth, masterHeight), masterText, ModuleEnabled))
                    _enabled.Value = !ModuleEnabled;
                if (PanelButton(new Rect(masterWidth + 8, y, width - masterWidth - 8, masterHeight), L("原版基线"))) ResetBaseline();
                y += masterHeight + 8;
                GUI.Label(new Rect(0, y, width, summaryHeight), Summary, DdenUI.Wrap);
                foreach (PanelCard card in cards) DrawCard(card);
                DrawThreadCard(new Rect(0, threadY, width, threadHeight), threadSummary, threadBodyHeight);
            }
            finally { DdenUI.EndScrollView(); }
        }

        private static float TextHeight(string text, float width, GUIStyle style = null)
        { return Mathf.Ceil((style ?? DdenUI.Wrap).CalcHeight(new GUIContent(text ?? ""), Mathf.Max(1, width))); }
        private bool PanelButton(Rect rect, string text, bool active = false)
        {
            bool clicked = DdenUI.Button(rect, "", active);
            GUI.Label(new Rect(rect.x + 4, rect.y + 3, Mathf.Max(1, rect.width - 8), rect.height - 6), text, _buttonText);
            DdenUI.Hover(rect, text);
            return clicked;
        }
        private float ButtonHeight(string text, float width) => Mathf.Max(ControlHeight, TextHeight(text, width - 8, _buttonText) + 6);
        private string SwitchLabel(string name, bool enabled) => L(name) + ": " + L(enabled ? "已启用" : "已关闭");
        private string DetailsLabel(bool expanded) => L(expanded ? "收起明细" : "展开明细");
        private void ResetBaseline()
        {
            _radius.Value = 4; _suppress.Value = false; _observe.Value = false;
            _checkpointWorker.Value = false; _extendCheckpointInterval.Value = false;
            _unsortedSearch.Value = false; _measureScan.Value = false;
            _coordinate.Value = false;
            _interceptObserve.Value = false; _interceptSchedule.Value = false;
        }
        private string FeatureState(bool requested, bool effective, string problem)
        {
            if (!requested) return L("已关闭");
            if (!ModuleEnabled) return L("等待总开关");
            if (effective) return L("已启用");
            if (problem != null) return L("已回退原逻辑");
            return !Ready || !Mp.IsRunning || !Mp.IsServer ? L("等待主机开服") : L("等待启用");
        }
        private PanelCard BuildingCard()
        {
            string problem = _buildingFailure ?? _buildingScan?.Problem;
            bool optimized = ModuleEnabled && _buildingScan?.OptimizationActive == true;
            bool measured = ModuleEnabled && _buildingScan?.MeasurementActive == true;
            var snapshot = _buildingScan?.Snapshot;
            string details = !ModuleEnabled || !_measureScan.Value ? L("开启分项计时后显示最近一次扫描。")
                : snapshot == null || snapshot.Samples == 0 ? L("尚无完整扫描样本，耗时不可用。")
                : string.Format(L("最近一次：{0:0.00} ms\n查找：{1:0.00} ms · 注册及其他：{2:0.00} ms"),
                    snapshot.LastTotalMs, snapshot.LastFindMs, snapshot.LastOtherMs);
            if (_showScanDetails && ModuleEnabled && _measureScan.Value && snapshot != null && snapshot.Samples > 0)
            {
                details += "\n" + string.Format(L("本模式峰值：{0:0.00} ms · 完整样本：{1}"), snapshot.PeakTotalMs, snapshot.Samples);
                foreach (BuildingScanPart part in snapshot.Parts)
                {
                    string name = part.Name == "CeilingTurret" ? L("炮台") : part.Name == "BloodSuckerScript" ? L("吸血生物") : "BlueHeart";
                    details += "\n" + string.Format(L("{0}：{1}个 · 查找 {2:0.00} ms"), name, part.LastCount, part.LastMs);
                }
            }
            return new PanelCard { Kind = 0, Title = L("建筑注册扫描"), Problem = problem, Active = optimized || measured,
                Status = string.Format(L("优化：{0}\n计时：{1}"), FeatureState(_unsortedSearch.Value, optimized, problem),
                    FeatureState(_measureScan.Value, measured, problem)), Details = details,
                Help = L("保留原注册流程。先只开计时记录基线，再开启无排序查找对照。") + "\n"
                    + L("空闲时保留最近读数；切换模式后重新采样。收益需实测。") };
        }
        private PanelCard RadiusCard()
        {
            string problem = _failure ?? _validation?.RadiusProblem ?? _validation?.SampleProblem;
            bool active = ModuleEnabled && Mp.IsRunning && Mp.IsServer && _radius.Value != 4 && _validation != null && _validation.RadiusProblem == null;
            int radius = _validation?.EffectiveRadius ?? 4, chunks = _validation?.SimulatedChunks ?? -1;
            return new PanelCard { Kind = 1, Title = L("主机模拟范围对照"), Problem = problem, Active = active,
                Status = _radius.Value == 4 ? L("原版基线") : FeatureState(true, active, problem),
                Details = string.Format(L("实际窗口 {0}×{0} · 模拟表区块 {1}\n采样峰值 {2:0.00} ms"), radius * 2 + 1,
                    chunks < 0 ? L("不可用") : chunks.ToString(), _validation?.PeakSampleMs ?? 0)
                    + "\n\n" + L("仅主机生效。缩小范围会减少屏外模拟；每次只改变一个条件。") };
        }
        private PanelCard CheckpointCard()
        {
            string workerProblem = _checkpointFailure ?? _checkpoint?.Problem;
            string intervalProblem = _intervalFailure ?? _checkpointInterval?.Problem;
            bool worker = ModuleEnabled && Mp.IsRunning && Mp.IsServer && _checkpoint?.Enabled == true && workerProblem == null;
            bool interval = ModuleEnabled && _checkpointInterval?.Active == true;
            string details = string.Format(L("实际定时轮转间隔：{0}秒 · 后台完成：{1}次"), _checkpointInterval?.EffectiveSeconds ?? 30, _checkpoint?.Completed ?? 0)
                + "\n\n" + L("每次轮流保存一名玩家；延长间隔可能增加异常退出时丢失的进度。");
            if (_showCheckpointDetails) details += "\n" + string.Format(L("采集／后台准备／提交峰值：{0:0.00}／{1:0.00}／{2:0.00} ms"),
                _checkpoint?.PeakCaptureMs ?? 0, _checkpoint?.PeakPrepareMs ?? 0, _checkpoint?.PeakCommitMs ?? 0);
            return new PanelCard { Kind = 2, Title = L("检查点保存"), Problem = workerProblem ?? intervalProblem, Active = worker || interval,
                Status = string.Format(L("后台：{0}\n延长间隔：{1}"), FeatureState(_checkpointWorker.Value, worker, workerProblem),
                    FeatureState(_extendCheckpointInterval.Value, interval, intervalProblem)), Details = details,
                Help = L("两个开关可独立测试；关闭后保留原保存流程。") + "\n"
                    + L("每次轮流保存一名玩家；间隔越长，异常退出可能丢失更多近期进度。手动、换层与离场保存沿用原流程。") };
        }
        private PanelCard DiagnosticCard()
        {
            string problem = _failure ?? _validation?.DiagnosticProblem;
            bool active = ModuleEnabled && _validation?.DiagnosticSuppressionActive == true;
            return new PanelCard { Kind = 3, Title = L("跳过MP周期诊断扫描"), Problem = problem, Active = active,
                Status = FeatureState(_suppress.Value, active, problem),
                Details = string.Format(L("已跳过 {0} 次诊断入口"), _validation?.SkippedScans ?? 0)
                    + "\n\n" + L("仅主机生效；保留物体同步与业务注册。不会跳过整个服务器更新。") };
        }
        private PanelCard CoordinationCard()
        {
            var snapshot = _coordinationSnapshot;
            string problem = _coordinationFailure ?? ((snapshot?.Failures ?? 0) > 0 ? L("只读任务曾执行失败，请查看日志。") : null);
            bool enabled = ModuleEnabled && _coordinator?.Enabled == true;
            int tasks = snapshot?.RegisteredTasks ?? 0;
            string state = !_coordinate.Value ? L("已关闭") : !ModuleEnabled ? L("等待总开关")
                : enabled ? L(tasks > 0 ? "只读清点协调中" : "等待只读任务接入")
                : problem != null ? L("协调不可用") : L("等待启用");
            string details = string.Format(L("接入 {0} 项 · 执行 {1} 次 · 延后 {2} 次\n超预算 {3} 次 · 失败 {4} 次"),
                    tasks, snapshot?.Runs ?? 0, snapshot?.Deferrals ?? 0, snapshot?.Overruns ?? 0, snapshot?.Failures ?? 0)
                + "\n" + string.Format(L("软预算 {0:0.##} ms/帧 · 单片峰值 {1:0.###} ms"), _coordinationBudget.Value, snapshot?.PeakSliceMs ?? 0)
                + "\n\n" + L("当前只协调只读清点。首次原生扫描可能超过预算；关闭恢复原调度。");
            if (_showCoordinationDetails && snapshot != null)
            {
                foreach (var task in snapshot.Tasks)
                {
                    string name = task.Key == "perf.items" ? L("物品清点") : task.Key == "perf.scene" ? L("场景清点") : task.Key;
                    details += "\n\n" + string.Format(L("{0}：平均 {1:0.###} ms · 耗时/预算 {2:0.##}×\n执行 {3} 次 · 延后 {4} 次 · 失败 {5} 次"),
                        name, task.AverageMs, task.CostRatio, task.Runs, task.Deferrals, task.Failures);
                }
            }
            return new PanelCard { Kind = 4, Title = L("自适应协调"), Status = state, Details = details, Problem = problem, Active = enabled && tasks > 0,
                Help = L("当前仅接入性能跟踪器的物品与场景清点。任务仍在主线程运行，延后由调用方重试；关闭恢复原调度，不改变联机业务。")
                    + "\n" + L("根据近期实际耗时调整分片，不会中断已经开始的原生查询；首次扫描或单步处理仍可能超预算。学习仅保留在本次运行中。") };
        }
        private void ResetCoordinationLearning()
        {
            if (_coordinator == null) return;
            try
            {
                _coordinator.ResetLearning(); _coordinationSnapshot = _coordinator.Snapshot;
                _coordinationFailure = null; _nextCoordinationSample = 0;
                _log.Info("Adaptive coordination learning reset; requested=" + _coordinate.Value + "; effective=" + _coordinator.Enabled
                    + "; budgetMs=" + _coordinationBudget.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                    + "; engineTime=" + Time.realtimeSinceStartupAsDouble.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                    + "; frame=" + Time.frameCount + CoordinationStats(_coordinationSnapshot));
            }
            catch (Exception error) { _coordinationFailure = error.Message; _log.Exception(error, "Coordination learning reset failed"); }
        }
        private void MeasureCard(PanelCard card, float width)
        {
            float inner = Mathf.Max(1, width - CardPadding * 2);
            card.TitleHeight = TextHeight(card.Title, inner, _cardTitle);
            card.StatusHeight = TextHeight(card.Status, inner);
            card.DetailsHeight = TextHeight(card.Details, inner);
            card.ProblemHeight = string.IsNullOrEmpty(card.Problem) ? 0 : 10 + TextHeight(card.Problem, inner);
            card.ControlsHeight = ControlsHeight(card.Kind, inner);
        }
        private void DrawCard(PanelCard card)
        {
            Rect rect = card.Bounds;
            DdenUI.Fill(rect, DdenUI.Panel);
            DdenUI.Fill(new Rect(rect.x, rect.y, 4, rect.height), card.Problem != null ? DdenUI.Warn : card.Active ? DdenUI.Good : DdenUI.TextDim);
            float x = rect.x + CardPadding, width = rect.width - CardPadding * 2, y = rect.y + CardPadding;
            var titleRect = new Rect(x, y, width, card.TitleHeight);
            GUI.Label(titleRect, card.Title, _cardTitle);
            if (!string.IsNullOrEmpty(card.Help)) DdenUI.Hover(titleRect, card.Help);
            y += card.TitleHeight + 7;
            GUI.Label(new Rect(x, y, width, card.StatusHeight), card.Status, DdenUI.Wrap); y += card.StatusHeight + 10;
            DrawCardControls(card.Kind, new Rect(x, y, width, card.ControlsHeight)); y += card.ControlsHeight + 10;
            GUI.Label(new Rect(x, y, width, card.DetailsHeight), card.Details, DdenUI.Wrap); y += card.DetailsHeight + 10;
            if (card.ProblemHeight > 0) GUI.Label(new Rect(x, y, width, card.ProblemHeight - 10), card.Problem, DdenUI.Wrap);
        }
        private void DrawCardControls(int kind, Rect rect)
        {
            if (kind == 5) DrawInterceptionControls(rect);
            else if (kind == 0)
            {
                float first = ButtonHeight(SwitchLabel("无排序查找", _unsortedSearch.Value), rect.width);
                if (PanelButton(new Rect(rect.x, rect.y, rect.width, first), SwitchLabel("无排序查找", _unsortedSearch.Value), _unsortedSearch.Value))
                    _unsortedSearch.Value = !_unsortedSearch.Value;
                float detailsWidth = Mathf.Min(94, rect.width * .36f), toggleWidth = rect.width - detailsWidth - 6;
                float second = Mathf.Max(ButtonHeight(SwitchLabel("分项计时", _measureScan.Value), toggleWidth), ButtonHeight(DetailsLabel(_showScanDetails), detailsWidth));
                if (PanelButton(new Rect(rect.x, rect.y + first + 6, toggleWidth, second), SwitchLabel("分项计时", _measureScan.Value), _measureScan.Value))
                    _measureScan.Value = !_measureScan.Value;
                if (PanelButton(new Rect(rect.x + toggleWidth + 6, rect.y + first + 6, detailsWidth, second), DetailsLabel(_showScanDetails), _showScanDetails))
                    _showScanDetails = !_showScanDetails;
            }
            else if (kind == 1)
            {
                float width = (rect.width - 12) / RadiusChoices.Length;
                for (int i = 0; i < RadiusChoices.Length; i++)
                {
                    int radius = RadiusChoices[i];
                    if (PanelButton(new Rect(rect.x + i * (width + 6), rect.y, width, rect.height), radius == 4 ? L("原版9×9") : radius == 2 ? "5×5" : L("旧版3×3"), _radius.Value == radius))
                        _radius.Value = radius;
                }
            }
            else if (kind == 2)
            {
                float first = ButtonHeight(SwitchLabel("后台保存", _checkpointWorker.Value), rect.width);
                if (PanelButton(new Rect(rect.x, rect.y, rect.width, first), SwitchLabel("后台保存", _checkpointWorker.Value), _checkpointWorker.Value))
                    _checkpointWorker.Value = !_checkpointWorker.Value;
                float detailsWidth = Mathf.Min(94, rect.width * .36f), toggleWidth = rect.width - detailsWidth - 6;
                float second = Mathf.Max(ButtonHeight(SwitchLabel("延长保存间隔", _extendCheckpointInterval.Value), toggleWidth), ButtonHeight(DetailsLabel(_showCheckpointDetails), detailsWidth));
                if (PanelButton(new Rect(rect.x, rect.y + first + 6, toggleWidth, second), SwitchLabel("延长保存间隔", _extendCheckpointInterval.Value), _extendCheckpointInterval.Value))
                    _extendCheckpointInterval.Value = !_extendCheckpointInterval.Value;
                if (PanelButton(new Rect(rect.x + toggleWidth + 6, rect.y + first + 6, detailsWidth, second), DetailsLabel(_showCheckpointDetails), _showCheckpointDetails))
                    _showCheckpointDetails = !_showCheckpointDetails;
                float width = (rect.width - 18) / CheckpointChoices.Length;
                for (int i = 0; i < CheckpointChoices.Length; i++)
                    if (PanelButton(new Rect(rect.x + i * (width + 6), rect.y + first + second + 12, width, ControlHeight), CheckpointChoices[i] + "s", _checkpointSeconds.Value == CheckpointChoices[i]))
                        _checkpointSeconds.Value = CheckpointChoices[i];
            }
            else if (kind == 4)
            {
                float first = ButtonHeight(SwitchLabel("自适应协调", _coordinate.Value), rect.width);
                if (PanelButton(new Rect(rect.x, rect.y, rect.width, first), SwitchLabel("自适应协调", _coordinate.Value), _coordinate.Value))
                    _coordinate.Value = !_coordinate.Value;
                float width = (rect.width - 18) / CoordinationChoices.Length;
                for (int i = 0; i < CoordinationChoices.Length; i++)
                    if (PanelButton(new Rect(rect.x + i * (width + 6), rect.y + first + 6, width, ControlHeight),
                        CoordinationChoices[i].ToString("0.#") + " ms", Math.Abs(_coordinationBudget.Value - CoordinationChoices[i]) < .0001f))
                        _coordinationBudget.Value = CoordinationChoices[i];
                float half = (rect.width - 6) / 2;
                float third = Mathf.Max(ButtonHeight(L("重置学习"), half), ButtonHeight(DetailsLabel(_showCoordinationDetails), half));
                float y = rect.y + first + ControlHeight + 12;
                if (PanelButton(new Rect(rect.x, y, half, third), L("重置学习"))) ResetCoordinationLearning();
                if (PanelButton(new Rect(rect.x + half + 6, y, half, third), DetailsLabel(_showCoordinationDetails), _showCoordinationDetails))
                    _showCoordinationDetails = !_showCoordinationDetails;
            }
            else if (PanelButton(rect, _suppress.Value ? L("已启用") : L("保留原扫描"), _suppress.Value)) _suppress.Value = !_suppress.Value;
        }
        private float ControlsHeight(int kind, float width)
        {
            if (kind == 5)
            {
                float half = (width - 6) / 2;
                return Mathf.Max(ButtonHeight(SwitchLabel("自动观察", _interceptObserve.Value), half), ButtonHeight(SwitchLabel("试验调度", _interceptSchedule.Value), half))
                    + 6 + ButtonHeight(L("打开自动发现目录"), width);
            }
            if (kind == 0 || kind == 2)
            {
                float detailsWidth = Mathf.Min(94, width * .36f), toggleWidth = width - detailsWidth - 6;
                string first = kind == 0 ? SwitchLabel("无排序查找", _unsortedSearch.Value) : SwitchLabel("后台保存", _checkpointWorker.Value);
                string second = kind == 0 ? SwitchLabel("分项计时", _measureScan.Value) : SwitchLabel("延长保存间隔", _extendCheckpointInterval.Value);
                string details = DetailsLabel(kind == 0 ? _showScanDetails : _showCheckpointDetails);
                return ButtonHeight(first, width) + 6 + Mathf.Max(ButtonHeight(second, toggleWidth), ButtonHeight(details, detailsWidth))
                    + (kind == 2 ? ControlHeight + 6 : 0);
            }
            if (kind == 1)
            {
                float cell = (width - 12) / RadiusChoices.Length;
                return Mathf.Max(ButtonHeight(L("原版9×9"), cell), ButtonHeight(L("旧版3×3"), cell));
            }
            if (kind == 4)
            {
                float half = (width - 6) / 2;
                return ButtonHeight(SwitchLabel("自适应协调", _coordinate.Value), width) + ControlHeight + 12
                    + Mathf.Max(ButtonHeight(L("重置学习"), half), ButtonHeight(DetailsLabel(_showCoordinationDetails), half));
            }
            return ButtonHeight(_suppress.Value ? L("已启用") : L("保留原扫描"), width);
        }
        private string ThreadSummary()
        {
            if (!_observe.Value) return L("线程观察已关闭");
            if (!ModuleEnabled) return L("等待总开关");
            return L("只读观察线程负载；对照测试时保持相同采样设置。");
        }
        private void DrawThreadCard(Rect rect, string summary, float bodyHeight)
        {
            DdenUI.Fill(rect, DdenUI.Panel);
            float x = rect.x + CardPadding, width = rect.width - CardPadding * 2, y = rect.y + CardPadding;
            float height = TextHeight(L("线程观察"), width, _cardTitle);
            GUI.Label(new Rect(x, y, width, height), L("线程观察"), _cardTitle); y += height + 7;
            height = TextHeight(summary, width);
            GUI.Label(new Rect(x, y, width, height), summary, DdenUI.Wrap); y += height + 8;
            if (PanelButton(new Rect(x, y, width, ControlHeight), L("线程观察") + ": " + L(_observe.Value ? "已启用" : "已关闭"), _observe.Value)) _observe.Value = !_observe.Value;
            y += ControlHeight + 6;
            float choiceWidth = (width - 12) / SampleChoices.Length;
            for (int i = 0; i < SampleChoices.Length; i++)
                if (PanelButton(new Rect(x + i * (choiceWidth + 6), y, choiceWidth, ControlHeight), SampleChoices[i].ToString("0.#") + "s", _sampleInterval.Value == SampleChoices[i]))
                    _sampleInterval.Value = SampleChoices[i];
            if (_observe.Value) DrawThreads(new Rect(x, y + ControlHeight + 10, width, bodyHeight));
        }
        private void DrawThreads(Rect rect)
        {
            var snapshot = _sampler?.Snapshot ?? new ThreadSnapshot();
            if (PanelButton(new Rect(rect.x, rect.y, rect.width, 24), _showAllThreads ? L("仅显示重点") : L("显示全部"), _showAllThreads)) _showAllThreads = !_showAllThreads;
            if (!ReferenceEquals(_heatSnapshot, snapshot) || _cachedShowAll != _showAllThreads)
            {
                _heatRows = ThreadHeatmap.Select(snapshot, _showAllThreads); _heatSnapshot = snapshot; _cachedShowAll = _showAllThreads;
            }
            string status = _sampler == null ? L("线程观察已关闭") : snapshot.Rows.Length == 0 ? L(snapshot.Error == null ? "正在采样线程负载…" : "线程负载采样不可用")
                : string.Format(L("显示 {0}/{1} 线程 · 活跃 {2} · 工作线程 {3} · {4:0.#}s采样"), _heatRows.Length, snapshot.Rows.Length, snapshot.Active, snapshot.Workers, _sampleInterval.Value);
            var statusRect = new Rect(rect.x, rect.y + 29, rect.width, 22);
            GUI.Label(statusRect, DdenUI.ElideToWidth(status, statusRect.width, DdenUI.Sub), DdenUI.Sub); DdenUI.Hover(statusRect, status);
            if (snapshot.Error != null)
            {
                var errorRect = new Rect(rect.x, rect.y + 54, rect.width, rect.height - 54);
                GUI.Label(errorRect, snapshot.Error, DdenUI.Wrap); DdenUI.Hover(errorRect, snapshot.Error); return;
            }
            var grid = new ThreadGrid(_heatRows.Length, rect.width, rect.height - 82);
            string hovered = null;
            for (int i = 0; i < _heatRows.Length; i++)
            {
                var row = _heatRows[i];
                var square = new Rect(rect.x + (i % grid.Columns) * (grid.Cell + grid.Gap), rect.y + 54 + (i / grid.Columns) * (grid.Cell + grid.Gap), grid.Cell, grid.Cell);
                Color color = !row.Available ? DdenUI.TextDim : row.Load < 0.5 ? Color.Lerp(DdenUI.Good, Color.yellow, (float)row.Load * 2)
                    : Color.Lerp(Color.yellow, DdenUI.Bad, (float)(row.Load - 0.5) * 2);
                DdenUI.Fill(square, color);
                if (grid.Cell >= 16 && ThreadHeatmap.IsCore(row.Role))
                {
                    if (_heatBadge == null) { _heatBadge = new GUIStyle(DdenUI.Tiny); _heatBadge.normal.textColor = new Color(.08f, .1f, .12f); }
                    GUI.Label(square, L("主"), _heatBadge);
                }
                if (Event.current == null || !square.Contains(Event.current.mousePosition)) continue;
                string name = string.IsNullOrEmpty(row.Name) ? L("系统未提供线程名") : row.Name;
                string load = row.Available ? (row.Load * 100).ToString("0.0") + "%" : L("采样不可用");
                string role = row.Role == "main" ? L("游戏主线程") : row.Role == "monitor" ? L("负载采样线程") : L("游戏线程");
                string info = "TID " + row.Id + " · " + role + " · " + name + "\n"
                    + string.Format(L("当前CPU：{0}\n近6秒采样峰值：{1:0.0}%\n百分比以一个逻辑核满载为100%。"), load, row.RecentLoad * 100);
                DdenUI.Hover(square, info);
                hovered = "TID " + row.Id + " · " + role + " · " + name + " · CPU " + load;
            }
            var legend = new Rect(rect.x, rect.y + 59 + grid.Height, rect.width, 21);
            string explanation = hovered ?? L("每格代表线程；默认显示主线程和近期CPU达到1%的其他线程。");
            GUI.Label(legend, DdenUI.ElideToWidth(explanation, legend.width, DdenUI.Sub), DdenUI.Sub); DdenUI.Hover(legend, explanation);
        }
    }
}
